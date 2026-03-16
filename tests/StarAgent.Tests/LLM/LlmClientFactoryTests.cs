using StarAgent.LLM;

namespace StarAgent.Tests.LLM;

public class LlmClientFactoryTests
{
    [Fact]
    public void Should_Throw_For_Unsupported_Provider()
    {
        var options = new LlmOptions { Provider = "Unknown", ApiKey = "test-key" };

        Assert.Throws<NotSupportedException>(() => LlmClientFactory.Create(options));
    }
}
