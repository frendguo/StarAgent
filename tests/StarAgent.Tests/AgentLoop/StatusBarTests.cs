using StarAgent.AgentLoop;

namespace StarAgent.Tests.AgentLoop;

public class StatusBarTests
{
    [Fact]
    public void FormatTokens_SmallNumber_FormatsWithDecimals()
    {
        var result = StringExtensions.FormatTokens(1234);

        Assert.Equal("1.2K tokens", result);
    }

    [Fact]
    public void FormatTokens_LargeNumber_FormatsAsK()
    {
        var result = StringExtensions.FormatTokens(150_000);

        Assert.Equal("150.0K tokens", result);
    }

    [Fact]
    public void FormatTokens_Zero_FormatsCorrectly()
    {
        var result = StringExtensions.FormatTokens(0);

        Assert.Equal("0 tokens", result);
    }

    [Fact]
    public void FormatTokens_BelowThousand_FormatsWithCommas()
    {
        var result = StringExtensions.FormatTokens(999);

        Assert.Equal("999 tokens", result);
    }

    [Fact]
    public void FormatTokens_ExactThousand_UsesKFormat()
    {
        var result = StringExtensions.FormatTokens(1_000);

        Assert.Equal("1.0K tokens", result);
    }

    [Fact]
    public void FormatTokens_MillionRange_UsesMFormat()
    {
        var result = StringExtensions.FormatTokens(1_500_000);

        Assert.Equal("1.5M tokens", result);
    }

    [Fact]
    public void FormatTokens_ExactMillion_UsesMFormat()
    {
        var result = StringExtensions.FormatTokens(1_000_000);

        Assert.Equal("1.0M tokens", result);
    }
}
