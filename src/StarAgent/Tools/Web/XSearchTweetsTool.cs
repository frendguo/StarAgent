using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarAgent.Tools.Web;

public class XSearchTweetsTool : ITool
{
    private static readonly JsonElement s_parameterSchema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "query": {
              "type": "string",
              "description": "The keyword or phrase to search for on X (Twitter)"
            },
            "limit": {
              "type": "integer",
              "description": "Maximum number of tweets to return (default: 10)"
            }
          },
          "required": ["query"]
        }
        """).RootElement.Clone();

    private readonly IFeloApiClient _client;

    public XSearchTweetsTool(IFeloApiClient client)
    {
        _client = client;
    }

    public string Name => "x_search_tweets";
    public string Description => "Search tweets on X (Twitter) by keyword. Returns matching tweets with author info and engagement metrics.";
    public JsonElement ParameterSchema => s_parameterSchema;

    public async Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default)
    {
        if (!parameters.TryGetValue("query", out var queryObj) || queryObj is not string query || string.IsNullOrWhiteSpace(query))
            return new ToolResult("Parameter 'query' is required.", IsError: true);

        var limit = parameters.TryGetValue("limit", out var limitObj) ? ParameterConverter.ToInt(limitObj, 10) : 10;

        try
        {
            var response = await _client.PostAsync<TweetSearchRequest, FeloResponse<TweetListData>>(
                "/v2/x/tweet/search", new TweetSearchRequest(query, limit), ct);

            return new ToolResult(TweetFormatter.FormatTweets(response.Data?.Tweets, query));
        }
        catch (FeloApiException ex)
        {
            return new ToolResult($"Tweet search failed: {ex.Message}", IsError: true);
        }
    }

    internal record TweetSearchRequest(
        [property: JsonPropertyName("query")] string Query,
        [property: JsonPropertyName("limit")] int Limit);
}
