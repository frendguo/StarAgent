using NSubstitute;
using NSubstitute.ExceptionExtensions;
using StarAgent.Tools.Web;

namespace StarAgent.Tests.Tools.Web;

public class XSearchTweetsToolTests
{
    private readonly IFeloApiClient _client;
    private readonly XSearchTweetsTool _tool;

    public XSearchTweetsToolTests()
    {
        _client = Substitute.For<IFeloApiClient>();
        _tool = new XSearchTweetsTool(_client);
    }

    [Fact]
    public void Name_ReturnsXSearchTweets()
    {
        Assert.Equal("x_search_tweets", _tool.Name);
    }

    [Fact]
    public void ParameterSchema_ContainsQueryAndLimit()
    {
        var schema = _tool.ParameterSchema;
        var props = schema.GetProperty("properties");
        Assert.True(props.TryGetProperty("query", out _));
        Assert.True(props.TryGetProperty("limit", out _));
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
    public async Task ExecuteAsync_SuccessfulSearch_ReturnsFormattedTweets()
    {
        var response = new FeloResponse<TweetListData>
        {
            Data = new TweetListData
            {
                Tweets = new List<Tweet>
                {
                    new()
                    {
                        Content = "Hello world tweet",
                        Author = new TweetAuthor
                        {
                            Username = "testuser",
                            DisplayName = "Test User",
                            BlueVerified = true
                        },
                        Metrics = new TweetMetrics
                        {
                            FavoriteCount = 100,
                            RetweetCount = 50,
                            ReplyCount = 10,
                            ViewCount = 1000
                        },
                        CreatedAt = "2025-01-01",
                        Url = "https://x.com/testuser/status/123"
                    }
                }
            }
        };

        _client.PostAsync<XSearchTweetsTool.TweetSearchRequest, FeloResponse<TweetListData>>(
            Arg.Any<string>(), Arg.Any<XSearchTweetsTool.TweetSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("test query"));

        Assert.False(result.IsError);
        Assert.Contains("Found 1 tweets", result.Content);
        Assert.Contains("@testuser", result.Content);
        Assert.Contains("\u2713", result.Content); // verified checkmark
        Assert.Contains("Hello world tweet", result.Content);
        Assert.Contains("Likes: 100", result.Content);
        Assert.Contains("Retweets: 50", result.Content);
        Assert.Contains("2025-01-01", result.Content);
        Assert.Contains("https://x.com/testuser/status/123", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_NoTweets_ReturnsNoTweetsFound()
    {
        var response = new FeloResponse<TweetListData>
        {
            Data = new TweetListData
            {
                Tweets = new List<Tweet>()
            }
        };

        _client.PostAsync<XSearchTweetsTool.TweetSearchRequest, FeloResponse<TweetListData>>(
            Arg.Any<string>(), Arg.Any<XSearchTweetsTool.TweetSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("no results"));

        Assert.False(result.IsError);
        Assert.Contains("No tweets found", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_NullTweets_ReturnsNoTweetsFound()
    {
        var response = new FeloResponse<TweetListData>
        {
            Data = new TweetListData
            {
                Tweets = null
            }
        };

        _client.PostAsync<XSearchTweetsTool.TweetSearchRequest, FeloResponse<TweetListData>>(
            Arg.Any<string>(), Arg.Any<XSearchTweetsTool.TweetSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("test"));

        Assert.False(result.IsError);
        Assert.Contains("No tweets found", result.Content);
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
    public async Task ExecuteAsync_FeloApiException_ReturnsError()
    {
        _client.PostAsync<XSearchTweetsTool.TweetSearchRequest, FeloResponse<TweetListData>>(
            Arg.Any<string>(), Arg.Any<XSearchTweetsTool.TweetSearchRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new FeloApiException("Rate limited", 429));

        var result = await _tool.ExecuteAsync(Args("test"));

        Assert.True(result.IsError);
        Assert.Contains("Tweet search failed", result.Content);
        Assert.Contains("Rate limited", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_WithLimit_PassesLimitToRequest()
    {
        var response = new FeloResponse<TweetListData>
        {
            Data = new TweetListData { Tweets = new List<Tweet>() }
        };

        _client.PostAsync<XSearchTweetsTool.TweetSearchRequest, FeloResponse<TweetListData>>(
            Arg.Any<string>(), Arg.Any<XSearchTweetsTool.TweetSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["query"] = "test",
            ["limit"] = 5
        });

        await _client.Received(1).PostAsync<XSearchTweetsTool.TweetSearchRequest, FeloResponse<TweetListData>>(
            "/v2/x/tweet/search",
            Arg.Is<XSearchTweetsTool.TweetSearchRequest>(r => r.Query == "test" && r.Limit == 5),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_DefaultLimit_Is10()
    {
        var response = new FeloResponse<TweetListData>
        {
            Data = new TweetListData { Tweets = new List<Tweet>() }
        };

        _client.PostAsync<XSearchTweetsTool.TweetSearchRequest, FeloResponse<TweetListData>>(
            Arg.Any<string>(), Arg.Any<XSearchTweetsTool.TweetSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        await _tool.ExecuteAsync(Args("test"));

        await _client.Received(1).PostAsync<XSearchTweetsTool.TweetSearchRequest, FeloResponse<TweetListData>>(
            "/v2/x/tweet/search",
            Arg.Is<XSearchTweetsTool.TweetSearchRequest>(r => r.Limit == 10),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UnverifiedAuthor_NoCheckmark()
    {
        var response = new FeloResponse<TweetListData>
        {
            Data = new TweetListData
            {
                Tweets = new List<Tweet>
                {
                    new()
                    {
                        Content = "Not verified",
                        Author = new TweetAuthor
                        {
                            Username = "regularuser",
                            DisplayName = "Regular",
                            BlueVerified = false
                        }
                    }
                }
            }
        };

        _client.PostAsync<XSearchTweetsTool.TweetSearchRequest, FeloResponse<TweetListData>>(
            Arg.Any<string>(), Arg.Any<XSearchTweetsTool.TweetSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("test"));

        Assert.False(result.IsError);
        Assert.Contains("@regularuser", result.Content);
        Assert.DoesNotContain("\u2713", result.Content);
    }

    private static Dictionary<string, object?> Args(string query) =>
        new() { ["query"] = query };
}
