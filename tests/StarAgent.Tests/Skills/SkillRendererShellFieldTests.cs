using Microsoft.Extensions.Logging.Abstractions;
using StarAgent.Skills;

namespace StarAgent.Tests.Skills;

public class SkillRendererShellFieldTests
{
    [Fact]
    public async Task BashShellOnWindows_ShowsWarning()
    {
        if (!OperatingSystem.IsWindows())
            return; // 此测试仅在 Windows 上运行

        var renderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var result = await renderer.RenderAsync("echo hello", [], "bash");

        Assert.Contains("Warning", result);
        Assert.Contains("bash", result);
        Assert.Contains("Windows", result);
        Assert.Contains("echo hello", result);
    }

    [Fact]
    public async Task PowershellShell_NoWarning()
    {
        var renderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var result = await renderer.RenderAsync("Get-Process", [], "powershell");

        Assert.DoesNotContain("Warning", result);
        Assert.Equal("Get-Process", result);
    }

    [Fact]
    public async Task NullShell_NoWarning()
    {
        var renderer = new SkillRenderer(null, new SkillsOptions(), null,
            NullLogger<SkillRenderer>.Instance);

        var result = await renderer.RenderAsync("content", [], null);

        Assert.Equal("content", result);
    }
}
