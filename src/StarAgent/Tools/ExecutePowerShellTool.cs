using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace StarAgent.Tools;

public class ExecutePowerShellTool : ITool
{
    private static readonly JsonElement s_parameterSchema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "command": {
              "type": "string",
              "description": "The PowerShell command to execute"
            },
            "workingDirectory": {
              "type": "string",
              "description": "Working directory (optional, defaults to current directory)"
            },
            "timeout": {
              "type": "integer",
              "description": "Timeout in milliseconds (default 120000)"
            }
          },
          "required": ["command"]
        }
        """).RootElement.Clone();

    private readonly string? _configuredPath;

    public ExecutePowerShellTool(string? configuredPath = null)
    {
        _configuredPath = configuredPath;
    }

    public string Name => "execute_powershell";
    public string Description => "Execute a PowerShell command and return its output. Use this tool to run system commands, manage files, query system information, and perform administrative tasks.";
    public JsonElement ParameterSchema => s_parameterSchema;

    public async Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default)
    {
        if (!parameters.TryGetValue("command", out var commandObj) || commandObj is not string command || string.IsNullOrWhiteSpace(command))
        {
            return new ToolResult("Parameter 'command' is required.", IsError: true);
        }

        var workingDirectory = parameters.TryGetValue("workingDirectory", out var wdObj) && wdObj is string wd && !string.IsNullOrWhiteSpace(wd)
            ? wd
            : Environment.CurrentDirectory;

        var timeout = parameters.TryGetValue("timeout", out var toObj) ? ParameterConverter.ToInt(toObj, 120000) : 120000;

        string psPath;
        try
        {
            psPath = PowerShellDiscovery.Resolve(_configuredPath);
        }
        catch (FileNotFoundException ex)
        {
            return new ToolResult(ex.Message, IsError: true);
        }

        var encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));

        var psi = new ProcessStartInfo
        {
            FileName = psPath,
            Arguments = $"-NoProfile -NonInteractive -EncodedCommand {encodedCommand}",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = workingDirectory
        };

        try
        {
            using var process = Process.Start(psi);
            if (process is null)
            {
                return new ToolResult("Failed to start PowerShell process.", IsError: true);
            }

            // 异步读取 stdout 和 stderr（避免死锁）
            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);

            try
            {
                await process.WaitForExitAsync(timeoutCts.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Timeout — kill entire process tree
                try { process.Kill(entireProcessTree: true); } catch { /* best effort */ }
                return new ToolResult($"Command timed out after {timeout}ms and was terminated.", IsError: true);
            }

            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            var exitCode = process.ExitCode;

            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(stdout))
            {
                sb.AppendLine(stdout.TrimEnd());
            }
            if (!string.IsNullOrEmpty(stderr))
            {
                sb.AppendLine($"[STDERR]\n{stderr.TrimEnd()}");
            }
            sb.AppendLine($"\n[Exit Code: {exitCode}]");

            return new ToolResult(sb.ToString(), IsError: exitCode != 0);
        }
        catch (OperationCanceledException)
        {
            return new ToolResult("Command was cancelled.", IsError: true);
        }
        catch (Exception ex)
        {
            return new ToolResult($"Failed to execute PowerShell command: {ex.Message}", IsError: true);
        }
    }

}
