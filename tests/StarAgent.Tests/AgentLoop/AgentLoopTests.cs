using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarAgent.AgentLoop;
using StarAgent.LLM;
using StarAgent.Tools;

namespace StarAgent.Tests.AgentLoop;

public class AgentLoopTests
{
    private readonly ILlmClient _mockLlmClient = Substitute.For<ILlmClient>();
    private readonly IUserInterface _mockUi = Substitute.For<IUserInterface>();
    private readonly IAgentOutputRenderer _mockRenderer = Substitute.For<IAgentOutputRenderer>();
    private readonly ToolRegistry _toolRegistry = new();
    private readonly AgentOptions _agentOptions = new() { MaxIterations = 10, SystemPrompt = "Test system prompt" };
    private readonly LlmOptions _llmOptions = new() { MaxTokens = 1024 };

    public AgentLoopTests()
    {
        _mockRenderer.OnLlmCallStart().Returns(NullAsyncDisposable.Instance);
    }

    private StarAgent.AgentLoop.AgentLoop CreateAgent()
    {
        return new StarAgent.AgentLoop.AgentLoop(_mockLlmClient, _toolRegistry, _agentOptions, _llmOptions, _mockUi, _mockRenderer,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance);
    }

    private static async IAsyncEnumerable<LlmStreamEvent> CreateTextStreamEvents(
        string text, [EnumeratorCancellation] CancellationToken ct = default)
    {
        yield return new TextDeltaEvent(text);
        yield return new MessageCompleteEvent(new LlmResponse
        {
            ContentBlocks = [new TextBlock(text)],
            StopReason = "end_turn"
        });
        await Task.CompletedTask;
    }

    private static async IAsyncEnumerable<LlmStreamEvent> CreateToolCallStreamEvents(
        string toolName, string callId, IDictionary<string, object?>? arguments = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var argsJson = arguments is { Count: > 0 }
            ? JsonSerializer.Serialize(arguments)
            : "{}";
        yield return new ToolUseStartEvent(0, callId, toolName);
        yield return new MessageCompleteEvent(new LlmResponse
        {
            ContentBlocks = [new ToolCallBlock(callId, toolName, argsJson)],
            StopReason = "tool_use"
        });
        await Task.CompletedTask;
    }

