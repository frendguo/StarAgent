using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarAgent.Tools.Web;

public class FeloApiClient : IFeloApiClient, IDisposable
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private bool _disposed;

    public FeloApiClient(FeloOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
            throw new ArgumentException("Felo API Key is required.", nameof(options));

        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(options.BaseUrl.TrimEnd('/')),
            Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds)
        };
        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", options.ApiKey);
        _httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/json"));
    }

    // For unit testing: allow injecting a custom HttpClient
    internal FeloApiClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<TResponse> PostAsync<TRequest, TResponse>(
        string endpoint, TRequest body, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var json = JsonSerializer.Serialize(body, JsonOptions);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        HttpResponseMessage? response = null;
        try
        {
            response = await _httpClient.PostAsync(endpoint, content, ct);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(ct);
                var statusCode = (int)response.StatusCode;
                var snippet = errorBody.Length > 200 ? errorBody[..200] + "..." : errorBody;
                throw new FeloApiException(
                    $"HTTP {statusCode} {response.ReasonPhrase}: {snippet}",
                    statusCode: statusCode);
            }

            // Stream deserialization for success path — avoids double memory allocation
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            var result = await JsonSerializer.DeserializeAsync<TResponse>(stream, JsonOptions, ct);
            return result ?? throw new FeloApiException("API returned null response.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (FeloApiException)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            throw new FeloApiException($"Network error: {ex.Message}", statusCode: null, inner: ex);
        }
        catch (JsonException ex)
        {
            throw new FeloApiException(
                $"Failed to parse API response: {ex.Message}",
                statusCode: response is not null ? (int)response.StatusCode : null,
                inner: ex);
        }
        finally
        {
            response?.Dispose();
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _httpClient.Dispose();
            _disposed = true;
        }
    }
}
