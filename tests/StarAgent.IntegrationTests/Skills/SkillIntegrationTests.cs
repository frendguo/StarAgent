using Microsoft.Extensions.Logging.Abstractions;
using StarAgent.AgentLoop;
using StarAgent.IntegrationTests.Fixtures;
using StarAgent.LLM;
using StarAgent.Skills;
using StarAgent.Tools;

namespace StarAgent.IntegrationTests.Skills;

/// <summary>
/// Skill 系统集成测试：使用真实组件（SkillParser, SkillRegistry, SkillRenderer）
/// 搭配 FakeLlmClient 验证 Skill 从加载到激活的完整生命周期。
/// </summary>
public class SkillIntegrationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly SkillParser _parser = new();
    private readonly AgentOptions _agentOptions = new() { MaxIterations = 10, SystemPrompt = "Test" };
    private readonly LlmOptions _llmOptions = new() { MaxTokens = 1024 };

    public SkillIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "StarAgentSkillTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    private void CreateSkillFile(string baseDir, string skillName, string content)
    {
        var dir = Path.Combine(baseDir, skillName);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "SKILL.md"), content);
    }

    #region 1. 完整生命周期：扫描 → 查找 → 加载 → 验证

    [Fact]
    public void FullLifecycle_ScanFindLoad_ReturnsCorrectContent()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "hello", """
            ---
            name: hello
            description: 一个简单的示例 Skill
            version: 1.0.0
            ---
            # Hello Skill

            你好！这是一个示例 Skill。
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(skillsDir, SkillSource.Project);

        // 验证注册
        var all = registry.GetAll();
        Assert.Single(all);

        var skill = registry.FindByName("hello");
        Assert.NotNull(skill);
        Assert.Equal("hello", skill.Name);
        Assert.Equal("一个简单的示例 Skill", skill.Description);
        Assert.Equal("1.0.0", skill.Version);
        Assert.Equal(SkillSource.Project, skill.Source);
        Assert.True(skill.UserInvocable);
        Assert.False(skill.DisableModelInvocation);

        // 验证 Body 加载
        var body = registry.LoadBody("hello");
        Assert.NotNull(body);
        Assert.Contains("Hello Skill", body);
        Assert.Contains("示例 Skill", body);
    }

    [Fact]
    public void FullLifecycle_MultipleSkills_AllAccessible()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "review", """
            ---
            name: review
            description: 代码审查
            ---
            审查代码。
            """);
        CreateSkillFile(skillsDir, "explain", """
            ---
            name: explain
            description: 解释代码
            argument-hint: "[file-path]"
            ---
            解释 $ARGUMENTS[0] 的代码。
            """);
        CreateSkillFile(skillsDir, "deploy", """
            ---
            name: deploy
            description: 部署到生产环境
            disable-model-invocation: true
            ---
            部署步骤...
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(skillsDir, SkillSource.Project);

        Assert.Equal(3, registry.GetAll().Count);
        Assert.NotNull(registry.FindByName("review"));
        Assert.NotNull(registry.FindByName("explain"));
        Assert.NotNull(registry.FindByName("deploy"));
        Assert.Equal("[file-path]", registry.FindByName("explain")!.ArgumentHint);
        Assert.True(registry.FindByName("deploy")!.DisableModelInvocation);
    }

    #endregion

    #region 2. 用户通过 /command 调用 Skill

    [Fact]
    public async Task UserInvocation_SlashCommand_ContentPassedToLLM()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "hello", """
            ---
            name: hello
            description: 示例 Skill
            ---
            请向用户问好。
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(skillsDir, SkillSource.Project);
        var skillRenderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var fakeLlm = new FakeLlmClient();
        fakeLlm.EnqueueTextResponse("你好！Skill 系统工作正常。");

        var ui = new TestUserInterface("/hello", "exit");
        var outputRenderer = new FakeOutputRenderer(ui);

        var agent = new StarAgent.AgentLoop.AgentLoop(
            fakeLlm, new ToolRegistry(), _agentOptions, _llmOptions,
            ui, outputRenderer,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance,
            registry, skillRenderer);

        await agent.RunAsync(CancellationToken.None);

        // LLM 应收到包含 Skill 内容的消息
        Assert.Single(fakeLlm.ReceivedCalls);
        var userMessage = fakeLlm.ReceivedCalls[0].First(m => m.Role == LlmRole.User);
        var text = userMessage.Content.OfType<TextBlock>().First().Text;
        Assert.Contains("[Skill: hello]", text);
        Assert.Contains("请向用户问好", text);

        // 渲染器应记录 SkillActivated 事件
        Assert.Contains(outputRenderer.Events, e => e.Contains("SkillActivated:hello:User"));
    }

    [Fact]
    public async Task UserInvocation_WithArguments_SubstitutedCorrectly()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "greet", """
            ---
            name: greet
            description: 向指定对象问好
            argument-hint: "[name]"
            ---
            请向 $ARGUMENTS[0] 问好。全部参数: $ARGUMENTS
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(skillsDir, SkillSource.Project);
        var skillRenderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var fakeLlm = new FakeLlmClient();
        fakeLlm.EnqueueTextResponse("你好，世界！");

        var ui = new TestUserInterface("/greet 世界", "exit");
        var outputRenderer = new FakeOutputRenderer(ui);

        var agent = new StarAgent.AgentLoop.AgentLoop(
            fakeLlm, new ToolRegistry(), _agentOptions, _llmOptions,
            ui, outputRenderer,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance,
            registry, skillRenderer);

        await agent.RunAsync(CancellationToken.None);

        var userMessage = fakeLlm.ReceivedCalls[0].First(m => m.Role == LlmRole.User);
        var text = userMessage.Content.OfType<TextBlock>().First().Text;
        Assert.Contains("请向 世界 问好", text);
        Assert.Contains("全部参数: 世界", text);
    }

    [Fact]
    public async Task UserInvocation_DisableModelInvocationSkill_StillCallableByUser()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "deploy", """
            ---
            name: deploy
            description: 部署
            disable-model-invocation: true
            ---
            执行部署步骤。
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(skillsDir, SkillSource.Project);
        var skillRenderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var fakeLlm = new FakeLlmClient();
        fakeLlm.EnqueueTextResponse("部署完成。");

        // disable-model-invocation 不影响用户调用（UserInvocable 默认 true）
        var ui = new TestUserInterface("/deploy", "exit");
        var outputRenderer = new FakeOutputRenderer(ui);

        var agent = new StarAgent.AgentLoop.AgentLoop(
            fakeLlm, new ToolRegistry(), _agentOptions, _llmOptions,
            ui, outputRenderer,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance,
            registry, skillRenderer);

        await agent.RunAsync(CancellationToken.None);

        var userMessage = fakeLlm.ReceivedCalls[0].First(m => m.Role == LlmRole.User);
        var text = userMessage.Content.OfType<TextBlock>().First().Text;
        Assert.Contains("执行部署步骤", text);
    }

    #endregion

    #region 3. Agent 通过 activate_skill 工具调用

    [Fact]
    public async Task AgentInvocation_ActivateSkillTool_SkillContentReturnedToLLM()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "review", """
            ---
            name: review
            description: 代码审查
            ---
            请审查代码质量和安全问题。
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(skillsDir, SkillSource.Project);
        var skillRenderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var ui = new TestUserInterface("review the code", "exit");
        var outputRenderer = new FakeOutputRenderer(ui);
        var toolRegistry = new ToolRegistry();
        toolRegistry.Register(new ActivateSkillTool(
            registry, skillRenderer, outputRenderer,
            NullLogger<ActivateSkillTool>.Instance));

        var fakeLlm = new FakeLlmClient();
        // LLM 调用 activate_skill
        fakeLlm.EnqueueToolCallResponse("activate_skill", "call-1",
            new Dictionary<string, object?> { ["name"] = "review" });
        // 然后返回文本回复
        fakeLlm.EnqueueTextResponse("代码看起来不错。");

        var agent = new StarAgent.AgentLoop.AgentLoop(
            fakeLlm, toolRegistry, _agentOptions, _llmOptions,
            ui, outputRenderer,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance,
            registry, skillRenderer);

        await agent.RunAsync(CancellationToken.None);

        // 验证 LLM 收到工具结果中的 Skill 内容
        Assert.Equal(2, fakeLlm.ReceivedCalls.Count);
        var secondCall = fakeLlm.ReceivedCalls[1];
        var toolResultMsg = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any());
        var result = toolResultMsg.Content.OfType<ToolResultBlock>().First();
        Assert.Contains("审查代码质量和安全问题", result.Content);
        Assert.False(result.IsError);

        // 渲染器应记录 Agent 触发的 SkillActivated 事件
        Assert.Contains(outputRenderer.Events, e => e.Contains("SkillActivated:review:Agent"));
    }

    [Fact]
    public async Task AgentInvocation_DisableModelInvocation_ReturnsError()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "deploy", """
            ---
            name: deploy
            description: 部署
            disable-model-invocation: true
            ---
            部署步骤。
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(skillsDir, SkillSource.Project);
        var skillRenderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var ui = new TestUserInterface("deploy to prod", "exit");
        var outputRenderer = new FakeOutputRenderer(ui);
        var toolRegistry = new ToolRegistry();
        toolRegistry.Register(new ActivateSkillTool(
            registry, skillRenderer, outputRenderer,
            NullLogger<ActivateSkillTool>.Instance));

        var fakeLlm = new FakeLlmClient();
        // LLM 尝试调用被禁止的 Skill
        fakeLlm.EnqueueToolCallResponse("activate_skill", "call-1",
            new Dictionary<string, object?> { ["name"] = "deploy" });
        fakeLlm.EnqueueTextResponse("请用户手动执行 /deploy。");

        var agent = new StarAgent.AgentLoop.AgentLoop(
            fakeLlm, toolRegistry, _agentOptions, _llmOptions,
            ui, outputRenderer,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance,
            registry, skillRenderer);

        await agent.RunAsync(CancellationToken.None);

        // 验证 LLM 收到错误结果
        var secondCall = fakeLlm.ReceivedCalls[1];
        var toolResultMsg = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any());
        var result = toolResultMsg.Content.OfType<ToolResultBlock>().First();
        Assert.True(result.IsError);
        Assert.Contains("user-only", result.Content);
    }

    [Fact]
    public async Task AgentInvocation_WithArguments_PassedCorrectly()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "explain", """
            ---
            name: explain
            description: 解释代码
            ---
            请解释 $ARGUMENTS 的代码。
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(skillsDir, SkillSource.Project);
        var skillRenderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var ui = new TestUserInterface("explain src/main.cs", "exit");
        var outputRenderer = new FakeOutputRenderer(ui);
        var toolRegistry = new ToolRegistry();
        toolRegistry.Register(new ActivateSkillTool(
            registry, skillRenderer, outputRenderer,
            NullLogger<ActivateSkillTool>.Instance));

        var fakeLlm = new FakeLlmClient();
        fakeLlm.EnqueueToolCallResponse("activate_skill", "call-1",
            new Dictionary<string, object?>
            {
                ["name"] = "explain",
                ["arguments"] = "src/main.cs"
            });
        fakeLlm.EnqueueTextResponse("这个文件的功能是...");

        var agent = new StarAgent.AgentLoop.AgentLoop(
            fakeLlm, toolRegistry, _agentOptions, _llmOptions,
            ui, outputRenderer,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance,
            registry, skillRenderer);

        await agent.RunAsync(CancellationToken.None);

        var secondCall = fakeLlm.ReceivedCalls[1];
        var toolResultMsg = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any());
        var result = toolResultMsg.Content.OfType<ToolResultBlock>().First();
        Assert.Contains("请解释 src/main.cs 的代码", result.Content);
    }

    #endregion

    #region 4. 优先级覆盖

    [Fact]
    public void PriorityOverride_ProjectOverridesUser_ContentAlsoCorrect()
    {
        var userDir = Path.Combine(_tempDir, "user_skills");
        var projectDir = Path.Combine(_tempDir, "project_skills");
        Directory.CreateDirectory(userDir);
        Directory.CreateDirectory(projectDir);

        CreateSkillFile(userDir, "hello", """
            ---
            name: hello
            description: User 版本
            ---
            User body
            """);
        CreateSkillFile(projectDir, "hello", """
            ---
            name: hello
            description: Project 版本
            ---
            Project body
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        // 不管扫描顺序如何，Project 优先
        registry.ScanDirectory(userDir, SkillSource.User);
        registry.ScanDirectory(projectDir, SkillSource.Project);

        var skill = registry.FindByName("hello");
        Assert.NotNull(skill);
        Assert.Equal("Project 版本", skill.Description);
        Assert.Equal(SkillSource.Project, skill.Source);

        // Body 也应该是 Project 的
        var body = registry.LoadBody("hello");
        Assert.Equal("Project body", body);
    }

    [Fact]
    public void PriorityOverride_BuiltInOverriddenByFileSkill()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "help", """
            ---
            name: help
            description: 自定义帮助
            ---
            自定义帮助内容。
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.RegisterBuiltIn("help", "内置帮助", "内置帮助内容");
        registry.ScanDirectory(skillsDir, SkillSource.User);

        // User 优先级 > BuiltIn
        var skill = registry.FindByName("help");
        Assert.NotNull(skill);
        Assert.Equal("自定义帮助", skill.Description);
        Assert.Equal(SkillSource.User, skill.Source);
    }

    #endregion

    #region 5. System Prompt 集成

    [Fact]
    public async Task SystemPrompt_ContainsSkillListForLLM()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "review", """
            ---
            name: review
            description: 代码审查
            ---
            审查步骤。
            """);
        CreateSkillFile(skillsDir, "explain", """
            ---
            name: explain
            description: 解释代码
            ---
            解释步骤。
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(skillsDir, SkillSource.Project);
        var skillRenderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var fakeLlm = new FakeLlmClient();
        fakeLlm.EnqueueTextResponse("OK");

        var ui = new TestUserInterface("hello", "exit");
        var outputRenderer = new FakeOutputRenderer(ui);

        var agent = new StarAgent.AgentLoop.AgentLoop(
            fakeLlm, new ToolRegistry(), _agentOptions, _llmOptions,
            ui, outputRenderer,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance,
            registry, skillRenderer, new SkillsOptions());

        await agent.RunAsync(CancellationToken.None);

        // 验证 system prompt 中包含 Skill 列表
        var options = fakeLlm.ReceivedOptions[0];
        Assert.Contains("review", options.SystemPrompt);
        Assert.Contains("explain", options.SystemPrompt);
        Assert.Contains("activate_skill", options.SystemPrompt);
    }

    [Fact]
    public async Task SystemPrompt_DisableModelInvocationSkill_ExcludedFromPrompt()
    {
        var skillsDir = Path.Combine(_tempDir, "skills");
        Directory.CreateDirectory(skillsDir);
        CreateSkillFile(skillsDir, "review", """
            ---
            name: review
            description: 代码审查
            ---
            审查步骤。
            """);
        CreateSkillFile(skillsDir, "deploy", """
            ---
            name: deploy
            description: 部署到生产环境
            disable-model-invocation: true
            ---
            部署步骤。
            """);

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(skillsDir, SkillSource.Project);
        var skillRenderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var fakeLlm = new FakeLlmClient();
        fakeLlm.EnqueueTextResponse("OK");

        var ui = new TestUserInterface("hello", "exit");
        var outputRenderer = new FakeOutputRenderer(ui);

        var agent = new StarAgent.AgentLoop.AgentLoop(
            fakeLlm, new ToolRegistry(), _agentOptions, _llmOptions,
            ui, outputRenderer,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance,
            registry, skillRenderer, new SkillsOptions());

        await agent.RunAsync(CancellationToken.None);

        var options = fakeLlm.ReceivedOptions[0];
        Assert.Contains("review", options.SystemPrompt);
        // deploy 有 disable-model-invocation，不应出现在 System Prompt
        Assert.DoesNotContain("deploy", options.SystemPrompt);
    }

    #endregion

    #region 6. 项目实际 Skill 加载验证

    [Fact]
    public void RealProjectSkill_HelloSkill_CanBeLoaded()
    {
        // 验证项目中的 .starag/skills/hello 可以被正确加载
        var projectSkillsDir = Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".starag", "skills");
        var fullPath = Path.GetFullPath(projectSkillsDir);

        if (!Directory.Exists(fullPath))
        {
            // 如果路径不存在，尝试从工作目录查找
            fullPath = Path.GetFullPath(Path.Combine(
                Directory.GetCurrentDirectory(), "..", "..", "..", "..", "..", ".starag", "skills"));
        }

        // 跳过如果找不到项目目录（CI 环境等）
        if (!Directory.Exists(fullPath))
            return;

        var registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        registry.ScanDirectory(fullPath, SkillSource.Project);

        var hello = registry.FindByName("hello");
        Assert.NotNull(hello);
        Assert.Equal("hello", hello.Name);
        Assert.Contains("示例", hello.Description);

        var body = registry.LoadBody("hello");
        Assert.NotNull(body);
        Assert.Contains("Hello Skill", body);
    }

    #endregion
}
