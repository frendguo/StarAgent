using NSubstitute;
using NSubstitute.ExceptionExtensions;
using StarAgent.Tools.Web;

namespace StarAgent.Tests.Tools.Web;

public class WebSearchToolTests
{
    private readonly IFeloApiClient _client;
    private readonly WebSearchTool _tool;

    public WebSearchToolTests()
    {
        _client = Substitute.For<IFeloApiClient>();
        _tool = new WebSearchTool(_client);
    }

    [Fact]
    public void Name_ReturnsWebSearch()
    {
        Assert.Equal("web_search", _tool.Name);
    }

    [Fact]
    public void ParameterSchema_ContainsQueryProperty()
    {
        var schema = _tool.ParameterSchema;
        Assert.Equal("object", schema.GetProperty("type").GetString());
        Assert.True(schema.GetProperty("properties").TryGetProperty("query", out _));
    }

    [Fact]
    public void ParameterSchema_QueryIsRequired()
    {
        var schema = _tool.ParameterSchema;
        var required = schema.GetProperty("required");
        var requiredList = new List<string>();
        foreach (var item in required.EnumerateArray())
            requiredList.Add(item.GetString()!);

        Assert.Contains("query", requiredList);
    }

    [Fact]
    public async Task ExecuteAsync_SuccessfulSearch_ReturnsFormattedResult()
    {
        var response = new FeloResponse<WebSearchTool.ChatData>
        {
            Data = new WebSearchTool.ChatData
            {
                Answer = "The answer is 42.",
                Resources = new List<WebSearchTool.Resource>
                {
                    new() { Title = "Source One", Link = "https://example.com/1" },
                    new() { Title = "Source Two", Link = "https://example.com/2" }
                },
                QueryAnalysis = new WebSearchTool.QueryAnalysis
                {
                    Queries = new List<string> { "optimized query 1", "optimized query 2" }
                }
            }
        };

        _client.PostAsync<WebSearchTool.ChatRequest, FeloResponse<WebSearchTool.ChatData>>(
            Arg.Any<string>(), Arg.Any<WebSearchTool.ChatRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("test query"));

        Assert.False(result.IsError);
        Assert.Contains("Search results for \"test query\"", result.Content);
        Assert.Contains("The answer is 42.", result.Content);
        Assert.Contains("Sources:", result.Content);
        Assert.Contains("[1] Source One", result.Content);
        Assert.Contains("https://example.com/1", result.Content);
        Assert.Contains("[2] Source Two", result.Content);
        Assert.Contains("Optimized queries:", result.Content);
        Assert.Contains("optimized query 1", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyAnswer_ReturnsNoResultsFound()
    {
        var response = new FeloResponse<WebSearchTool.ChatData>
        {
            Data = new WebSearchTool.ChatData
            {
                Answer = null
            }
        };

        _client.PostAsync<WebSearchTool.ChatRequest, FeloResponse<WebSearchTool.ChatData>>(
            Arg.Any<string>(), Arg.Any<WebSearchTool.ChatRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("empty query"));

        Assert.False(result.IsError);
        Assert.Contains("No results found.", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_NoResources_OmitsSourcesSection()
    {
        var response = new FeloResponse<WebSearchTool.ChatData>
        {
            Data = new WebSearchTool.ChatData
            {
                Answer = "Some answer",
                Resources = null
            }
        };

        _client.PostAsync<WebSearchTool.ChatRequest, FeloResponse<WebSearchTool.ChatData>>(
            Arg.Any<string>(), Arg.Any<WebSearchTool.ChatRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("test"));

        Assert.False(result.IsError);
        Assert.DoesNotContain("Sources:", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_NoQueryAnalysis_OmitsOptimizedQueries()
    {
        var response = new FeloResponse<WebSearchTool.ChatData>
        {
            Data = new WebSearchTool.ChatData
            {
                Answer = "Some answer",
                QueryAnalysis = null
            }
        };

        _client.PostAsync<WebSearchTool.ChatRequest, FeloResponse<WebSearchTool.ChatData>>(
            Arg.Any<string>(), Arg.Any<WebSearchTool.ChatRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("test"));

        Assert.False(result.IsError);
        Assert.DoesNotContain("Optimized queries:", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_MissingQuery_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>());

        Assert.True(result.IsError);
        Assert.Contains("'query' is required", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyQuery_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(Args(""));

        Assert.True(result.IsError);
        Assert.Contains("'query' is required", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_WhitespaceQuery_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(Args("   "));

        Assert.True(result.IsError);
        Assert.Contains("'query' is required", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_NullQuery_ReturnsError()
    {
        var args = new Dictionary<string, object?> { ["query"] = null };

        var result = await _tool.ExecuteAsync(args);

        Assert.True(result.IsError);
        Assert.Contains("'query' is required", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_FeloApiException_ReturnsError()
    {
        _client.PostAsync<WebSearchTool.ChatRequest, FeloResponse<WebSearchTool.ChatData>>(
            Arg.Any<string>(), Arg.Any<WebSearchTool.ChatRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new FeloApiException("API error", 500));

        var result = await _tool.ExecuteAsync(Args("test"));

        Assert.True(result.IsError);
        Assert.Contains("Web search failed", result.Content);
        Assert.Contains("API error", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_PostsToCorrectEndpoint()
    {
        var response = new FeloResponse<WebSearchTool.ChatData>
        {
            Data = new WebSearchTool.ChatData { Answer = "ok" }
        };

        _client.PostAsync<WebSearchTool.ChatRequest, FeloResponse<WebSearchTool.ChatData>>(
            Arg.Any<string>(), Arg.Any<WebSearchTool.ChatRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        await _tool.ExecuteAsync(Args("test query"));

        await _client.Received(1).PostAsync<WebSearchTool.ChatRequest, FeloResponse<WebSearchTool.ChatData>>(
            "/v2/chat", Arg.Is<WebSearchTool.ChatRequest>(r => r.Query == "test query"), Arg.Any<CancellationToken>());
    }

    private static Dictionary<string, object?> Args(string query) =>
        new() { ["query"] = query };
}
