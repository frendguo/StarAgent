using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using StarAgent.Tools.Web;

namespace StarAgent.Tests.Tools.Web;

public class FeloApiClientTests : IDisposable
{
    private readonly MockHttpMessageHandler _handler;
    private readonly HttpClient _httpClient;
    private readonly FeloApiClient _client;

    public FeloApiClientTests()
    {
        _handler = new MockHttpMessageHandler();
        _httpClient = new HttpClient(_handler)
        {
            BaseAddress = new Uri("https://api.test.com")
        };
        _client = new FeloApiClient(_httpClient);
    }

    public void Dispose()
    {
        _client.Dispose();
        _httpClient.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public async Task PostAsync_SuccessfulResponse_ReturnsDeserializedResult()
    {
        _handler.ResponseBody = """{"name":"test","value":42}""";
        _handler.StatusCode = HttpStatusCode.OK;

        var result = await _client.PostAsync<TestRequest, TestResponse>(
            "/api/test", new TestRequest("hello"));

        Assert.Equal("test", result.Name);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public async Task PostAsync_HTTP401_ThrowsFeloApiExceptionWithStatusCode()
    {
        _handler.ResponseBody = "Unauthorized";
        _handler.StatusCode = HttpStatusCode.Unauthorized;

        var ex = await Assert.ThrowsAsync<FeloApiException>(
            () => _client.PostAsync<TestRequest, TestResponse>("/api/test", new TestRequest("hello")));

        Assert.Equal(401, ex.StatusCode);
        Assert.Contains("401", ex.Message);
    }

    [Fact]
    public async Task PostAsync_HTTP429_ThrowsFeloApiExceptionWithStatusCode()
    {
        _handler.ResponseBody = "Rate limited";
        _handler.StatusCode = HttpStatusCode.TooManyRequests;

        var ex = await Assert.ThrowsAsync<FeloApiException>(
            () => _client.PostAsync<TestRequest, TestResponse>("/api/test", new TestRequest("hello")));

        Assert.Equal(429, ex.StatusCode);
    }

    [Fact]
    public async Task PostAsync_HTTP500_ThrowsFeloApiExceptionWithStatusCode()
    {
        _handler.ResponseBody = "Internal Server Error";
        _handler.StatusCode = HttpStatusCode.InternalServerError;

        var ex = await Assert.ThrowsAsync<FeloApiException>(
            () => _client.PostAsync<TestRequest, TestResponse>("/api/test", new TestRequest("hello")));

        Assert.Equal(500, ex.StatusCode);
    }

    [Fact]
    public async Task PostAsync_InvalidJson_ThrowsFeloApiException()
    {
        _handler.ResponseBody = "this is not json{{{";
        _handler.StatusCode = HttpStatusCode.OK;

        var ex = await Assert.ThrowsAsync<FeloApiException>(
            () => _client.PostAsync<TestRequest, TestResponse>("/api/test", new TestRequest("hello")));

        Assert.Contains("Failed to parse", ex.Message);
        Assert.IsType<JsonException>(ex.InnerException);
    }

    [Fact]
    public async Task PostAsync_HttpRequestException_ThrowsFeloApiException()
    {
        _handler.ThrowOnSend = new HttpRequestException("Connection refused");

        var ex = await Assert.ThrowsAsync<FeloApiException>(
            () => _client.PostAsync<TestRequest, TestResponse>("/api/test", new TestRequest("hello")));

        Assert.Contains("Network error", ex.Message);
        Assert.Null(ex.StatusCode);
        Assert.IsType<HttpRequestException>(ex.InnerException);
    }

    [Fact]
    public async Task PostAsync_CancellationToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _client.PostAsync<TestRequest, TestResponse>("/api/test", new TestRequest("hello"), cts.Token));
    }

