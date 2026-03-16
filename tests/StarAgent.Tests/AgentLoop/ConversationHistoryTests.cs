using StarAgent.AgentLoop;
using StarAgent.LLM;

namespace StarAgent.Tests.AgentLoop;

public class ConversationHistoryTests
{
    [Fact]
    public void Should_Store_SystemPrompt()
    {
        var history = new ConversationHistory("You are a test assistant.");
        Assert.Equal("You are a test assistant.", history.SystemPrompt);
        // Messages list should be empty initially
        Assert.Empty(history.GetMessages());
    }

    [Fact]
    public void Should_Maintain_Message_Order()
    {
        var history = new ConversationHistory("system");
        history.AddUserMessage("user1");

        var response = new LlmResponse
        {
            ContentBlocks = [new TextBlock("assistant1")],
            StopReason = "end_turn"
        };
        history.AddAssistantResponse(response);

        history.AddUserMessage("user2");

        var messages = history.GetMessages();

        Assert.Equal(3, messages.Count);
        Assert.Equal(LlmRole.User, messages[0].Role);
        Assert.Equal(LlmRole.Assistant, messages[1].Role);
        Assert.Equal(LlmRole.User, messages[2].Role);
    }

    [Fact]
    public void Should_Clear_History()
    {
        var history = new ConversationHistory("system prompt");
        history.AddUserMessage("hello");

        history.Clear();

        var messages = history.GetMessages();
        Assert.Empty(messages);
        // System prompt should still be accessible
        Assert.Equal("system prompt", history.SystemPrompt);
    }
}
