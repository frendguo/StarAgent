using System.Text.Json;
using Microsoft.Extensions.AI;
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
        return new StarAgent.AgentLoop.AgentLoop(_mockChatClient, _toolRegistry, _agentOptions, _llmOptions, _mockUi);
    }

    private static ChatResponse CreateTextResponse(string text)
    {
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, text));
    }

    private static ChatResponse CreateToolCallResponse(string toolName, string callId, IDictionary<string, object?>? arguments = null)
    {
        var contents = new List<AIContent>
        {
            new FunctionCallContent(callId, toolName, arguments ?? new Dictionary<string, object?>())
        };
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, contents));
    }

    [Fact]
    public async Task Should_Stop_On_TextOnly_Response()
    {
        // User inputs "hello", then "exit"
        _mockUi.ReadInput(Arg.Any<string>()).Returns("hello", "exit");
        _mockChatClient.GetResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(CreateTextResponse("Hi there!"));

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        // Should have called LLM once for "hello"
        await _mockChatClient.Received(1).GetResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_Execute_Tool_And_Continue()
    {
        // Register a mock tool
        var mockTool = Substitute.For<ITool>();
        mockTool.Name.Returns("test_tool");
        mockTool.Description.Returns("A test tool");
        mockTool.ParameterSchema.Returns(JsonDocument.Parse("{}").RootElement.Clone());
        mockTool.ExecuteAsync(Arg.Any<IDictionary<string, object?>>(), Arg.Any<CancellationToken>())
            .Returns(new ToolResult("tool output"));
        _toolRegistry.Register(mockTool);

        _mockUi.ReadInput(Arg.Any<string>()).Returns("use tool", "exit");

        // First call returns tool call, second returns text
        _mockChatClient.GetResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(
                CreateToolCallResponse("test_tool", "call-1"),
                CreateTextResponse("Done!"));

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        // Tool should have been executed
        await mockTool.Received(1).ExecuteAsync(
            Arg.Any<IDictionary<string, object?>>(),
            Arg.Any<CancellationToken>());

        // LLM should have been called twice (tool call + follow-up)
        await _mockChatClient.Received(2).GetResponseAsync(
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

        // Return response with 2 tool calls
        var multiToolContents = new List<AIContent>
        {
            new FunctionCallContent("call-1", "tool_a", new Dictionary<string, object?>()),
            new FunctionCallContent("call-2", "tool_b", new Dictionary<string, object?>())
        };
        var multiToolResponse = new ChatResponse(new ChatMessage(ChatRole.Assistant, multiToolContents));

        _mockChatClient.GetResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(multiToolResponse, CreateTextResponse("Both done!"));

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

        // Always return tool call
        _mockChatClient.GetResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(CreateToolCallResponse("infinite_tool", "call-1"));

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        // LLM should have been called MaxIterations times
        await _mockChatClient.Received(3).GetResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>());

        // User should be notified about max iterations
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

        _mockChatClient.GetResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>())
            .Returns(
                CreateToolCallResponse("info_tool", "call-1"),
                CreateTextResponse("Here's the info"))
            .AndDoes(ci =>
            {
                var messages = ci.Arg<IList<ChatMessage>>();
                // Capture the second call's messages
                if (messages.Any(m => m.Role == ChatRole.Tool))
                {
                    secondCallMessages = messages.ToList();
                }
            });

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        // The second LLM call should contain tool results
        Assert.NotNull(secondCallMessages);
        var toolMessage = secondCallMessages!.FirstOrDefault(m => m.Role == ChatRole.Tool);
        Assert.NotNull(toolMessage);
        var resultContent = toolMessage!.Contents.OfType<FunctionResultContent>().FirstOrDefault();
        Assert.NotNull(resultContent);
    }

    [Fact]
    public async Task Should_Skip_Empty_Input()
    {
        // Empty input, then "exit"
        _mockUi.ReadInput(Arg.Any<string>()).Returns("", "   ", "exit");

        var agent = CreateAgent();
        await agent.RunAsync(CancellationToken.None);

        // LLM should never be called for empty inputs
        await _mockChatClient.DidNotReceive().GetResponseAsync(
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

        // LLM should never be called
        await _mockChatClient.DidNotReceive().GetResponseAsync(
            Arg.Any<IList<ChatMessage>>(),
            Arg.Any<ChatOptions>(),
            Arg.Any<CancellationToken>());
    }
}
