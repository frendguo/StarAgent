using Microsoft.Extensions.Logging;

namespace StarAgent.LLM;

public static class LlmClientFactory
{
    public static ILlmClient Create(LlmOptions options, ILogger? logger = null)
    {
        logger?.LogInformation("Creating LLM client: Provider={Provider}, Model={Model}, BaseUrl={BaseUrl}",
            options.Provider, options.Model, options.BaseUrl);

        return options.Provider switch
        {
            "Anthropic" => new AnthropicLlmClient(options, logger),
            _ => throw new NotSupportedException($"Unsupported provider: {options.Provider}")
        };
    }
}
