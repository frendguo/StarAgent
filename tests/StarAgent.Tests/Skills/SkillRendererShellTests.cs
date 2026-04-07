using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarAgent.AgentLoop;
using StarAgent.Skills;
using StarAgent.Tools;

namespace StarAgent.Tests.Skills;

public class SkillRendererShellTests
{
    private readonly IShellExecutor _mockShell = Substitute.For<IShellExecutor>();
    private readonly IAgentOutputRenderer _mockOutput = Substitute.For<IAgentOutputRenderer>();
    private readonly SkillsOptions _options = new() { ShellTimeout = 10 };
    private readonly SkillRenderer _renderer;

    public SkillRendererShellTests()
    {
        _renderer = new SkillRenderer(_mockShell, _options, _mockOutput,
            NullLogger<SkillRenderer>.Instance);
    }

    [Fact]
    public async Task ExecuteShellCommands_NormalExecution()
    {
        _mockShell.ExecuteAsync("git status --short", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(new ShellResult("M file.cs", "", 0, false));

        var result = await _renderer.RenderAsync("Status: !`git status --short`", []);

        Assert.Equal("Status: M file.cs", result);
        _mockOutput.Received().OnShellPreprocess("git status --short");
    }

    [Fact]
    public async Task ExecuteShellCommands_MultipleCommands()
    {
        _mockShell.ExecuteAsync("git status", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(new ShellResult("clean", "", 0, false));
        _mockShell.ExecuteAsync("git log -1", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(new ShellResult("abc123", "", 0, false));

        var result = await _renderer.RenderAsync("Status: !`git status`\nLog: !`git log -1`", []);

        Assert.Equal("Status: clean\nLog: abc123", result);
    }

    [Fact]
    public async Task ExecuteShellCommands_Timeout()
    {
        _mockShell.ExecuteAsync("slow-cmd", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(new ShellResult("", "", -1, true));

        var result = await _renderer.RenderAsync("Result: !`slow-cmd`", []);

        Assert.Equal("Result: [Shell timeout: slow-cmd]", result);
    }

    [Fact]
    public async Task ExecuteShellCommands_Error()
    {
        _mockShell.ExecuteAsync("bad-cmd", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(new ShellResult("", "command not found", 127, false));

        var result = await _renderer.RenderAsync("Result: !`bad-cmd`", []);

        Assert.Equal("Result: [Shell error (exit 127): command not found]", result);
    }

    [Fact]
    public async Task ExecuteShellCommands_NoCommands_BodyUnchanged()
    {
        var result = await _renderer.RenderAsync("No shell commands here", []);

        Assert.Equal("No shell commands here", result);
        await _mockShell.DidNotReceive().ExecuteAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RenderPipeline_ArgumentsBeforeShell()
    {
        _mockShell.ExecuteAsync("git diff src/", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(new ShellResult("+added line", "", 0, false));

        // 参数替换应该先于 Shell 执行
        // 注意：按设计安全策略，不应在 !`command` 中使用 $ARGUMENTS
        // 但这里验证管线顺序确实是先参数后 Shell
        var result = await _renderer.RenderAsync("Diff: !`git diff $ARGUMENTS`", ["src/"]);

        Assert.Equal("Diff: +added line", result);
    }
}
