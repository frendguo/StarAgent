using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarAgent.Tools.Web;

public class WebSearchTool : ITool
{
    private static readonly JsonElement s_parameterSchema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "query": {
              "type": "string",
              "description": "The search query to find current information on the web"
            }
          },
          "required": ["query"]
        }
        """).RootElement.Clone();

    private readonly IFeloApiClient _client;

    public WebSearchTool(IFeloApiClient client)
    {
        _client = client;
    }

    public string Name => "web_search";
    public string Description => "Search the web for current information. Returns an AI-generated answer with source references.";
    public JsonElement ParameterSchema => s_parameterSchema;

    public async Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default)
    {
        if (!parameters.TryGetValue("query", out var queryObj) || queryObj is not string query || string.IsNullOrWhiteSpace(query))
            return new ToolResult("Parameter 'query' is required.", IsError: true);

        try
        {
            var response = await _client.PostAsync<ChatRequest, FeloResponse<ChatData>>(
                "/v2/chat", new ChatRequest(query), ct);

            var sb = new StringBuilder();
            sb.AppendLine($"Search results for \"{query}\":");
            sb.AppendLine();

            if (!string.IsNullOrEmpty(response.Data?.Answer))
            {
                sb.AppendLine(response.Data.Answer);
            }
            else
            {
                sb.AppendLine("No results found.");
            }

            if (response.Data?.Resources is { Count: > 0 } resources)
            {
                sb.AppendLine();
                sb.AppendLine("Sources:");
                for (var i = 0; i < resources.Count; i++)
                {
                    var r = resources[i];
                    sb.AppendLine($"[{i + 1}] {r.Title}");
                    sb.AppendLine($"    {r.Link}");
                }
            }

            if (response.Data?.QueryAnalysis?.Queries is { Count: > 0 } queries)
            {
                sb.AppendLine();
                sb.AppendLine($"Optimized queries: {string.Join(", ", queries)}");
            }

            return new ToolResult(sb.ToString().TrimEnd());
        }
        catch (FeloApiException ex)
        {
            return new ToolResult($"Web search failed: {ex.Message}", IsError: true);
        }
    }

    // DTOs
    internal record ChatRequest(
        [property: JsonPropertyName("query")] string Query);

    internal class ChatData
    {
        [JsonPropertyName("answer")]
        public string? Answer { get; set; }

        [JsonPropertyName("query_analysis")]
        public QueryAnalysis? QueryAnalysis { get; set; }

        [JsonPropertyName("resources")]
        public List<Resource>? Resources { get; set; }
    }

    internal class QueryAnalysis
    {
        [JsonPropertyName("queries")]
        public List<string>? Queries { get; set; }
    }

    internal class Resource
    {
        [JsonPropertyName("link")]
        public string? Link { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("snippet")]
        public string? Snippet { get; set; }
    }
}
