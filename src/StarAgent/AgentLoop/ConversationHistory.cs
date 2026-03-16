using StarAgent.LLM;

namespace StarAgent.AgentLoop;

public class ConversationHistory
{
    private readonly List<LlmMessage> _messages = new();

    public string SystemPrompt { get; }

    public ConversationHistory(string systemPrompt)
    {
        SystemPrompt = systemPrompt;
    }

    public void AddUserMessage(string content)
    {
        _messages.Add(LlmMessage.User(content));
    }

    public void AddAssistantResponse(LlmResponse response)
    {
        _messages.Add(LlmMessage.Assistant(response.ContentBlocks));
    }

    public void AddToolResults(IList<ToolResultBlock> results)
    {
        _messages.Add(LlmMessage.ToolResults(results));
    }

    public int MessageCount => _messages.Count;

    public IList<LlmMessage> GetMessages() => _messages.ToList();

    public void Clear()
    {
        _messages.Clear();
    }
}
