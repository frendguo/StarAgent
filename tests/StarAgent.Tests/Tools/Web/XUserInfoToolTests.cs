using NSubstitute;
using NSubstitute.ExceptionExtensions;
using StarAgent.Tools.Web;

namespace StarAgent.Tests.Tools.Web;

public class XUserInfoToolTests
{
    private readonly IFeloApiClient _client;
    private readonly XUserInfoTool _tool;

    public XUserInfoToolTests()
    {
        _client = Substitute.For<IFeloApiClient>();
        _tool = new XUserInfoTool(_client);
    }

    [Fact]
    public void Name_ReturnsXUserInfo()
    {
        Assert.Equal("x_user_info", _tool.Name);
    }

    [Fact]
    public void ParameterSchema_ContainsActionProperty()
    {
        var schema = _tool.ParameterSchema;
        var props = schema.GetProperty("properties");
        Assert.True(props.TryGetProperty("action", out _));
        Assert.True(props.TryGetProperty("username", out _));
        Assert.True(props.TryGetProperty("tweet_id", out _));
        Assert.True(props.TryGetProperty("limit", out _));
    }

    [Fact]
    public void ParameterSchema_ActionIsRequired()
    {
        var schema = _tool.ParameterSchema;
        var required = schema.GetProperty("required");
        var requiredList = new List<string>();
        foreach (var item in required.EnumerateArray())
            requiredList.Add(item.GetString()!);

        Assert.Contains("action", requiredList);
    }

    // --- user_info action ---

