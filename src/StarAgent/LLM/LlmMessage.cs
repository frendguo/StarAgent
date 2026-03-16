namespace StarAgent.LLM;

public class LlmMessage
{
    public required LlmRole Role { get; init; }
    public required IList<LlmContentBlock> Content { get; init; }

    public static LlmMessage User(string text)
        => new() { Role = LlmRole.User, Content = [new TextBlock(text)] };

    public static LlmMessage Assistant(IList<LlmContentBlock> blocks)
        => new() { Role = LlmRole.Assistant, Content = blocks };

    public static LlmMessage ToolResults(IList<ToolResultBlock> results)
        => new() { Role = LlmRole.User, Content = results.Cast<LlmContentBlock>().ToList() };
}

public enum LlmRole
{
    User,
    Assistant
}
