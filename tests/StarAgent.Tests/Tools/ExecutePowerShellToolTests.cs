using StarAgent.Tools;

namespace StarAgent.Tests.Tools;

public class ExecutePowerShellToolTests
{
    private readonly ExecutePowerShellTool _tool = new();

    private static Dictionary<string, object?> Args(string command, string? workingDirectory = null, int? timeout = null)
    {
        var args = new Dictionary<string, object?> { ["command"] = command };
        if (workingDirectory is not null) args["workingDirectory"] = workingDirectory;
        if (timeout is not null) args["timeout"] = timeout;
        return args;
    }

    [Fact]
    public async Task Should_Execute_Simple_Command()
    {
        var result = await _tool.ExecuteAsync(Args("Write-Output 'hello'"));

        Assert.False(result.IsError);
        Assert.Contains("hello", result.Content);
    }

    [Fact]
    public async Task Should_Return_NonZero_ExitCode_On_Error()
    {
        var result = await _tool.ExecuteAsync(Args("exit 1"));

        Assert.True(result.IsError);
        Assert.Contains("Exit Code: 1", result.Content);
    }

    [Fact]
    public async Task Should_Timeout_LongRunning_Command()
    {
        var result = await _tool.ExecuteAsync(Args("Start-Sleep 30", timeout: 3000));

        Assert.True(result.IsError);
        Assert.Contains("timed out", result.Content);
    }

    [Fact]
    public async Task Should_Capture_Stderr()
    {
        var result = await _tool.ExecuteAsync(Args("Write-Error 'oops'"));

        Assert.Contains("oops", result.Content);
    }

    [Fact]
    public async Task Should_Use_WorkingDirectory()
    {
        var tempDir = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);
        var result = await _tool.ExecuteAsync(Args("(Get-Location).Path", workingDirectory: tempDir));

        Assert.False(result.IsError);
        Assert.Contains(tempDir, result.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Should_Output_Chinese_Characters()
    {
        var result = await _tool.ExecuteAsync(Args("Write-Output '你好世界'"));

        Assert.False(result.IsError);
        Assert.Contains("你好世界", result.Content);
    }

    [Fact]
    public async Task Should_Kill_Entire_Process_Tree()
    {
        // Start a command that spawns child processes, then timeout
        var result = await _tool.ExecuteAsync(Args(
            "Start-Process -NoNewWindow -Wait pwsh -ArgumentList '-NoProfile','-Command','Start-Sleep 60'",
            timeout: 3000));

        Assert.True(result.IsError);
        Assert.Contains("timed out", result.Content);
    }

    [Fact]
    public async Task Should_Return_Error_When_Command_Missing()
    {
        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>());

        Assert.True(result.IsError);
        Assert.Contains("command", result.Content, StringComparison.OrdinalIgnoreCase);
    }
}
