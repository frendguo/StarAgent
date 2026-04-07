using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace StarAgent.Tools;

public class PowerShellExecutor : IShellExecutor
{
    private readonly string _shellPath;
    private readonly string _workingDirectory;
    private readonly ILogger<PowerShellExecutor> _logger;

    public PowerShellExecutor(string shellPath, string workingDirectory, ILogger<PowerShellExecutor> logger)
    {
        _shellPath = shellPath;
        _workingDirectory = workingDirectory;
        _logger = logger;
    }

    public async Task<ShellResult> ExecuteAsync(string command, TimeSpan timeout, CancellationToken ct = default)
    {
        var encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));

        var psi = new ProcessStartInfo
        {
            FileName = _shellPath,
            Arguments = $"-NoProfile -NonInteractive -EncodedCommand {encodedCommand}",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = _workingDirectory
        };

        Process? process = null;
        try
        {
            process = Process.Start(psi);
            if (process is null)
            {
                return new ShellResult("", "Failed to start process", -1, false);
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);

            var stdoutTask = process.StandardOutput.ReadToEndAsync(cts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(cts.Token);

            try
            {
                await process.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                try { process.Kill(entireProcessTree: true); } catch { /* best effort */ }
                _logger.LogWarning("Shell command timed out after {Timeout}ms: {Command}",
                    timeout.TotalMilliseconds, command.Length > 100 ? command[..100] + "..." : command);
                return new ShellResult("", "Command timed out", -1, true);
            }

            var stdout = await stdoutTask;
            var stderr = await stderrTask;

            return new ShellResult(stdout.Trim(), stderr.Trim(), process.ExitCode, false);
        }
        catch (OperationCanceledException)
        {
            try { process?.Kill(entireProcessTree: true); } catch { /* best effort */ }
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Shell execution failed");
            return new ShellResult("", ex.Message, -1, false);
        }
        finally
        {
            process?.Dispose();
        }
    }
}
