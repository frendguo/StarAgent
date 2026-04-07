using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using StarAgent.AgentLoop;
using StarAgent.Tools;

namespace StarAgent.Skills;

public class SkillRenderer : ISkillRenderer
{
    private readonly IShellExecutor? _shellExecutor;
    private readonly SkillsOptions _options;
    private readonly IAgentOutputRenderer? _outputRenderer;
    private readonly ILogger<SkillRenderer> _logger;

    public SkillRenderer(IShellExecutor? shellExecutor, SkillsOptions options, IAgentOutputRenderer? outputRenderer, ILogger<SkillRenderer> logger)
    {
        _shellExecutor = shellExecutor;
        _options = options;
        _outputRenderer = outputRenderer;
        _logger = logger;
    }

    public Task<string> RenderAsync(string body, string[] arguments, CancellationToken ct = default)
    {
        return RenderAsync(body, arguments, shell: null, ct);
    }

    public async Task<string> RenderAsync(string body, string[] arguments, string? shell, CancellationToken ct = default)
    {
        // 0. Shell 兼容性检查
        if (shell is "bash" && OperatingSystem.IsWindows())
        {
            body = $"[Warning: This skill requires bash, but the current environment is Windows. Shell commands may not execute correctly.]\n\n{body}";
            _logger.LogWarning("Skill requires bash shell but running on Windows");
        }

        // 1. 参数替换
        var result = ReplaceArguments(body, arguments);

        // 2. Shell 预处理
        if (_shellExecutor is not null)
        {
            result = await ExecuteShellCommands(result, ct);
        }

        return result;
    }

    internal static string ReplaceArguments(string body, string[] arguments)
    {
        var fullArgs = string.Join(" ", arguments);

        // 先替换带索引的 $ARGUMENTS[N]（避免被 $ARGUMENTS 整体替换覆盖）
        var result = Regex.Replace(body, @"\$ARGUMENTS\[(\d+)\]", match =>
        {
            var index = int.Parse(match.Groups[1].Value);
            return index < arguments.Length ? arguments[index] : "";
        });

        // 再替换 $ARGUMENTS 整体
        result = result.Replace("$ARGUMENTS", fullArgs);

        return result;
    }

    private async Task<string> ExecuteShellCommands(string body, CancellationToken ct)
    {
        var pattern = @"!`([^`]+)`";
        var matches = Regex.Matches(body, pattern);

        foreach (var match in matches.Cast<Match>().Reverse())
        {
            var command = match.Groups[1].Value;

            _outputRenderer?.OnShellPreprocess(command);
            _logger.LogInformation("Skill shell preprocess: {Command}", command);

            var shellResult = await _shellExecutor!.ExecuteAsync(
                command,
                TimeSpan.FromSeconds(_options.ShellTimeout),
                ct);

            var replacement = shellResult.TimedOut
                ? $"[Shell timeout: {command}]"
                : shellResult.ExitCode != 0
                    ? $"[Shell error (exit {shellResult.ExitCode}): {shellResult.Error}]"
                    : shellResult.Output;

            body = body[..match.Index] + replacement + body[(match.Index + match.Length)..];
        }

        return body;
    }
}
