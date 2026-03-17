using System.Text;
using System.Text.Json.Serialization;

namespace StarAgent.Tools.Web;

/// <summary>
/// Shared Tweet DTOs and formatting used by XSearchTweetsTool and XUserInfoTool.
/// </summary>
internal class TweetListData
{
    [JsonPropertyName("tweets")]
    public List<Tweet>? Tweets { get; set; }

    [JsonPropertyName("next_cursor")]
    public string? NextCursor { get; set; }
}

internal class Tweet
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("content")]
    public string? Content { get; set; }

    [JsonPropertyName("author")]
    public TweetAuthor? Author { get; set; }

    [JsonPropertyName("metrics")]
    public TweetMetrics? Metrics { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; set; }
}

internal class TweetAuthor
{
    [JsonPropertyName("username")]
    public string? Username { get; set; }

    [JsonPropertyName("display_name")]
    public string? DisplayName { get; set; }

    [JsonPropertyName("user_id")]
    public string? UserId { get; set; }

    [JsonPropertyName("followers_count")]
    public long FollowersCount { get; set; }

    [JsonPropertyName("blue_verified")]
    public bool BlueVerified { get; set; }
}

internal class TweetMetrics
{
    [JsonPropertyName("retweet_count")]
    public long RetweetCount { get; set; }

    [JsonPropertyName("favorite_count")]
    public long FavoriteCount { get; set; }

    [JsonPropertyName("reply_count")]
    public long ReplyCount { get; set; }

    [JsonPropertyName("quote_count")]
    public long QuoteCount { get; set; }

    [JsonPropertyName("view_count")]
    public long ViewCount { get; set; }

    [JsonPropertyName("bookmark_count")]
    public long BookmarkCount { get; set; }
}

internal static class TweetFormatter
{
    public static string FormatTweets(List<Tweet>? tweets, string query)
    {
        if (tweets is null || tweets.Count == 0)
            return $"No tweets found for \"{query}\".";

        var sb = new StringBuilder();
        sb.AppendLine($"Found {tweets.Count} tweets for \"{query}\":");
        sb.AppendLine();

        foreach (var tweet in tweets)
        {
            var author = tweet.Author;
            var verified = author?.BlueVerified == true ? " \u2713" : "";
            sb.AppendLine($"@{author?.Username ?? "unknown"}{verified} ({author?.DisplayName ?? ""})");
            sb.AppendLine($"  {tweet.Content}");

            if (tweet.Metrics is { } m)
            {
                sb.AppendLine($"  Likes: {m.FavoriteCount} | Retweets: {m.RetweetCount} | Replies: {m.ReplyCount} | Views: {m.ViewCount}");
            }

            if (!string.IsNullOrEmpty(tweet.CreatedAt))
                sb.AppendLine($"  Posted: {tweet.CreatedAt}");

            if (!string.IsNullOrEmpty(tweet.Url))
                sb.AppendLine($"  URL: {tweet.Url}");

            sb.AppendLine();
        }

        return sb.ToString().TrimEnd();
    }

    public static string FormatCount(long count)
    {
        return count switch
        {
            >= 1_000_000_000 => $"{count / 1_000_000_000.0:F1}B",
            >= 1_000_000 => $"{count / 1_000_000.0:F1}M",
            >= 1_000 => $"{count / 1_000.0:F1}K",
            _ => count.ToString()
        };
    }
}
