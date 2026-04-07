using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarAgent.AgentLoop;
using StarAgent.LLM;
using StarAgent.Skills;
using StarAgent.Tools;

namespace StarAgent.Tests.Skills;

public class ProcessUserInputTests
{
    private readonly IUserInterface _mockUi = Substitute.For<IUserInterface>();
    private readonly IAgentOutputRenderer _mockRenderer = Substitute.For<IAgentOutputRenderer>();
    private readonly ISkillRegistry _mockRegistry = Substitute.For<ISkillRegistry>();
    private readonly ISkillRenderer _mockSkillRenderer = Substitute.For<ISkillRenderer>();
    private readonly ILlmClient _mockLlmClient = Substitute.For<ILlmClient>();
    private readonly ToolRegistry _toolRegistry = new();

    private StarAgent.AgentLoop.AgentLoop CreateAgent(ISkillRegistry? registry = null, ISkillRenderer? skillRenderer = null)
    {
        _mockRenderer.OnLlmCallStart().Returns(NullAsyncDisposable.Instance);
        return new StarAgent.AgentLoop.AgentLoop(
            _mockLlmClient, _toolRegistry,
            new AgentOptions { SystemPrompt = "Test" },
            new LlmOptions { MaxTokens = 1024 },
            _mockUi, _mockRenderer,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance,
            registry, skillRenderer);
    }

    [Fact]
    public async Task PlainText_ReturnsInput()
    {
        var agent = CreateAgent(_mockRegistry, _mockSkillRenderer);

        var result = await agent.ProcessUserInput("hello world", CancellationToken.None);

        Assert.Equal("hello world", result);
    }

    [Fact]
    public async Task SkillsCommand_ReturnsNull()
    {
        var agent = CreateAgent(_mockRegistry);
        _mockRegistry.GetAll().Returns(new List<SkillMetadata>());

        var result = await agent.ProcessUserInput("/skills", CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task HelpCommand_ReturnsNull()
    {
        var agent = CreateAgent(_mockRegistry);
        _mockRegistry.GetAll().Returns(new List<SkillMetadata>());

        var result = await agent.ProcessUserInput("/help", CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task ValidSkill_ReturnsRenderedContent()
    {
        var skill = new SkillMetadata
        {
            Name = "review",
            Description = "Code review",
            Source = SkillSource.User,
            UserInvocable = true
        };
        _mockRegistry.FindByName("review").Returns(skill);
        _mockRegistry.LoadBody("review").Returns("Review body");
        _mockSkillRenderer.RenderAsync("Review body", Arg.Any<string[]>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns("Review body");

        var agent = CreateAgent(_mockRegistry, _mockSkillRenderer);

        var result = await agent.ProcessUserInput("/review", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Contains("[Skill: review]", result);
        Assert.Contains("Review body", result);
    }

    [Fact]
    public async Task UnknownCommand_ShowsWarning()
    {
        _mockRegistry.FindByName("unknown").Returns((SkillMetadata?)null);

        var agent = CreateAgent(_mockRegistry);

        var result = await agent.ProcessUserInput("/unknown", CancellationToken.None);

        Assert.Null(result);
        _mockRenderer.Received().OnWarning(Arg.Is<string>(s => s.Contains("未知命令")));
    }

    [Fact]
    public async Task UserInvocableFalse_ShowsWarning()
    {
        var skill = new SkillMetadata
        {
            Name = "internal",
            Description = "Internal skill",
            Source = SkillSource.BuiltIn,
            UserInvocable = false
        };
        _mockRegistry.FindByName("internal").Returns(skill);

        var agent = CreateAgent(_mockRegistry);

        var result = await agent.ProcessUserInput("/internal", CancellationToken.None);

        Assert.Null(result);
        _mockRenderer.Received().OnWarning(Arg.Is<string>(s => s.Contains("不支持用户直接调用")));
    }

    [Fact]
    public async Task SkillLoadFailed_ShowsWarning()
    {
        var skill = new SkillMetadata
        {
            Name = "broken",
            Description = "Broken skill",
            Source = SkillSource.User,
            UserInvocable = true
        };
        _mockRegistry.FindByName("broken").Returns(skill);
        _mockRegistry.LoadBody("broken").Returns((string?)null);

        var agent = CreateAgent(_mockRegistry);

        var result = await agent.ProcessUserInput("/broken", CancellationToken.None);

        Assert.Null(result);
        _mockRenderer.Received().OnWarning(Arg.Is<string>(s => s.Contains("无法加载")));
    }

    [Fact]
    public async Task NoSkillRegistry_SlashPassedThrough()
    {
        var agent = CreateAgent(null, null);

        var result = await agent.ProcessUserInput("/anything", CancellationToken.None);

        Assert.Equal("/anything", result);
    }

    [Fact]
    public async Task SkillWithArguments_PassesArgs()
    {
        var skill = new SkillMetadata
        {
            Name = "review",
            Description = "Review",
            Source = SkillSource.User,
            UserInvocable = true
        };
        _mockRegistry.FindByName("review").Returns(skill);
        _mockRegistry.LoadBody("review").Returns("Review $ARGUMENTS");
        _mockSkillRenderer.RenderAsync("Review $ARGUMENTS", Arg.Any<string[]>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns("Review src/");

        var agent = CreateAgent(_mockRegistry, _mockSkillRenderer);

        var result = await agent.ProcessUserInput("/review src/", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Contains("Review src/", result);
    }
}