    private static async IAsyncEnumerable<LlmStreamEvent> CreateMultiToolCallStreamEvents(
        params (string toolName, string callId)[] calls)
    {
        var blocks = new List<LlmContentBlock>();
        foreach (var (toolName, callId) in calls)
        {
            yield return new ToolUseStartEvent(0, callId, toolName);
            blocks.Add(new ToolCallBlock(callId, toolName, "{}"));
        }
        yield return new MessageCompleteEvent(new LlmResponse
        {
            ContentBlocks = blocks,
            StopReason = "tool_use"
        });
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Should_Stop_On_TextOnly_Response()
    {
        _mockUi.ReadInputAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("hello", "exit");
        _mockLlmClient.StreamAsync(
            Arg.Any<IList<LlmMessage>>(),
            Arg.Any<LlmRequestOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => CreateTextStreamEvents("Hi there!"));

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        _mockLlmClient.Received(1).StreamAsync(
            Arg.Any<IList<LlmMessage>>(),
            Arg.Any<LlmRequestOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_Execute_Tool_And_Continue()
    {
        var mockTool = Substitute.For<ITool>();
        mockTool.Name.Returns("test_tool");
        mockTool.Description.Returns("A test tool");
        mockTool.ParameterSchema.Returns(JsonDocument.Parse("{}").RootElement.Clone());
        mockTool.ExecuteAsync(Arg.Any<IDictionary<string, object?>>(), Arg.Any<CancellationToken>())
            .Returns(new ToolResult("tool output"));
        _toolRegistry.Register(mockTool);

        _mockUi.ReadInputAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("use tool", "exit");

        _mockLlmClient.StreamAsync(
            Arg.Any<IList<LlmMessage>>(),
            Arg.Any<LlmRequestOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(
                _ => CreateToolCallStreamEvents("test_tool", "call-1"),
                _ => CreateTextStreamEvents("Done!"));

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        await mockTool.Received(1).ExecuteAsync(
            Arg.Any<IDictionary<string, object?>>(),
            Arg.Any<CancellationToken>());

        _mockLlmClient.Received(2).StreamAsync(
            Arg.Any<IList<LlmMessage>>(),
            Arg.Any<LlmRequestOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_Handle_Multiple_ToolCalls()
    {
        var mockTool1 = Substitute.For<ITool>();
        mockTool1.Name.Returns("tool_a");
        mockTool1.Description.Returns("Tool A");
        mockTool1.ParameterSchema.Returns(JsonDocument.Parse("{}").RootElement.Clone());
        mockTool1.ExecuteAsync(Arg.Any<IDictionary<string, object?>>(), Arg.Any<CancellationToken>())
            .Returns(new ToolResult("result A"));
        _toolRegistry.Register(mockTool1);

        var mockTool2 = Substitute.For<ITool>();
        mockTool2.Name.Returns("tool_b");
        mockTool2.Description.Returns("Tool B");
        mockTool2.ParameterSchema.Returns(JsonDocument.Parse("{}").RootElement.Clone());
        mockTool2.ExecuteAsync(Arg.Any<IDictionary<string, object?>>(), Arg.Any<CancellationToken>())
            .Returns(new ToolResult("result B"));
        _toolRegistry.Register(mockTool2);

        _mockUi.ReadInputAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("use both", "exit");

        _mockLlmClient.StreamAsync(
            Arg.Any<IList<LlmMessage>>(),
            Arg.Any<LlmRequestOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(
                _ => CreateMultiToolCallStreamEvents(("tool_a", "call-1"), ("tool_b", "call-2")),
                _ => CreateTextStreamEvents("Both done!"));

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        await mockTool1.Received(1).ExecuteAsync(Arg.Any<IDictionary<string, object?>>(), Arg.Any<CancellationToken>());
        await mockTool2.Received(1).ExecuteAsync(Arg.Any<IDictionary<string, object?>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_Respect_MaxIterations()
    {
        var mockTool = Substitute.For<ITool>();
        mockTool.Name.Returns("infinite_tool");
        mockTool.Description.Returns("Always called");
        mockTool.ParameterSchema.Returns(JsonDocument.Parse("{}").RootElement.Clone());
        mockTool.ExecuteAsync(Arg.Any<IDictionary<string, object?>>(), Arg.Any<CancellationToken>())
            .Returns(new ToolResult("result"));
        _toolRegistry.Register(mockTool);

        _agentOptions.MaxIterations = 3;

        _mockUi.ReadInputAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("go", "exit");

        _mockLlmClient.StreamAsync(
            Arg.Any<IList<LlmMessage>>(),
            Arg.Any<LlmRequestOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => CreateToolCallStreamEvents("infinite_tool", "call-1"));

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        _mockLlmClient.Received(3).StreamAsync(
            Arg.Any<IList<LlmMessage>>(),
            Arg.Any<LlmRequestOptions>(),
            Arg.Any<CancellationToken>());

        _mockRenderer.Received().OnWarning(Arg.Is<string>(s => s.Contains("Max iterations")));
    }

    [Fact]
    public async Task Should_Pass_ToolResult_Back_To_LLM()
    {
        var mockTool = Substitute.For<ITool>();
        mockTool.Name.Returns("info_tool");
        mockTool.Description.Returns("Info tool");
        mockTool.ParameterSchema.Returns(JsonDocument.Parse("{}").RootElement.Clone());
        mockTool.ExecuteAsync(Arg.Any<IDictionary<string, object?>>(), Arg.Any<CancellationToken>())
            .Returns(new ToolResult("tool result data"));
        _toolRegistry.Register(mockTool);

        _mockUi.ReadInputAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("get info", "exit");

        IList<LlmMessage>? secondCallMessages = null;

        _mockLlmClient.StreamAsync(
            Arg.Any<IList<LlmMessage>>(),
            Arg.Any<LlmRequestOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(
                _ => CreateToolCallStreamEvents("info_tool", "call-1"),
                _ => CreateTextStreamEvents("Here's the info"))
            .AndDoes(ci =>
            {
                var messages = ci.Arg<IList<LlmMessage>>();
                if (messages.Any(m => m.Content.OfType<ToolResultBlock>().Any()))
                {
                    secondCallMessages = messages.ToList();
                }
            });

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        Assert.NotNull(secondCallMessages);
        var toolResultMsg = secondCallMessages!.FirstOrDefault(m => m.Content.OfType<ToolResultBlock>().Any());
        Assert.NotNull(toolResultMsg);
        var resultContent = toolResultMsg!.Content.OfType<ToolResultBlock>().FirstOrDefault();
        Assert.NotNull(resultContent);
        Assert.Contains("tool result data", resultContent!.Content);
    }

    [Fact]
    public async Task Should_Skip_Empty_Input()
    {
        _mockUi.ReadInputAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("", "   ", "exit");

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        _mockLlmClient.DidNotReceive().StreamAsync(
            Arg.Any<IList<LlmMessage>>(),
            Arg.Any<LlmRequestOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_Exit_On_Exit_Command()
    {
        _mockUi.ReadInputAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("exit");

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        _mockLlmClient.DidNotReceive().StreamAsync(
            Arg.Any<IList<LlmMessage>>(),
            Arg.Any<LlmRequestOptions>(),
            Arg.Any<CancellationToken>());
    }
}