    [Fact]
    public async Task ExecuteAsync_UserInfo_ReturnsFormattedProfile()
    {
        var response = new FeloResponse<XUserInfoTool.UserInfoData>
        {
            Data = new XUserInfoTool.UserInfoData
            {
                Users = new List<XUserInfoTool.UserProfile>
                {
                    new()
                    {
                        Username = "testuser",
                        DisplayName = "Test User",
                        UserId = "12345",
                        FollowersCount = 1500,
                        FollowingCount = 200,
                        TweetCount = 5000,
                        FavoritesCount = 3000,
                        BlueVerified = true,
                        Description = "A test bio",
                        Location = "San Francisco",
                        CreatedAt = "2020-01-01"
                    }
                }
            }
        };

        _client.PostAsync<XUserInfoTool.UserInfoRequest, FeloResponse<XUserInfoTool.UserInfoData>>(
            Arg.Any<string>(), Arg.Any<XUserInfoTool.UserInfoRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(UserInfoArgs("testuser"));

        Assert.False(result.IsError);
        Assert.Contains("@testuser", result.Content);
        Assert.Contains("Test User", result.Content);
        Assert.Contains("1.5K", result.Content); // FormatCount for 1500
        Assert.Contains("Verified: Yes", result.Content);
        Assert.Contains("A test bio", result.Content);
        Assert.Contains("San Francisco", result.Content);
        Assert.Contains("2020-01-01", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_UserInfo_StripsAtPrefix()
    {
        var response = new FeloResponse<XUserInfoTool.UserInfoData>
        {
            Data = new XUserInfoTool.UserInfoData
            {
                Users = new List<XUserInfoTool.UserProfile>
                {
                    new() { Username = "testuser", DisplayName = "Test" }
                }
            }
        };

        _client.PostAsync<XUserInfoTool.UserInfoRequest, FeloResponse<XUserInfoTool.UserInfoData>>(
            Arg.Any<string>(), Arg.Any<XUserInfoTool.UserInfoRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        await _tool.ExecuteAsync(UserInfoArgs("@testuser"));

        await _client.Received(1).PostAsync<XUserInfoTool.UserInfoRequest, FeloResponse<XUserInfoTool.UserInfoData>>(
            "/v2/x/user/info",
            Arg.Is<XUserInfoTool.UserInfoRequest>(r => r.Usernames[0] == "testuser"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UserInfo_NoUsersFound_ReturnsNotFound()
    {
        var response = new FeloResponse<XUserInfoTool.UserInfoData>
        {
            Data = new XUserInfoTool.UserInfoData
            {
                Users = new List<XUserInfoTool.UserProfile>()
            }
        };

        _client.PostAsync<XUserInfoTool.UserInfoRequest, FeloResponse<XUserInfoTool.UserInfoData>>(
            Arg.Any<string>(), Arg.Any<XUserInfoTool.UserInfoRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(UserInfoArgs("nobody"));

        Assert.False(result.IsError);
        Assert.Contains("not found", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_UserInfo_MissingUsername_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["action"] = "user_info"
        });

        Assert.True(result.IsError);
        Assert.Contains("'username' is required", result.Content);
    }

    // --- user_tweets action ---

    [Fact]
    public async Task ExecuteAsync_UserTweets_ReturnsFormattedTweets()
    {
        var response = new FeloResponse<TweetListData>
        {
            Data = new TweetListData
            {
                Tweets = new List<Tweet>
                {
                    new()
                    {
                        Content = "A user tweet",
                        Author = new TweetAuthor
                        {
                            Username = "testuser",
                            DisplayName = "Test User"
                        }
                    }
                }
            }
        };

        _client.PostAsync<XUserInfoTool.UserTweetsRequest, FeloResponse<TweetListData>>(
            Arg.Any<string>(), Arg.Any<XUserInfoTool.UserTweetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["action"] = "user_tweets",
            ["username"] = "testuser"
        });

        Assert.False(result.IsError);
        Assert.Contains("A user tweet", result.Content);
        Assert.Contains("@testuser", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_UserTweets_MissingUsername_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["action"] = "user_tweets"
        });

        Assert.True(result.IsError);
        Assert.Contains("'username' is required", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_UserTweets_WithLimit_PassesLimitToRequest()
    {
        var response = new FeloResponse<TweetListData>
        {
            Data = new TweetListData
            {
                Tweets = new List<Tweet>()
            }
        };

        _client.PostAsync<XUserInfoTool.UserTweetsRequest, FeloResponse<TweetListData>>(
            Arg.Any<string>(), Arg.Any<XUserInfoTool.UserTweetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["action"] = "user_tweets",
            ["username"] = "user1",
            ["limit"] = 5
        });

        await _client.Received(1).PostAsync<XUserInfoTool.UserTweetsRequest, FeloResponse<TweetListData>>(
            "/v2/x/user/tweets",
            Arg.Is<XUserInfoTool.UserTweetsRequest>(r => r.Username == "user1" && r.Limit == 5),
            Arg.Any<CancellationToken>());
    }

    // --- tweet_replies action ---

    [Fact]
    public async Task ExecuteAsync_TweetReplies_ReturnsFormattedReplies()
    {
        var response = new FeloResponse<XUserInfoTool.TweetRepliesData>
        {
            Data = new XUserInfoTool.TweetRepliesData
            {
                Results = new List<XUserInfoTool.ReplyGroup>
                {
                    new()
                    {
                        Replies = new List<Tweet>
                        {
                            new()
                            {
                                Content = "Great tweet!",
                                Author = new TweetAuthor
                                {
                                    Username = "replier"
                                },
                                Metrics = new TweetMetrics
                                {
                                    FavoriteCount = 5,
                                    RetweetCount = 1
                                },
                                CreatedAt = "2025-03-01"
                            }
                        }
                    }
                }
            }
        };

        _client.PostAsync<XUserInfoTool.TweetRepliesRequest, FeloResponse<XUserInfoTool.TweetRepliesData>>(
            Arg.Any<string>(), Arg.Any<XUserInfoTool.TweetRepliesRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(TweetRepliesArgs("123456"));

        Assert.False(result.IsError);
        Assert.Contains("Replies to tweet 123456", result.Content);
        Assert.Contains("@replier", result.Content);
        Assert.Contains("Great tweet!", result.Content);
        Assert.Contains("Likes: 5", result.Content);
        Assert.Contains("2025-03-01", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_TweetReplies_NoReplies_ReturnsNoRepliesMessage()
    {
        var response = new FeloResponse<XUserInfoTool.TweetRepliesData>
        {
            Data = new XUserInfoTool.TweetRepliesData
            {
                Results = new List<XUserInfoTool.ReplyGroup>
                {
                    new() { Replies = new List<Tweet>() }
                }
            }
        };

        _client.PostAsync<XUserInfoTool.TweetRepliesRequest, FeloResponse<XUserInfoTool.TweetRepliesData>>(
            Arg.Any<string>(), Arg.Any<XUserInfoTool.TweetRepliesRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(TweetRepliesArgs("999"));

        Assert.False(result.IsError);
        Assert.Contains("No replies found", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_TweetReplies_MissingTweetId_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["action"] = "tweet_replies"
        });

        Assert.True(result.IsError);
        Assert.Contains("'tweet_id' is required", result.Content);
    }

    // --- Invalid action ---

    [Fact]
    public async Task ExecuteAsync_InvalidAction_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["action"] = "invalid_action"
        });

        Assert.True(result.IsError);
        Assert.Contains("Invalid action", result.Content);
        Assert.Contains("invalid_action", result.Content);
    }

    // --- Missing action ---

    [Fact]
    public async Task ExecuteAsync_MissingAction_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>());

        Assert.True(result.IsError);
        Assert.Contains("'action' is required", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyAction_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["action"] = ""
        });

        Assert.True(result.IsError);
        Assert.Contains("'action' is required", result.Content);
    }

    // --- FeloApiException ---

    [Fact]
    public async Task ExecuteAsync_FeloApiException_ReturnsError()
    {
        _client.PostAsync<XUserInfoTool.UserInfoRequest, FeloResponse<XUserInfoTool.UserInfoData>>(
            Arg.Any<string>(), Arg.Any<XUserInfoTool.UserInfoRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new FeloApiException("Service unavailable", 503));

        var result = await _tool.ExecuteAsync(UserInfoArgs("testuser"));

        Assert.True(result.IsError);
        Assert.Contains("X API request failed", result.Content);
        Assert.Contains("Service unavailable", result.Content);
    }

    private static Dictionary<string, object?> UserInfoArgs(string username) =>
        new()
        {
            ["action"] = "user_info",
            ["username"] = username
        };

    private static Dictionary<string, object?> TweetRepliesArgs(string tweetId) =>
        new()
        {
            ["action"] = "tweet_replies",
            ["tweet_id"] = tweetId
        };
}
