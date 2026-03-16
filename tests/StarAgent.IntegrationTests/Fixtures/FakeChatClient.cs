using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace StarAgent.IntegrationTests.Fixtures;

public class FakeChatClient : IChatClient
{
    private readonly Queue<ChatResponse> _responses = new();

    public void EnqueueTextResponse(string text)
    {
        _responses.Enqueue(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)));
    }

    public void EnqueueToolCallResponse(string toolName, string callId, IDictionary<string, object?>? arguments = null)
    {
        var contents = new List<AIContent>
        {
            new FunctionCallContent(callId, toolName, arguments ?? new Dictionary<string, object?>())
        };
        _responses.Enqueue(new ChatResponse(new ChatMessage(ChatRole.Assistant, contents)));
    }

    public void EnqueueMultiToolCallResponse(params (string toolName, string callId, IDictionary<string, object?> arguments)[] calls)
    {
        var contents = calls
            .Select(c => (AIContent)new FunctionCallContent(c.callId, c.toolName, c.arguments))
            .ToList();
        _responses.Enqueue(new ChatResponse(new ChatMessage(ChatRole.Assistant, contents)));
    }

    public List<List<ChatMessage>> ReceivedCalls { get; } = new();
    public List<ChatOptions?> ReceivedOptions { get; } = new();

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ReceivedCalls.Add(chatMessages.ToList());
        ReceivedOptions.Add(options);

        if (_responses.Count == 0)
            throw new InvalidOperationException("FakeChatClient: no more enqueued responses.");

        return Task.FromResult(_responses.Dequeue());
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> chatMessages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(chatMessages, options, cancellationToken);
        var text = response.Text ?? "";
        yield return new ChatResponseUpdate(ChatRole.Assistant, text);
    }

    public void Dispose() { }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
}
