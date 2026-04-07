namespace StarAgent.Tools;

public interface IShellExecutor
{
    /// <summary>
    /// 执行 Shell 命令，返回 stdout 输出。
    /// 使用 -EncodedCommand（Base64）传递命令，避免转义问题。
    /// 超时后终止进程树。
    /// </summary>
    Task<ShellResult> ExecuteAsync(string command, TimeSpan timeout, CancellationToken ct = default);
}

public record ShellResult(string Output, string Error, int ExitCode, bool TimedOut);
