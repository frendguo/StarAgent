using StarAgent.Tools.Web;

namespace StarAgent.IntegrationTests.Fixtures;

/// <summary>
/// Fake IFeloApiClient for integration testing. Returns queued responses or throws queued exceptions.
/// </summary>
public class FakeFeloApiClient : IFeloApiClient
{
    private readonly Queue<object> _responses = new();

    /// <summary>Enqueue a successful response to return on the next PostAsync call.</summary>
    public void EnqueueResponse<T>(T response) => _responses.Enqueue(response!);

    /// <summary>Enqueue an exception to throw on the next PostAsync call.</summary>
    public void EnqueueError(FeloApiException exception) => _responses.Enqueue(exception);

    public List<(string Endpoint, object Body)> ReceivedCalls { get; } = new();

    public Task<TResponse> PostAsync<TRequest, TResponse>(
        string endpoint, TRequest body, CancellationToken ct = default)
    {
        ReceivedCalls.Add((endpoint, body!));

        if (_responses.Count == 0)
            throw new InvalidOperationException("FakeFeloApiClient: no more enqueued responses.");

        var next = _responses.Dequeue();
        if (next is FeloApiException ex)
            throw ex;

        return Task.FromResult((TResponse)next);
    }
}
