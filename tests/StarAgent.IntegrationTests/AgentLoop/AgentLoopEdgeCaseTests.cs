using Microsoft.Extensions.Logging.Abstractions;
using StarAgent.AgentLoop;
using StarAgent.IntegrationTests.Fixtures;
using StarAgent.LLM;
using StarAgent.Tools;

namespace StarAgent.IntegrationTests.AgentLoop;

public class AgentLoopEdgeCaseTests : IDisposable
{
    private readonly TestFileHelper _files = new();
    private readonly ToolRegistry _registry = new();
    private readonly AgentOptions _agentOptions = new() { MaxIterations = 5, SystemPrompt = "Test" };
    private readonly LlmOptions _llmOptions = new() { MaxTokens = 1024 };

    public AgentLoopEdgeCaseTests()
    {
        _registry.Register(new ReadFileTool());
        _registry.Register(new WriteFileTool());
        _registry.Register(new ListFilesTool());
        _registry.Register(new ExecutePowerShellTool());
    }

    private StarAgent.AgentLoop.AgentLoop CreateAgent(FakeLlmClient client, TestUserInterface ui)
        => new(client, _registry, _agentOptions, _llmOptions, ui, new FakeOutputRenderer(ui),
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance);

    [Fact]
    public async Task Should_Stop_At_MaxIterations_With_Real_Tools()
    {
        _agentOptions.MaxIterations = 3;
        var filePath = _files.CreateFile("max_iter.txt", "data");

        var client = new FakeLlmClient();
        // 始终返回工具调用，不返回文本
        for (var i = 0; i < 3; i++)
        {
            client.EnqueueToolCallResponse("read_file", $"call-{i}",
                new Dictionary<string, object?> { ["path"] = filePath });
        }

        var ui = new TestUserInterface("loop forever", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // 应调用 LLM 恰好 MaxIterations 次
        Assert.Equal(3, client.ReceivedCalls.Count);
        // 应输出最大迭代警告
        Assert.True(ui.OutputContains("Max iterations"));
    }

    [Fact]
    public async Task Should_Handle_Cancellation_During_Tool_Execution()
    {
        var client = new FakeLlmClient();
        // 返回一个会长时间运行的 PowerShell 命令
        client.EnqueueToolCallResponse("execute_powershell", "call-1",
            new Dictionary<string, object?> { ["command"] = "Start-Sleep -Seconds 30", ["timeout"] = 2000 });
        client.EnqueueTextResponse("Done");

        var ui = new TestUserInterface("long command", "exit");
        var agent = CreateAgent(client, ui);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        // 不应挂起，应在超时后完成
        await agent.RunAsync(cts.Token);

        // Agent 不应崩溃
        Assert.True(client.ReceivedCalls.Count >= 1);
    }

    [Fact]
    public async Task Should_Handle_Empty_Input_Between_Valid_Inputs()
    {
        var client = new FakeLlmClient();
        client.EnqueueTextResponse("Hello!");

        var ui = new TestUserInterface("", "   ", "valid input", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // 空输入被跳过，仅 "valid input" 触发 LLM 调用
        Assert.Single(client.ReceivedCalls);
        var userMsg = client.ReceivedCalls[0].First(m => m.Role == LlmRole.User);
        var textBlock = userMsg.Content.OfType<TextBlock>().First();
        Assert.Contains("valid input", textBlock.Text);
    }

    [Fact]
    public async Task Should_Handle_PowerShell_Timeout_Gracefully()
    {
        var client = new FakeLlmClient();
        client.EnqueueToolCallResponse("execute_powershell", "call-1",
            new Dictionary<string, object?> { ["command"] = "Start-Sleep -Seconds 60", ["timeout"] = 2000 });
        client.EnqueueTextResponse("The command timed out.");

        var ui = new TestUserInterface("timeout test", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // 应收到超时错误
        var secondCall = client.ReceivedCalls[1];
        var toolResultMsg = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any());
        var result = toolResultMsg.Content.OfType<ToolResultBlock>().First();
        Assert.Contains("timed out", result.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Should_Exit_On_Null_Input()
    {
        var client = new FakeLlmClient();
        // 不入队任何响应——ReadInput 直接返回 null

        var ui = new TestUserInterface(new string?[] { null }!);
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // LLM 不应被调用
        Assert.Empty(client.ReceivedCalls);
    }

    public void Dispose() => _files.Dispose();
}
