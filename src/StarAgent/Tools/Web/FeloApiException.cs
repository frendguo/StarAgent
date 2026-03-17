namespace StarAgent.Tools.Web;

public class FeloApiException : Exception
{
    public int? StatusCode { get; }

    public FeloApiException(string message, int? statusCode = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
    }
}
