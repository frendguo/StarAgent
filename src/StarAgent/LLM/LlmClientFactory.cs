using Anthropic;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace StarAgent.LLM;

public static class LlmClientFactory
{
    public static IChatClient Create(LlmOptions options, ILogger? logger = null)
    {
        logger?.LogInformation("Creating LLM client: Provider={Provider}, Model={Model}, BaseUrl={BaseUrl}",
            options.Provider, options.Model, options.BaseUrl);

        return options.Provider switch
        {
            "Anthropic" => CreateAnthropicClient(options),
            // 未来扩展：在此添加新的 Provider 分支
            _ => throw new NotSupportedException($"Unsupported provider: {options.Provider}")
        };
    }

    private static IChatClient CreateAnthropicClient(LlmOptions options)
    {
        var client = new AnthropicClient
        {
            ApiKey = options.ApiKey,
            BaseUrl = string.IsNullOrEmpty(options.BaseUrl) ? null : options.BaseUrl
        };
        return client.AsIChatClient(options.Model);
    }
}
