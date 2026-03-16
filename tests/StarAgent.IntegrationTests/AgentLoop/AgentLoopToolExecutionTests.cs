using Microsoft.Extensions.Logging.Abstractions;
using StarAgent.AgentLoop;
using StarAgent.IntegrationTests.Fixtures;
using StarAgent.LLM;
using StarAgent.Tools;

namespace StarAgent.IntegrationTests.AgentLoop;

public class AgentLoopToolExecutionTests : IDisposable
{
    private readonly TestFileHelper _files = new();
    private readonly ToolRegistry _registry = new();
    private readonly AgentOptions _agentOptions = new() { MaxIterations = 10, SystemPrompt = "Test" };
    private readonly LlmOptions _llmOptions = new() { MaxTokens = 1024 };

    public AgentLoopToolExecutionTests()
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
    public async Task Should_Execute_ReadFile_And_Return_Content()
    {
        var filePath = _files.CreateFile("read_test.txt", "file content here");

        var client = new FakeLlmClient();
        client.EnqueueToolCallResponse("read_file", "call-1",
            new Dictionary<string, object?> { ["path"] = filePath });
        client.EnqueueTextResponse("The file contains: file content here");

        var ui = new TestUserInterface("read the file", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // LLM 被调用 2 次：工具调用 + 工具结果后的跟进
        Assert.Equal(2, client.ReceivedCalls.Count);

        // 第 2 次调用应包含工具结果消息（含文件内容）
        var secondCall = client.ReceivedCalls[1];
        var toolResultMsg = secondCall.FirstOrDefault(m => m.Content.OfType<ToolResultBlock>().Any());
        Assert.NotNull(toolResultMsg);
        var resultContent = toolResultMsg!.Content.OfType<ToolResultBlock>().First();
        Assert.Contains("file content here", resultContent.Content);
    }

    [Fact]
    public async Task Should_Execute_WriteFile_And_Confirm()
    {
        var filePath = _files.GetPath("write_test.txt");

        var client = new FakeLlmClient();
        client.EnqueueToolCallResponse("write_file", "call-1",
            new Dictionary<string, object?> { ["path"] = filePath, ["content"] = "new content" });
        client.EnqueueTextResponse("File created successfully.");

        var ui = new TestUserInterface("create a file", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // 文件应实际被创建
        Assert.True(File.Exists(filePath));
        Assert.Equal("new content", await File.ReadAllTextAsync(filePath));
    }

    [Fact]
    public async Task Should_Execute_ListFiles_On_Real_Directory()
    {
        _files.CreateFile("file_a.txt", "a");
        _files.CreateFile("file_b.txt", "b");

        var client = new FakeLlmClient();
        client.EnqueueToolCallResponse("list_files", "call-1",
            new Dictionary<string, object?> { ["path"] = _files.BasePath });
        client.EnqueueTextResponse("Found 2 files.");

        var ui = new TestUserInterface("list the directory", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // 验证工具结果包含文件名
        var secondCall = client.ReceivedCalls[1];
        var toolResultMsg = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any());
        var result = toolResultMsg.Content.OfType<ToolResultBlock>().First();
        Assert.Contains("file_a.txt", result.Content);
        Assert.Contains("file_b.txt", result.Content);
    }

    [Fact]
    public async Task Should_Execute_PowerShell_Command()
    {
        var client = new FakeLlmClient();
        client.EnqueueToolCallResponse("execute_powershell", "call-1",
            new Dictionary<string, object?> { ["command"] = "Write-Output 'agent-ps-test'" });
        client.EnqueueTextResponse("The output was: agent-ps-test");

        var ui = new TestUserInterface("run a command", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        var secondCall = client.ReceivedCalls[1];
        var toolResultMsg = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any());
        var result = toolResultMsg.Content.OfType<ToolResultBlock>().First();
        Assert.Contains("agent-ps-test", result.Content);
    }

    [Fact]
    public async Task Should_Handle_Tool_Execution_Error()
    {
        var client = new FakeLlmClient();
        client.EnqueueToolCallResponse("read_file", "call-1",
            new Dictionary<string, object?> { ["path"] = _files.GetPath("nonexistent.txt") });
        client.EnqueueTextResponse("Sorry, file not found.");

        var ui = new TestUserInterface("read missing file", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // Agent 不应崩溃，LLM 应收到错误信息
        Assert.Equal(2, client.ReceivedCalls.Count);
        var secondCall = client.ReceivedCalls[1];
        var toolResultMsg = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any());
        var result = toolResultMsg.Content.OfType<ToolResultBlock>().First();
        Assert.Contains("not found", result.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Should_Execute_Multiple_Tools_In_Sequence()
    {
        var filePath = _files.GetPath("seq_test.txt");

        var client = new FakeLlmClient();
        // 第 1 轮：写文件
        client.EnqueueToolCallResponse("write_file", "call-1",
            new Dictionary<string, object?> { ["path"] = filePath, ["content"] = "sequential data" });
        // 第 2 轮：读文件
        client.EnqueueToolCallResponse("read_file", "call-2",
            new Dictionary<string, object?> { ["path"] = filePath });
        // 第 3 轮：文本响应
        client.EnqueueTextResponse("Done! The file says: sequential data");

        var ui = new TestUserInterface("write then read", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // 3 次 LLM 调用
        Assert.Equal(3, client.ReceivedCalls.Count);

        // 文件应存在且内容正确
        Assert.True(File.Exists(filePath));
        Assert.Equal("sequential data", await File.ReadAllTextAsync(filePath));

        // 第 3 次调用应包含 2 组工具结果
        var thirdCall = client.ReceivedCalls[2];
        var toolResultMsgs = thirdCall.Where(m => m.Content.OfType<ToolResultBlock>().Any()).ToList();
        Assert.Equal(2, toolResultMsgs.Count);
    }

    public void Dispose() => _files.Dispose();
}
