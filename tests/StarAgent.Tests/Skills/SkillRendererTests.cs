using StarAgent.Skills;

namespace StarAgent.Tests.Skills;

public class SkillRendererTests
{
    [Fact]
    public void ReplaceArguments_ZeroArguments()
    {
        var result = SkillRenderer.ReplaceArguments("Review $ARGUMENTS", []);
        Assert.Equal("Review ", result);
    }

    [Fact]
    public void ReplaceArguments_OneArgument()
    {
        var result = SkillRenderer.ReplaceArguments("Review $ARGUMENTS", ["src/"]);
        Assert.Equal("Review src/", result);
    }

    [Fact]
    public void ReplaceArguments_MultipleArguments()
    {
        var result = SkillRenderer.ReplaceArguments("Deploy $ARGUMENTS", ["staging", "v2"]);
        Assert.Equal("Deploy staging v2", result);
    }

    [Fact]
    public void ReplaceArguments_IndexedAccess()
    {
        var result = SkillRenderer.ReplaceArguments("Env: $ARGUMENTS[0], Ver: $ARGUMENTS[1]", ["staging", "v2"]);
        Assert.Equal("Env: staging, Ver: v2", result);
    }

    [Fact]
    public void ReplaceArguments_IndexOutOfBounds_ReturnsEmpty()
    {
        var result = SkillRenderer.ReplaceArguments("$ARGUMENTS[5]", ["only"]);
        Assert.Equal("", result);
    }

    [Fact]
    public void ReplaceArguments_IndexedAndWhole_Coexist()
    {
        var result = SkillRenderer.ReplaceArguments("First: $ARGUMENTS[0], All: $ARGUMENTS", ["a", "b"]);
        Assert.Equal("First: a, All: a b", result);
    }

    [Fact]
    public async Task RenderAsync_NoShellExecutor_OnlyReplacesArguments()
    {
        var renderer = new SkillRenderer(null, new SkillsOptions(), null, Microsoft.Extensions.Logging.Abstractions.NullLogger<SkillRenderer>.Instance);

        var result = await renderer.RenderAsync("Hello $ARGUMENTS", ["world"]);

        Assert.Equal("Hello world", result);
    }
}
