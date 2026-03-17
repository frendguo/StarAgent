using Microsoft.Extensions.Logging.Abstractions;
using StarAgent.AgentLoop;
using StarAgent.IntegrationTests.Fixtures;
using StarAgent.LLM;
using StarAgent.Tools;
using StarAgent.Tools.Web;

namespace StarAgent.IntegrationTests.Tools;

public class WebToolChainTests
{
    private readonly AgentOptions _agentOptions = new() { MaxIterations = 10, SystemPrompt = "Test" };
    private readonly LlmOptions _llmOptions = new() { MaxTokens = 1024 };

    private (ToolRegistry registry, FakeFeloApiClient feloClient) CreateRegistryWithWebTools()
    {
        var registry = new ToolRegistry();
        var feloClient = new FakeFeloApiClient();
        var feloOptions = new FeloOptions { MaxResponseLength = 100_000 };

        registry.Register(new WebSearchTool(feloClient));
        registry.Register(new XSearchTweetsTool(feloClient));
        registry.Register(new XUserInfoTool(feloClient));
        registry.Register(new WebFetchTool(feloClient, feloOptions));

        return (registry, feloClient);
    }

    private StarAgent.AgentLoop.AgentLoop CreateAgent(FakeLlmClient client, ToolRegistry registry, TestUserInterface ui)
        => new(client, registry, _agentOptions, _llmOptions, ui, new FakeOutputRenderer(ui),
            NullLogger<StarAgent.AgentLoop.AgentLoop>.Instance);

    [Fact]
    public async Task WebSearch_Should_Route_And_Return_Result()
    {
        var (registry, feloClient) = CreateRegistryWithWebTools();

        // Enqueue Felo API response
        feloClient.EnqueueResponse(new FeloResponse<WebSearchTool.ChatData>
        {
            Data = new WebSearchTool.ChatData
            {
                Answer = "AI is advancing rapidly in 2026.",
                QueryAnalysis = new WebSearchTool.QueryAnalysis { Queries = new List<string> { "AI news 2026" } },
                Resources = new List<WebSearchTool.Resource>
                {
                    new() { Title = "AI Report", Link = "https://example.com/ai", Snippet = "..." }
                }
            }
        });

        var llmClient = new FakeLlmClient();
        llmClient.EnqueueToolCallResponse("web_search", "call-1",
            new Dictionary<string, object?> { ["query"] = "latest AI news" });
        llmClient.EnqueueTextResponse("Here are the latest AI news...");

        var ui = new TestUserInterface("search for AI news", "exit");
        var agent = CreateAgent(llmClient, registry, ui);
        await agent.RunAsync(CancellationToken.None);

        // LLM called twice: tool call + follow-up
        Assert.Equal(2, llmClient.ReceivedCalls.Count);

        // Tool result should contain the answer
        var secondCall = llmClient.ReceivedCalls[1];
        var toolResultMsg = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any());
        var result = toolResultMsg.Content.OfType<ToolResultBlock>().First();
        Assert.Contains("AI is advancing rapidly", result.Content);
        Assert.Contains("Search results for", result.Content);
        Assert.False(result.IsError);

        // Verify Felo API was called with correct endpoint
        Assert.Single(feloClient.ReceivedCalls);
        Assert.Equal("/v2/chat", feloClient.ReceivedCalls[0].Endpoint);
    }

    [Fact]
    public async Task XSearchTweets_Should_Route_Correctly()
    {
        var (registry, feloClient) = CreateRegistryWithWebTools();

        feloClient.EnqueueResponse(new FeloResponse<TweetListData>
        {
            Data = new TweetListData
            {
                Tweets = new List<Tweet>
                {
                    new()
                    {
                        Id = "123",
                        Content = "OpenAI released a new model!",
                        Author = new TweetAuthor
                        {
                            Username = "testuser",
                            DisplayName = "Test User"
                        }
                    }
                }
            }
        });

        var llmClient = new FakeLlmClient();
        llmClient.EnqueueToolCallResponse("x_search_tweets", "call-1",
            new Dictionary<string, object?> { ["query"] = "OpenAI" });
        llmClient.EnqueueTextResponse("Found tweets about OpenAI.");

        var ui = new TestUserInterface("search tweets about OpenAI", "exit");
        var agent = CreateAgent(llmClient, registry, ui);
        await agent.RunAsync(CancellationToken.None);

        Assert.Equal(2, llmClient.ReceivedCalls.Count);
        var secondCall = llmClient.ReceivedCalls[1];
        var result = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any())
            .Content.OfType<ToolResultBlock>().First();
        Assert.Contains("OpenAI released a new model!", result.Content);
        Assert.False(result.IsError);
        Assert.Equal("/v2/x/tweet/search", feloClient.ReceivedCalls[0].Endpoint);
    }

    [Fact]
    public async Task ApiError_Should_Return_IsError_To_LLM()
    {
        var (registry, feloClient) = CreateRegistryWithWebTools();

        feloClient.EnqueueError(new FeloApiException("Rate limit exceeded", statusCode: 429));

        var llmClient = new FakeLlmClient();
        llmClient.EnqueueToolCallResponse("web_search", "call-1",
            new Dictionary<string, object?> { ["query"] = "test" });
        llmClient.EnqueueTextResponse("Sorry, search failed.");

        var ui = new TestUserInterface("search something", "exit");
        var agent = CreateAgent(llmClient, registry, ui);
        await agent.RunAsync(CancellationToken.None);

        // The error should be passed back to LLM as IsError tool result
        Assert.Equal(2, llmClient.ReceivedCalls.Count);
        var secondCall = llmClient.ReceivedCalls[1];
        var result = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any())
            .Content.OfType<ToolResultBlock>().First();
        Assert.True(result.IsError);
        Assert.Contains("Rate limit exceeded", result.Content);
    }

    [Fact]
    public async Task UnregisteredWebTool_Should_Return_ToolNotFound()
    {
        // Registry WITHOUT web tools
        var registry = new ToolRegistry();
        registry.Register(new ReadFileTool());

        var llmClient = new FakeLlmClient();
        llmClient.EnqueueToolCallResponse("web_search", "call-1",
            new Dictionary<string, object?> { ["query"] = "test" });
        llmClient.EnqueueTextResponse("Tool not available.");

        var ui = new TestUserInterface("search the web", "exit");
        var agent = CreateAgent(llmClient, registry, ui);
        await agent.RunAsync(CancellationToken.None);

        Assert.Equal(2, llmClient.ReceivedCalls.Count);
        var secondCall = llmClient.ReceivedCalls[1];
        var result = secondCall.First(m => m.Content.OfType<ToolResultBlock>().Any())
            .Content.OfType<ToolResultBlock>().First();
        Assert.True(result.IsError);
        Assert.Contains("not found", result.Content, StringComparison.OrdinalIgnoreCase);
    }
}
