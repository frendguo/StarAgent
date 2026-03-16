namespace StarAgent.LLM;

public class LlmResponse
{
    public required IList<LlmContentBlock> ContentBlocks { get; init; }
    public string? StopReason { get; init; }
    public int InputTokens { get; init; }
    public int OutputTokens { get; init; }
}
