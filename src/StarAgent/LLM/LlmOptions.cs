namespace StarAgent.LLM;

public class LlmOptions
{
    public string Provider { get; set; } = "Anthropic";
    public string Model { get; set; } = "claude-sonnet-4-6-20250514";
    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "";
    public int MaxTokens { get; set; } = 8192;
}
