namespace StarAgent.AgentLoop;

public class AgentOptions
{
    public int MaxIterations { get; set; } = 50;
    public string SystemPrompt { get; set; } = "You are a helpful Windows assistant.";
}
