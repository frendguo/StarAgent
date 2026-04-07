using System.Diagnostics;
using Spectre.Console;

namespace StarAgent.AgentLoop;

/// <summary>
/// 基于 Spectre.Console 的 Rich UI 渲染器。
/// 提供彩色输出、工具调用面板、角色颜色区分、Spinner 动画、思考计时、token 统计等增强体验。
/// </summary>
public class SpectreRenderer : IAgentOutputRenderer
{
    private readonly IAnsiConsole _console;
    private ConsoleSpinner? _activeSpinner;
    private Stopwatch? _thinkingStopwatch;
    private int _totalInputTokens;
    private int _totalOutputTokens;

    public SpectreRenderer(IAnsiConsole console)
    {
        _console = console;
    }

    public SpectreRenderer() : this(AnsiConsole.Console)
    {
    }

    public IAsyncDisposable OnLlmCallStart()
    {
        _activeSpinner = new ConsoleSpinner(_console, "Thinking...");
        return _activeSpinner;
    }

    private void StopSpinner()
    {
        _activeSpinner?.Stop();
        _activeSpinner = null;
    }

    public void OnThinkingStart()
    {
        StopSpinner();
        _thinkingStopwatch = Stopwatch.StartNew();
        _console.MarkupLine("[dim]💭 思考中...[/]");
    }

    public void OnThinkingDelta(string text)
    {
        _console.Write(new Text(text, new Style(Color.Grey)));
    }

    public void OnTextStart(bool afterThinking)
    {
        StopSpinner();
        if (afterThinking && _thinkingStopwatch is not null)
        {
            _thinkingStopwatch.Stop();
            var elapsed = _thinkingStopwatch.Elapsed.TotalSeconds;
            _console.WriteLine();
            _console.MarkupLine($"[dim]─── 思考 {elapsed:F1}s ───[/]");
        }
        else if (afterThinking)
        {
            _console.WriteLine();
        }
    }

    public void OnTextDelta(string text)
    {
        _console.Write(new Text(text));
    }

    public void OnResponseEnd(bool hadOutput)
    {
        _thinkingStopwatch = null;
        if (hadOutput)
        {
            _console.WriteLine();
        }
    }

    public void OnToolCallStart(string toolName, string argsJson)
    {
        var content = string.IsNullOrEmpty(argsJson)
            ? "(no arguments)"
            : argsJson;

        var panel = new Panel(Markup.Escape(content))
            .Header($"[bold mediumpurple3_1]{Markup.Escape(toolName)}[/]")
            .Border(BoxBorder.Rounded)
            .BorderColor(Color.Grey)
            .Expand();
        _console.Write(panel);
    }

    public void OnToolCallComplete(string toolName, bool isError)
    {
        if (isError)
        {
            _console.MarkupLine($"[red]✗[/] [bold]{Markup.Escape(toolName)}[/] [red]failed.[/]");
        }
        else
        {
            _console.MarkupLine($"[green]✓[/] [bold]{Markup.Escape(toolName)}[/] [green]done.[/]");
        }
    }

    public void OnError(string message)
    {
        StopSpinner();
        _console.MarkupLine($"[bold red]Error:[/] {Markup.Escape(message)}");
    }

    public void OnWarning(string message)
    {
        _console.MarkupLine($"[bold yellow]Warning:[/] {Markup.Escape(message)}");
    }

    public void OnTokenUsage(int inputTokens, int outputTokens)
    {
        _totalInputTokens += inputTokens;
        _totalOutputTokens += outputTokens;
        var total = _totalInputTokens + _totalOutputTokens;
        _console.MarkupLine($"[dim]tokens: {_totalInputTokens:N0} in + {_totalOutputTokens:N0} out = {total:N0} total[/]");
    }

    /// <summary>
    /// 渲染启动信息面板。
    /// </summary>
    public void RenderStartupInfo(string provider, string model, string apiKeySource, string psPath, string psVersion, string workingDirectory, IEnumerable<string> toolNames)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Grey)
            .AddColumn(new TableColumn("[bold]Setting[/]").NoWrap())
            .AddColumn(new TableColumn("[bold]Value[/]"));

        table.AddRow("[dim]Provider[/]", Markup.Escape(provider));
        table.AddRow("[dim]Model[/]", $"[cyan]{Markup.Escape(model)}[/]");
        table.AddRow("[dim]API Key[/]", Markup.Escape(apiKeySource));
        table.AddRow("[dim]PowerShell[/]", $"{Markup.Escape(psPath)} [dim](v{Markup.Escape(psVersion)})[/]");
        table.AddRow("[dim]Working Dir[/]", $"[green]{Markup.Escape(workingDirectory)}[/]");
        table.AddRow("[dim]Tools[/]", string.Join(", ", toolNames.Select(n => $"[mediumpurple3_1]{Markup.Escape(n)}[/]")));

        var panel = new Panel(table)
            .Header("[bold blue]StarAgent[/]")
            .Border(BoxBorder.Double)
            .BorderColor(Color.Blue);

        _console.Write(panel);
        _console.MarkupLine("[dim]Type 'exit' or 'quit' to exit, or press Ctrl+C.[/]");
        _console.WriteLine();
    }

    public void OnSkillActivated(string skillName, SkillTrigger trigger)
    {
        var triggerText = trigger == SkillTrigger.User ? "user" : "agent";
        _console.MarkupLine($"[bold cyan]⚡ Skill[/] [bold]{Markup.Escape(skillName)}[/] [dim]activated by {triggerText}[/]");
    }

    public void OnShellPreprocess(string command)
    {
        _console.MarkupLine($"[dim]  ▸ shell:[/] [italic]{Markup.Escape(command)}[/]");
    }
}
