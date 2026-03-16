using Microsoft.Extensions.AI;
using StarAgent.AgentLoop;

namespace StarAgent.Tests.AgentLoop;

public class ConversationHistoryTests
{
    [Fact]
    public void Should_Include_SystemPrompt_First()
    {
        var history = new ConversationHistory("You are a test assistant.");
        var messages = history.GetMessages();

        Assert.NotEmpty(messages);
        Assert.Equal(ChatRole.System, messages[0].Role);
        Assert.Contains("test assistant", messages[0].Text);
    }

    [Fact]
    public void Should_Maintain_Message_Order()
    {
        var history = new ConversationHistory("system");
        history.AddUserMessage("user1");

        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, "assistant1"));
        history.AddResponse(response);

        history.AddUserMessage("user2");

        var messages = history.GetMessages();

        Assert.Equal(ChatRole.System, messages[0].Role);
        Assert.Equal(ChatRole.User, messages[1].Role);
        Assert.Equal(ChatRole.Assistant, messages[2].Role);
        Assert.Equal(ChatRole.User, messages[3].Role);
    }

    [Fact]
    public void Should_Clear_History()
    {
        var history = new ConversationHistory("system prompt");
        history.AddUserMessage("hello");

        history.Clear();

        var messages = history.GetMessages();
        // Should only contain the system prompt
        Assert.Single(messages);
        Assert.Equal(ChatRole.System, messages[0].Role);
    }
}
