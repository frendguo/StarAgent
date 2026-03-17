namespace StarAgent.Tools.Web;

public interface IFeloApiClient
{
    Task<TResponse> PostAsync<TRequest, TResponse>(
        string endpoint, TRequest body, CancellationToken ct = default);
}