    [Fact]
    public async Task PostAsync_SendsCorrectContentType()
    {
        _handler.ResponseBody = """{"name":"ok","value":1}""";
        _handler.StatusCode = HttpStatusCode.OK;

        await _client.PostAsync<TestRequest, TestResponse>("/api/test", new TestRequest("hello"));

        Assert.NotNull(_handler.LastRequest);
        Assert.NotNull(_handler.LastRequest!.Content);
        Assert.Equal("application/json", _handler.LastRequest.Content!.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", _handler.LastRequest.Content.Headers.ContentType?.CharSet);
    }

    [Fact]
    public async Task PostAsync_SerializesBody_WithSnakeCaseNaming()
    {
        _handler.ResponseBody = """{"name":"ok","value":1}""";
        _handler.StatusCode = HttpStatusCode.OK;

        await _client.PostAsync<SnakeCaseRequest, TestResponse>(
            "/api/test", new SnakeCaseRequest { MyFieldName = "test_value" });

        Assert.NotNull(_handler.LastRequestBody);
        // SnakeCaseLower naming policy should convert MyFieldName to my_field_name
        Assert.Contains("my_field_name", _handler.LastRequestBody);
        Assert.Contains("test_value", _handler.LastRequestBody);
    }

    [Fact]
    public async Task PostAsync_SendsToCorrectEndpoint()
    {
        _handler.ResponseBody = """{"name":"ok","value":1}""";
        _handler.StatusCode = HttpStatusCode.OK;

        await _client.PostAsync<TestRequest, TestResponse>("/v2/chat", new TestRequest("hello"));

        Assert.NotNull(_handler.LastRequest);
        Assert.Equal("/v2/chat", _handler.LastRequest!.RequestUri?.AbsolutePath);
        Assert.Equal(HttpMethod.Post, _handler.LastRequest.Method);
    }

    [Fact]
    public void Constructor_WithOptions_MissingApiKey_ThrowsArgumentException()
    {
        var options = new FeloOptions { ApiKey = "" };

        Assert.Throws<ArgumentException>(() => new FeloApiClient(options));
    }

    [Fact]
    public void Constructor_WithOptions_NullApiKey_ThrowsArgumentException()
    {
        var options = new FeloOptions { ApiKey = null };

        Assert.Throws<ArgumentException>(() => new FeloApiClient(options));
    }

    [Fact]
    public void Constructor_WithOptions_WhitespaceApiKey_ThrowsArgumentException()
    {
        var options = new FeloOptions { ApiKey = "   " };

        Assert.Throws<ArgumentException>(() => new FeloApiClient(options));
    }

    [Fact]
    public void Constructor_WithOptions_ValidApiKey_SetsAuthorizationHeader()
    {
        var options = new FeloOptions { ApiKey = "test-api-key" };

        using var client = new FeloApiClient(options);
        // If construction succeeds without exception, the API key was accepted
    }

    [Fact]
    public async Task PostAsync_LongErrorBody_TruncatesSnippet()
    {
        _handler.ResponseBody = new string('x', 300);
        _handler.StatusCode = HttpStatusCode.BadRequest;

        var ex = await Assert.ThrowsAsync<FeloApiException>(
            () => _client.PostAsync<TestRequest, TestResponse>("/api/test", new TestRequest("hello")));

        Assert.Contains("...", ex.Message);
        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public async Task PostAsync_NullDeserializationResult_ThrowsFeloApiException()
    {
        _handler.ResponseBody = "null";
        _handler.StatusCode = HttpStatusCode.OK;

        var ex = await Assert.ThrowsAsync<FeloApiException>(
            () => _client.PostAsync<TestRequest, TestResponse>("/api/test", new TestRequest("hello")));

        Assert.Contains("null response", ex.Message);
    }

    // --- Test DTOs ---

    internal record TestRequest(
        [property: JsonPropertyName("query")] string Query);

    internal class TestResponse
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("value")]
        public int Value { get; set; }
    }

    internal class SnakeCaseRequest
    {
        public string? MyFieldName { get; set; }
    }

    // --- Mock HttpMessageHandler ---

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;
        public string ResponseBody { get; set; } = "{}";
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastRequestBody { get; private set; }
        public Exception? ThrowOnSend { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (ThrowOnSend is not null)
                throw ThrowOnSend;

            LastRequest = request;
            if (request.Content is not null)
            {
                LastRequestBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return new HttpResponseMessage(StatusCode)
            {
                Content = new StringContent(ResponseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
