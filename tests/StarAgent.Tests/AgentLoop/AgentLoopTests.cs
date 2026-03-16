using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarAgent.AgentLoop;
using StarAgent.LLM;
using StarAgent.Tools;

namespace StarAgent.Tests.AgentLoop;

public class AgentLoopTests
{
    private readonly IChatClient _mockChatClient = Substitute.For<IChatClient>();
    private readonly IUserInterface _mockUi = Substitute.For<IUserInterface>();
    private readonly ToolRegistry _toolRegistry = new();
    private readonly AgentOptions _agentOptions = new() { MaxIterations = 10, SystemPrompt = "Test system prompt" };
    private readonly LlmOptions _llmOptions = new() { MaxTokens = 1024 };

    private StarAgent.AgentLoop.AgentLoop CreateAgent()
    {
        return new StarAgent.AgentLoop.AgentLoop(_mockChatClient, _toolRegistry, _agentOptions, _llmOptions, _mockUi,
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance);
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> ToAsyncStream(
        params ChatResponseUpdate[] updates)
    {
        foreach (var update in updates)
        {
            yield return update;
        }
    }

    private static IAsyncEnumerable<ChatResponseUpdate> CreateTextStreamResponse(string text)
    {
        return ToAsyncStream(new ChatResponseUpdate
        {
            Role = ChatRole.Assistant,
            Contents = [new TextContent(text)]
        });
    }

    private static IAsyncEnumerable<ChatResponseUpdate> CreateToolCallStreamResponse(
        string toolName, string callId, IDictionary<string, object?>? arguments = null)
    {
        return ToAsyncStream(new ChatResponseUpdate
        {
            Role = ChatRole.Assistant,
            Contents = [new FunctionCallContent(callId, toolName, arguments ?? new Dictionary<string, object?>())]
        });
    }

    [Fact]
    public async Task Should_Stop_On_TextOnly_Response()
    {
        _mockUi.ReadInput(Arg.Any<string>()).Returns("hello", "exit");
        _mockChatClient.GetStreamingResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => CreateTextStreamResponse("Hi there!"));

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        _mockChatClient.Received(1).GetStreamingResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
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

        _mockUi.ReadInput(Arg.Any<string>()).Returns("use tool", "exit");

        _mockChatClient.GetStreamingResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(
                _ => CreateToolCallStreamResponse("test_tool", "call-1"),
                _ => CreateTextStreamResponse("Done!"));

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        await mockTool.Received(1).ExecuteAsync(
            Arg.Any<IDictionary<string, object?>>(),
            Arg.Any<CancellationToken>());

        _mockChatClient.Received(2).GetStreamingResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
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

        _mockUi.ReadInput(Arg.Any<string>()).Returns("use both", "exit");

        _mockChatClient.GetStreamingResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(
                _ => ToAsyncStream(new ChatResponseUpdate
                {
                    Role = ChatRole.Assistant,
                    Contents =
                    [
                        new FunctionCallContent("call-1", "tool_a", new Dictionary<string, object?>()),
                        new FunctionCallContent("call-2", "tool_b", new Dictionary<string, object?>())
                    ]
                }),
                _ => CreateTextStreamResponse("Both done!"));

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

        _mockUi.ReadInput(Arg.Any<string>()).Returns("go", "exit");

        _mockChatClient.GetStreamingResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(_ => CreateToolCallStreamResponse("infinite_tool", "call-1"));

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        _mockChatClient.Received(3).GetStreamingResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>());

        _mockUi.Received().WriteLine(Arg.Is<string>(s => s.Contains("Max iterations")));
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

        _mockUi.ReadInput(Arg.Any<string>()).Returns("get info", "exit");

        IList<ChatMessage>? secondCallMessages = null;

        _mockChatClient.GetStreamingResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(
                _ => CreateToolCallStreamResponse("info_tool", "call-1"),
                _ => CreateTextStreamResponse("Here's the info"))
            .AndDoes(ci =>
            {
                var messages = ci.Arg<IList<ChatMessage>>();
                if (messages.Any(m => m.Role == ChatRole.Tool))
                {
                    secondCallMessages = messages.ToList();
                }
            });

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        Assert.NotNull(secondCallMessages);
        var toolMessage = secondCallMessages!.FirstOrDefault(m => m.Role == ChatRole.Tool);
        Assert.NotNull(toolMessage);
        var resultContent = toolMessage!.Contents.OfType<FunctionResultContent>().FirstOrDefault();
        Assert.NotNull(resultContent);
    }

    [Fact]
    public async Task Should_Skip_Empty_Input()
    {
        _mockUi.ReadInput(Arg.Any<string>()).Returns("", "   ", "exit");

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        _mockChatClient.DidNotReceive().GetStreamingResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_Exit_On_Exit_Command()
    {
        _mockUi.ReadInput(Arg.Any<string>()).Returns("exit");

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        _mockChatClient.DidNotReceive().GetStreamingResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>());
    }
}
