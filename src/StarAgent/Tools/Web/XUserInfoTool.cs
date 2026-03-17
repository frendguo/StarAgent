using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarAgent.Tools.Web;

public class XUserInfoTool : ITool
{
    private const string ActionUserInfo = "user_info";
    private const string ActionUserTweets = "user_tweets";
    private const string ActionTweetReplies = "tweet_replies";

    private static readonly JsonElement s_parameterSchema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "action": {
              "type": "string",
              "description": "Action to perform: 'user_info' for profile, 'user_tweets' for recent tweets, 'tweet_replies' for replies to a tweet"
            },
            "username": {
              "type": "string",
              "description": "X username (required for user_info and user_tweets actions)"
            },
            "tweet_id": {
              "type": "string",
              "description": "Tweet ID (required for tweet_replies action)"
            },
            "limit": {
              "type": "integer",
              "description": "Maximum number of results to return (default: 10)"
            }
          },
          "required": ["action"]
        }
        """).RootElement.Clone();

    private readonly IFeloApiClient _client;

    public XUserInfoTool(IFeloApiClient client)
    {
        _client = client;
    }

    public string Name => "x_user_info";
    public string Description => "Get X (Twitter) user profile, user tweets, or tweet replies. Use action parameter: 'user_info' for profile, 'user_tweets' for recent tweets, 'tweet_replies' for replies to a tweet.";
    public JsonElement ParameterSchema => s_parameterSchema;

    public async Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default)
    {
        if (!parameters.TryGetValue("action", out var actionObj) || actionObj is not string action || string.IsNullOrWhiteSpace(action))
            return new ToolResult("Parameter 'action' is required.", IsError: true);

        try
        {
            return action switch
            {
                ActionUserInfo => await HandleUserInfoAsync(parameters, ct),
                ActionUserTweets => await HandleUserTweetsAsync(parameters, ct),
                ActionTweetReplies => await HandleTweetRepliesAsync(parameters, ct),
                _ => new ToolResult($"Invalid action '{action}'. Supported: {ActionUserInfo}, {ActionUserTweets}, {ActionTweetReplies}", IsError: true)
            };
        }
        catch (FeloApiException ex)
        {
            return new ToolResult($"X API request failed: {ex.Message}", IsError: true);
        }
    }

    private static string? GetUsername(IDictionary<string, object?> parameters)
    {
        if (parameters.TryGetValue("username", out var obj) && obj is string u && !string.IsNullOrWhiteSpace(u))
            return u.TrimStart('@');
        return null;
    }

    private async Task<ToolResult> HandleUserInfoAsync(IDictionary<string, object?> parameters, CancellationToken ct)
    {
        var username = GetUsername(parameters);
        if (username is null)
            return new ToolResult("Parameter 'username' is required when action is 'user_info' or 'user_tweets'.", IsError: true);

        var response = await _client.PostAsync<UserInfoRequest, FeloResponse<UserInfoData>>(
            "/v2/x/user/info", new UserInfoRequest([username]), ct);

        var users = response.Data?.Users;
        if (users is null || users.Count == 0)
            return new ToolResult($"User @{username} not found.");

        var sb = new StringBuilder();
        foreach (var user in users)
        {
            sb.AppendLine($"@{user.Username} ({user.DisplayName})");
            sb.AppendLine($"  User ID: {user.UserId}");
            sb.AppendLine($"  Followers: {TweetFormatter.FormatCount(user.FollowersCount)} | Following: {TweetFormatter.FormatCount(user.FollowingCount)}");
            sb.AppendLine($"  Tweets: {TweetFormatter.FormatCount(user.TweetCount)} | Likes: {TweetFormatter.FormatCount(user.FavoritesCount)}");
            if (user.BlueVerified) sb.AppendLine("  Verified: Yes");
            if (!string.IsNullOrEmpty(user.Description)) sb.AppendLine($"  Bio: {user.Description}");
            if (!string.IsNullOrEmpty(user.Location)) sb.AppendLine($"  Location: {user.Location}");
            if (!string.IsNullOrEmpty(user.CreatedAt)) sb.AppendLine($"  Joined: {user.CreatedAt}");
            sb.AppendLine();
        }

        return new ToolResult(sb.ToString().TrimEnd());
    }

    private async Task<ToolResult> HandleUserTweetsAsync(IDictionary<string, object?> parameters, CancellationToken ct)
    {
        var username = GetUsername(parameters);
        if (username is null)
            return new ToolResult("Parameter 'username' is required when action is 'user_info' or 'user_tweets'.", IsError: true);

        var limit = parameters.TryGetValue("limit", out var limitObj) ? ParameterConverter.ToInt(limitObj, 10) : 10;

        var response = await _client.PostAsync<UserTweetsRequest, FeloResponse<TweetListData>>(
            "/v2/x/user/tweets", new UserTweetsRequest(username, limit), ct);

        return new ToolResult(TweetFormatter.FormatTweets(response.Data?.Tweets, $"@{username}"));
    }

    private async Task<ToolResult> HandleTweetRepliesAsync(IDictionary<string, object?> parameters, CancellationToken ct)
    {
        if (!parameters.TryGetValue("tweet_id", out var tweetObj) || tweetObj is not string tweetId || string.IsNullOrWhiteSpace(tweetId))
            return new ToolResult("Parameter 'tweet_id' is required when action is 'tweet_replies'.", IsError: true);

        var limit = parameters.TryGetValue("limit", out var limitObj) ? ParameterConverter.ToInt(limitObj, 10) : 10;

        var response = await _client.PostAsync<TweetRepliesRequest, FeloResponse<TweetRepliesData>>(
            "/v2/x/tweet/replies", new TweetRepliesRequest([tweetId], limit), ct);

        var allReplies = response.Data?.Results?.SelectMany(r => r.Replies ?? []);
        var sb = new StringBuilder();
        var count = 0;

        foreach (var reply in allReplies ?? [])
        {
            if (count == 0)
            {
                sb.AppendLine($"Replies to tweet {tweetId}:");
                sb.AppendLine();
            }
            sb.AppendLine($"@{reply.Author?.Username ?? "unknown"}: {reply.Content}");
            if (reply.Metrics is { } m)
                sb.AppendLine($"  Likes: {m.FavoriteCount} | Retweets: {m.RetweetCount}");
            if (!string.IsNullOrEmpty(reply.CreatedAt))
                sb.AppendLine($"  Posted: {reply.CreatedAt}");
            sb.AppendLine();
            count++;
        }

        if (count == 0)
            return new ToolResult($"No replies found for tweet {tweetId}.");

        return new ToolResult(sb.ToString().TrimEnd());
    }

    // DTOs
    internal record UserInfoRequest(
        [property: JsonPropertyName("usernames")] string[] Usernames);

    internal record UserTweetsRequest(
        [property: JsonPropertyName("username")] string Username,
        [property: JsonPropertyName("limit")] int Limit);

    internal record TweetRepliesRequest(
        [property: JsonPropertyName("tweet_ids")] string[] TweetIds,
        [property: JsonPropertyName("limit")] int Limit);

    internal class UserInfoData
    {
        [JsonPropertyName("users")]
        public List<UserProfile>? Users { get; set; }
    }

    internal class UserProfile
    {
        [JsonPropertyName("username")] public string? Username { get; set; }
        [JsonPropertyName("display_name")] public string? DisplayName { get; set; }
        [JsonPropertyName("user_id")] public string? UserId { get; set; }
        [JsonPropertyName("description")] public string? Description { get; set; }
        [JsonPropertyName("location")] public string? Location { get; set; }
        [JsonPropertyName("followers_count")] public long FollowersCount { get; set; }
        [JsonPropertyName("following_count")] public long FollowingCount { get; set; }
        [JsonPropertyName("tweet_count")] public long TweetCount { get; set; }
        [JsonPropertyName("favorites_count")] public long FavoritesCount { get; set; }
        [JsonPropertyName("blue_verified")] public bool BlueVerified { get; set; }
        [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    }

    internal class TweetRepliesData
    {
        [JsonPropertyName("results")]
        public List<ReplyGroup>? Results { get; set; }
    }

    internal class ReplyGroup
    {
        [JsonPropertyName("replies")]
        public List<Tweet>? Replies { get; set; }
    }
}
