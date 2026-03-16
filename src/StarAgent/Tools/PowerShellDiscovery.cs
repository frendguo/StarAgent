using System.Diagnostics;

namespace StarAgent.Tools;

public static class PowerShellDiscovery
{
    private static string? _cachedPath;

    public static string Resolve(string? configuredPath = null)
    {
        if (!string.IsNullOrEmpty(configuredPath))
            return configuredPath;

        if (_cachedPath is not null)
            return _cachedPath;

        // 优先查找 pwsh.exe (PowerShell 7+)
        if (TryFindExecutable("pwsh") is { } pwshPath)
        {
            _cachedPath = pwshPath;
            return _cachedPath;
        }

        // Fallback 到 powershell.exe (Windows PowerShell 5.1)
        if (TryFindExecutable("powershell") is { } psPath)
        {
            _cachedPath = psPath;
            return _cachedPath;
        }

        throw new FileNotFoundException("Could not find pwsh.exe or powershell.exe. Please install PowerShell or set PowerShell:ExecutablePath in appsettings.json.");
    }

    public static string GetVersion(string executablePath)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = "-NoProfile -NonInteractive -Command $PSVersionTable.PSVersion.ToString()",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = Process.Start(psi);
            if (process is null) return "unknown";

            var version = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(5000);
            return string.IsNullOrEmpty(version) ? "unknown" : version;
        }
        catch
        {
            return "unknown";
        }
    }

    private static string? TryFindExecutable(string name)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "where",
                Arguments = name,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = Process.Start(psi);
            if (process is null) return null;

            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(5000);

            if (process.ExitCode == 0 && !string.IsNullOrEmpty(output))
            {
                // 'where' may return multiple lines; take the first
                return output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)[0];
            }
        }
        catch
        {
            // Ignore errors
        }

        return null;
    }
}
