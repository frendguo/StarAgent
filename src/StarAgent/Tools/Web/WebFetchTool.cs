using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarAgent.Tools.Web;

public class WebFetchTool : ITool
{
    private static readonly JsonElement s_parameterSchema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "url": {
              "type": "string",
              "description": "The URL of the webpage to fetch and extract content from"
            },
            "output_format": {
              "type": "string",
              "description": "Output format: 'markdown' (default), 'html', or 'text'"
            },
            "target_selector": {
              "type": "string",
              "description": "CSS selector to extract a specific part of the page (optional)"
            },
            "with_readability": {
              "type": "boolean",
              "description": "Use readability mode to extract main content (default: true)"
            }
          },
          "required": ["url"]
        }
        """).RootElement.Clone();

    private readonly IFeloApiClient _client;
    private readonly int _maxResponseLength;

    public WebFetchTool(IFeloApiClient client, FeloOptions options)
    {
        _client = client;
        _maxResponseLength = options.MaxResponseLength;
    }

    public string Name => "web_fetch";
    public string Description => "Fetch and extract content from a webpage URL. Converts HTML to clean markdown or text.";
    public JsonElement ParameterSchema => s_parameterSchema;

    public async Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default)
    {
        if (!parameters.TryGetValue("url", out var urlObj) || urlObj is not string url || string.IsNullOrWhiteSpace(url))
            return new ToolResult("Parameter 'url' is required.", IsError: true);

        var outputFormat = parameters.TryGetValue("output_format", out var fmtObj)
            ? ParameterConverter.ToString(fmtObj, "markdown") : "markdown";
        var targetSelector = parameters.TryGetValue("target_selector", out var selObj)
            ? ParameterConverter.ToString(selObj) : null;
        var withReadability = parameters.TryGetValue("with_readability", out var readObj)
            ? ParameterConverter.ToBool(readObj) : true;

        try
        {
            var request = new WebExtractRequest(url, outputFormat, targetSelector, withReadability);

            var response = await _client.PostAsync<WebExtractRequest, FeloResponse<WebExtractData>>(
                "/v2/web/extract", request, ct);

            var content = response.Data?.Content;
            if (string.IsNullOrEmpty(content))
                return new ToolResult($"No content extracted from {url}.");

            // Truncate by char count — safe for typical web content
            if (content.Length > _maxResponseLength)
            {
                // Find a safe cut point: don't split surrogate pairs
                var cutAt = _maxResponseLength;
                if (char.IsHighSurrogate(content[cutAt - 1]))
                    cutAt--;
                content = content[..cutAt] + $"\n[Content truncated at {_maxResponseLength} characters]";
            }

            var title = response.Data?.Title;
            if (!string.IsNullOrEmpty(title))
                content = $"Title: {title}\nURL: {url}\n\n{content}";

            return new ToolResult(content);
        }
        catch (FeloApiException ex)
        {
            return new ToolResult($"Web fetch failed: {ex.Message}", IsError: true);
        }
    }

    // DTOs
    internal record WebExtractRequest(
        [property: JsonPropertyName("url")] string Url,
        [property: JsonPropertyName("output_format")] string? OutputFormat,
        [property: JsonPropertyName("target_selector")] string? TargetSelector,
        [property: JsonPropertyName("with_readability")] bool? WithReadability);

    internal class WebExtractData
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("content")]
        public string? Content { get; set; }
    }
}
