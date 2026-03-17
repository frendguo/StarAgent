namespace StarAgent.Tools.Web;

public class FeloOptions
{
    public string? ApiKey { get; set; }
    public string BaseUrl { get; set; } = "https://openapi.felo.ai";
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxResponseLength { get; set; } = 100_000;
}
