using StarAgent.AgentLoop;

namespace StarAgent.Tests.AgentLoop;

public class ToolResultEntryTests
{
    [Fact]
    public void GetSummary_ShortContent_ReturnsFullContent()
    {
        var entry = new ToolResultEntry("test_tool", "line1\nline2\nline3", false);

        var summary = entry.GetSummary();

        Assert.Equal("line1\nline2\nline3", summary);
    }

    [Fact]
    public void GetSummary_LongContent_ReturnsTruncated()
    {
        var content = string.Join("\n", Enumerable.Range(1, 10).Select(i => $"line{i}"));
        var entry = new ToolResultEntry("test_tool", content, false);

        var summary = entry.GetSummary();

        Assert.Contains("line1", summary);
        Assert.Contains("line2", summary);
        Assert.Contains("line3", summary);
        Assert.Contains("... (3/10 lines)", summary);
        Assert.DoesNotContain("line4", summary);
    }

    [Fact]
    public void GetSummary_SingleLine_ReturnsFullContent()
    {
        var entry = new ToolResultEntry("test_tool", "single line", false);

        var summary = entry.GetSummary();

        Assert.Equal("single line", summary);
    }

    [Fact]
    public void GetSummary_CustomMaxLines_Respected()
    {
        var content = string.Join("\n", Enumerable.Range(1, 10).Select(i => $"line{i}"));
        var entry = new ToolResultEntry("test_tool", content, false);

        var summary = entry.GetSummary(maxLines: 5);

        Assert.Contains("line5", summary);
        Assert.Contains("... (5/10 lines)", summary);
        Assert.DoesNotContain("line6", summary);
    }

    [Fact]
    public void GetStats_SmallContent_ShowsBytes()
    {
        var entry = new ToolResultEntry("test_tool", "hello", false);

        var stats = entry.GetStats();

        Assert.Contains("1 lines", stats);
        Assert.Contains("B", stats);
    }

    [Fact]
    public void GetStats_LargeContent_ShowsKB()
    {
        var content = new string('a', 2000);
        var entry = new ToolResultEntry("test_tool", content, false);

        var stats = entry.GetStats();

        Assert.Contains("KB", stats);
    }

    [Fact]
    public void IsExpanded_DefaultFalse()
    {
        var entry = new ToolResultEntry("test_tool", "content", false);

        Assert.False(entry.IsExpanded);
    }

    [Fact]
    public void IsExpanded_CanToggle()
    {
        var entry = new ToolResultEntry("test_tool", "content", false);

        entry.IsExpanded = true;
        Assert.True(entry.IsExpanded);

        entry.IsExpanded = false;
        Assert.False(entry.IsExpanded);
    }
}
