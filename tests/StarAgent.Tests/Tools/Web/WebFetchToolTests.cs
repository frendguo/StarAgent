using NSubstitute;
using NSubstitute.ExceptionExtensions;
using StarAgent.Tools.Web;

namespace StarAgent.Tests.Tools.Web;

public class WebFetchToolTests
{
    private readonly IFeloApiClient _client;
    private readonly WebFetchTool _tool;

    public WebFetchToolTests()
    {
        _client = Substitute.For<IFeloApiClient>();
        var options = new FeloOptions { MaxResponseLength = 100_000 };
        _tool = new WebFetchTool(_client, options);
    }

    [Fact]
    public void Name_ReturnsWebFetch()
    {
        Assert.Equal("web_fetch", _tool.Name);
    }

    [Fact]
    public void ParameterSchema_ContainsUrlProperty()
    {
        var schema = _tool.ParameterSchema;
        var props = schema.GetProperty("properties");
        Assert.True(props.TryGetProperty("url", out _));
        Assert.True(props.TryGetProperty("output_format", out _));
        Assert.True(props.TryGetProperty("target_selector", out _));
        Assert.True(props.TryGetProperty("with_readability", out _));
    }

    [Fact]
    public void ParameterSchema_UrlIsRequired()
    {
        var schema = _tool.ParameterSchema;
        var required = schema.GetProperty("required");
        var requiredList = new List<string>();
        foreach (var item in required.EnumerateArray())
            requiredList.Add(item.GetString()!);

        Assert.Contains("url", requiredList);
    }

    [Fact]
    public async Task ExecuteAsync_SuccessfulFetch_ReturnsContent()
    {
        var response = new FeloResponse<WebFetchTool.WebExtractData>
        {
            Data = new WebFetchTool.WebExtractData
            {
                Title = "Test Page",
                Content = "This is the page content."
            }
        };

        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("https://example.com"));

        Assert.False(result.IsError);
        Assert.Contains("Title: Test Page", result.Content);
        Assert.Contains("URL: https://example.com", result.Content);
        Assert.Contains("This is the page content.", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_NoTitle_OmitsTitleLine()
    {
        var response = new FeloResponse<WebFetchTool.WebExtractData>
        {
            Data = new WebFetchTool.WebExtractData
            {
                Title = null,
                Content = "Just content, no title."
            }
        };

        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("https://example.com"));

        Assert.False(result.IsError);
        Assert.DoesNotContain("Title:", result.Content);
        Assert.Equal("Just content, no title.", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyContent_ReturnsNoContentMessage()
    {
        var response = new FeloResponse<WebFetchTool.WebExtractData>
        {
            Data = new WebFetchTool.WebExtractData
            {
                Content = ""
            }
        };

        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("https://example.com"));

        Assert.False(result.IsError);
        Assert.Contains("No content extracted", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_NullContent_ReturnsNoContentMessage()
    {
        var response = new FeloResponse<WebFetchTool.WebExtractData>
        {
            Data = new WebFetchTool.WebExtractData
            {
                Content = null
            }
        };

        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await _tool.ExecuteAsync(Args("https://example.com"));

        Assert.False(result.IsError);
        Assert.Contains("No content extracted", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_MissingUrl_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>());

        Assert.True(result.IsError);
        Assert.Contains("'url' is required", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyUrl_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(Args(""));

        Assert.True(result.IsError);
        Assert.Contains("'url' is required", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_WhitespaceUrl_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(Args("   "));

        Assert.True(result.IsError);
        Assert.Contains("'url' is required", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_LongContent_TruncatesWithMarker()
    {
        var options = new FeloOptions { MaxResponseLength = 50 };
        var tool = new WebFetchTool(_client, options);

        var longContent = new string('A', 200);
        var response = new FeloResponse<WebFetchTool.WebExtractData>
        {
            Data = new WebFetchTool.WebExtractData
            {
                Content = longContent,
                Title = null
            }
        };

        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        var result = await tool.ExecuteAsync(Args("https://example.com"));

        Assert.False(result.IsError);
        Assert.Contains("[Content truncated at 50 characters]", result.Content);
        // Content should be shorter than original
        Assert.True(result.Content.Length < longContent.Length + 100);
    }

    [Fact]
    public async Task ExecuteAsync_OutputFormat_PassedToRequest()
    {
        var response = new FeloResponse<WebFetchTool.WebExtractData>
        {
            Data = new WebFetchTool.WebExtractData { Content = "content" }
        };

        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["url"] = "https://example.com",
            ["output_format"] = "text"
        });

        await _client.Received(1).PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            "/v2/web/extract",
            Arg.Is<WebFetchTool.WebExtractRequest>(r => r.OutputFormat == "text"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_DefaultOutputFormat_IsMarkdown()
    {
        var response = new FeloResponse<WebFetchTool.WebExtractData>
        {
            Data = new WebFetchTool.WebExtractData { Content = "content" }
        };

        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        await _tool.ExecuteAsync(Args("https://example.com"));

        await _client.Received(1).PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            "/v2/web/extract",
            Arg.Is<WebFetchTool.WebExtractRequest>(r => r.OutputFormat == "markdown"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_TargetSelector_PassedToRequest()
    {
        var response = new FeloResponse<WebFetchTool.WebExtractData>
        {
            Data = new WebFetchTool.WebExtractData { Content = "content" }
        };

        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["url"] = "https://example.com",
            ["target_selector"] = "#main-content"
        });

        await _client.Received(1).PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            "/v2/web/extract",
            Arg.Is<WebFetchTool.WebExtractRequest>(r => r.TargetSelector == "#main-content"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_WithReadabilityFalse_PassedToRequest()
    {
        var response = new FeloResponse<WebFetchTool.WebExtractData>
        {
            Data = new WebFetchTool.WebExtractData { Content = "content" }
        };

        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["url"] = "https://example.com",
            ["with_readability"] = false
        });

        await _client.Received(1).PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            "/v2/web/extract",
            Arg.Is<WebFetchTool.WebExtractRequest>(r => r.WithReadability == false),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_FeloApiException_ReturnsError()
    {
        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new FeloApiException("Timeout", 504));

        var result = await _tool.ExecuteAsync(Args("https://example.com"));

        Assert.True(result.IsError);
        Assert.Contains("Web fetch failed", result.Content);
        Assert.Contains("Timeout", result.Content);
    }

    [Fact]
    public async Task ExecuteAsync_PostsToCorrectEndpoint()
    {
        var response = new FeloResponse<WebFetchTool.WebExtractData>
        {
            Data = new WebFetchTool.WebExtractData { Content = "ok" }
        };

        _client.PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            Arg.Any<string>(), Arg.Any<WebFetchTool.WebExtractRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(response));

        await _tool.ExecuteAsync(Args("https://example.com/page"));

        await _client.Received(1).PostAsync<WebFetchTool.WebExtractRequest, FeloResponse<WebFetchTool.WebExtractData>>(
            "/v2/web/extract",
            Arg.Is<WebFetchTool.WebExtractRequest>(r => r.Url == "https://example.com/page"),
            Arg.Any<CancellationToken>());
    }

    private static Dictionary<string, object?> Args(string url) =>
        new() { ["url"] = url };
}
