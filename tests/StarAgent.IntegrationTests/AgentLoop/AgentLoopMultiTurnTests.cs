using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using StarAgent.AgentLoop;
using StarAgent.IntegrationTests.Fixtures;
using StarAgent.LLM;
using StarAgent.Tools;

namespace StarAgent.IntegrationTests.AgentLoop;

public class AgentLoopMultiTurnTests : IDisposable
{
    private readonly TestFileHelper _files = new();
    private readonly ToolRegistry _registry = new();
    private readonly AgentOptions _agentOptions = new() { MaxIterations = 10, SystemPrompt = "Test" };
    private readonly LlmOptions _llmOptions = new() { MaxTokens = 1024 };

    public AgentLoopMultiTurnTests()
    {
        _registry.Register(new ReadFileTool());
        _registry.Register(new WriteFileTool());
        _registry.Register(new ListFilesTool());
        _registry.Register(new ExecutePowerShellTool());
    }

    private StarAgent.AgentLoop.AgentLoop CreateAgent(FakeChatClient client, TestUserInterface ui)
        => new(client, _registry, _agentOptions, _llmOptions, ui,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance);

    [Fact]
    public async Task Should_Maintain_Context_Across_Turns()
    {
        var client = new FakeChatClient();
        // 第 1 轮对话
        client.EnqueueTextResponse("I'm assistant, turn 1.");
        // 第 2 轮对话
        client.EnqueueTextResponse("I'm assistant, turn 2.");

        var ui = new TestUserInterface("question 1", "question 2", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        Assert.Equal(2, client.ReceivedCalls.Count);

        // 第 2 次调用应包含第 1 轮的完整对话历史
        var secondCall = client.ReceivedCalls[1];
        // System + User("question 1") + Assistant("turn 1") + User("question 2")
        Assert.True(secondCall.Count >= 4);
        Assert.Equal(ChatRole.System, secondCall[0].Role);

        var userMessages = secondCall.Where(m => m.Role == ChatRole.User).ToList();
        Assert.Equal(2, userMessages.Count);
    }

    [Fact]
    public async Task Should_Maintain_Tool_Results_In_History()
    {
        var filePath = _files.CreateFile("history_test.txt", "history content");

        var client = new FakeChatClient();
        // 第 1 轮：触发工具调用
        client.EnqueueToolCallResponse("read_file", "call-1",
            new Dictionary<string, object?> { ["path"] = filePath });
        client.EnqueueTextResponse("The file says: history content");
        // 第 2 轮：纯文本
        client.EnqueueTextResponse("Yes, I remember the file content.");

        var ui = new TestUserInterface("read the file", "what was in it?", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // 第 3 次 LLM 调用（第 2 轮的请求）应包含前一轮的工具调用和结果
        Assert.Equal(3, client.ReceivedCalls.Count);
        var thirdCall = client.ReceivedCalls[2];

        var hasToolRole = thirdCall.Any(m => m.Role == ChatRole.Tool);
        Assert.True(hasToolRole, "Second turn should see tool results from first turn in history");

        var hasFunctionCall = thirdCall.Any(m =>
            m.Contents.OfType<FunctionCallContent>().Any());
        Assert.True(hasFunctionCall, "Second turn should see function call from first turn in history");
    }

    [Fact]
    public async Task Should_Handle_Multiple_Tool_Calls_In_One_Response()
    {
        _files.CreateFile("multi_a.txt", "content A");
        var pathB = _files.GetPath("multi_b.txt");

        var client = new FakeChatClient();
        // 一次返回 2 个工具调用
        client.EnqueueMultiToolCallResponse(
            ("read_file", "call-1", new Dictionary<string, object?> { ["path"] = _files.GetPath("multi_a.txt") }),
            ("write_file", "call-2", new Dictionary<string, object?> { ["path"] = pathB, ["content"] = "written B" })
        );
        client.EnqueueTextResponse("Both tools executed.");

        var ui = new TestUserInterface("do both", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // 验证两个工具都被执行
        Assert.True(File.Exists(pathB));
        Assert.Equal("written B", await File.ReadAllTextAsync(pathB));

        // 第 2 次 LLM 调用应收到 2 个工具结果
        var secondCall = client.ReceivedCalls[1];
        var toolMsg = secondCall.First(m => m.Role == ChatRole.Tool);
        var results = toolMsg.Contents.OfType<FunctionResultContent>().ToList();
        Assert.Equal(2, results.Count);
    }

    [Fact]
    public async Task Should_Handle_Chained_Tool_Calls_Across_Iterations()
    {
        var filePath = _files.GetPath("chained.txt");

        var client = new FakeChatClient();
        // 迭代 1：写文件
        client.EnqueueToolCallResponse("write_file", "call-1",
            new Dictionary<string, object?> { ["path"] = filePath, ["content"] = "chained data" });
        // 迭代 2：读文件（链式调用）
        client.EnqueueToolCallResponse("read_file", "call-2",
            new Dictionary<string, object?> { ["path"] = filePath });
        // 迭代 3：文本响应
        client.EnqueueTextResponse("Chain complete.");

        var ui = new TestUserInterface("chain operation", "exit");
        var agent = CreateAgent(client, ui);
        await agent.RunAsync(CancellationToken.None);

        // 3 次内循环迭代
        Assert.Equal(3, client.ReceivedCalls.Count);

        // 第 3 次调用应包含读取结果（含 "chained data"）
        var thirdCall = client.ReceivedCalls[2];
        var toolMsgs = thirdCall.Where(m => m.Role == ChatRole.Tool).ToList();
        var lastToolResult = toolMsgs[^1].Contents.OfType<FunctionResultContent>().First();
        Assert.Contains("chained data", lastToolResult.Result?.ToString());
    }

    public void Dispose() => _files.Dispose();
}
