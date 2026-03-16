using System.Runtime.CompilerServices;
using StarAgent.LLM;

namespace StarAgent.IntegrationTests.Fixtures;

public class FakeLlmClient : ILlmClient
{
    private readonly Queue<LlmResponse> _responses = new();

    public void EnqueueTextResponse(string text)
    {
        _responses.Enqueue(new LlmResponse
        {
            ContentBlocks = [new TextBlock(text)],
            StopReason = "end_turn"
        });
    }

    public void EnqueueToolCallResponse(string toolName, string callId, IDictionary<string, object?>? arguments = null)
    {
        var argsJson = arguments is { Count: > 0 }
            ? System.Text.Json.JsonSerializer.Serialize(arguments)
            : "{}";

        _responses.Enqueue(new LlmResponse
        {
            ContentBlocks = [new ToolCallBlock(callId, toolName, argsJson)],
            StopReason = "tool_use"
        });
    }

    public void EnqueueMultiToolCallResponse(params (string toolName, string callId, IDictionary<string, object?> arguments)[] calls)
    {
        var blocks = calls.Select(c =>
        {
            var json = c.arguments is { Count: > 0 }
                ? System.Text.Json.JsonSerializer.Serialize(c.arguments)
                : "{}";
            return (LlmContentBlock)new ToolCallBlock(c.callId, c.toolName, json);
        }).ToList();

        _responses.Enqueue(new LlmResponse
        {
            ContentBlocks = blocks,
            StopReason = "tool_use"
        });
    }

    public List<List<LlmMessage>> ReceivedCalls { get; } = new();
    public List<LlmRequestOptions> ReceivedOptions { get; } = new();

    public IAsyncEnumerable<LlmStreamEvent> StreamAsync(
        IList<LlmMessage> messages,
        LlmRequestOptions options,
        CancellationToken ct = default)
    {
        ReceivedCalls.Add(messages.ToList());
        ReceivedOptions.Add(options);

        if (_responses.Count == 0)
            throw new InvalidOperationException("FakeLlmClient: no more enqueued responses.");

        return YieldEvents(_responses.Dequeue());
    }

    private static async IAsyncEnumerable<LlmStreamEvent> YieldEvents(
        LlmResponse response, [EnumeratorCancellation] CancellationToken ct = default)
    {
        foreach (var block in response.ContentBlocks)
        {
            switch (block)
            {
                case TextBlock tb:
                    yield return new TextDeltaEvent(tb.Text);
                    break;
                case ToolCallBlock tcb:
                    yield return new ToolUseStartEvent(0, tcb.Id, tcb.Name);
                    if (tcb.InputJson != "{}")
                        yield return new InputJsonDeltaEvent(0, tcb.InputJson);
                    break;
            }
        }

        yield return new MessageCompleteEvent(response);
    }
}
