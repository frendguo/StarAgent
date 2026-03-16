using Microsoft.Extensions.AI;

namespace StarAgent.AgentLoop;

public class ConversationHistory
{
    private readonly List<ChatMessage> _messages = new();
    private readonly ChatMessage _systemMessage;

    public ConversationHistory(string systemPrompt)
    {
        _systemMessage = new ChatMessage(ChatRole.System, systemPrompt);
    }

    public void AddUserMessage(string content)
    {
        _messages.Add(new ChatMessage(ChatRole.User, content));
    }

    public void AddResponse(ChatResponse response)
    {
        _messages.AddMessages(response);
    }

    public void AddToolResults(IList<AIContent> resultContents)
    {
        _messages.Add(new ChatMessage(ChatRole.Tool, resultContents));
    }

    public int MessageCount => _messages.Count + 1; // +1 for system message

    public IList<ChatMessage> GetMessages()
    {
        var messages = new List<ChatMessage>(_messages.Count + 1) { _systemMessage };
        messages.AddRange(_messages);
        return messages;
    }

    public void Clear()
    {
        _messages.Clear();
    }
}
