using System.Text.Json;

namespace StarAgent.LLM;

public interface ILlmClient
{
    IAsyncEnumerable<LlmStreamEvent> StreamAsync(
        IList<LlmMessage> messages,
        LlmRequestOptions options,
        CancellationToken ct = default);
}

public class LlmRequestOptions
{
    public string? SystemPrompt { get; set; }
    public int MaxTokens { get; set; } = 8192;
    public IList<LlmToolDefinition>? Tools { get; set; }
}

public class LlmToolDefinition
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required JsonElement InputSchema { get; init; }
}
