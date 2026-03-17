using Spectre.Console;

namespace StarAgent.PocTests;

/// <summary>
/// POC: DECSTBM (Scrolling Region) + Spectre.Console Panel 混用验证。
/// 验证固定状态栏核心技术方案。
/// </summary>
public static class PocScrollRegion
{
    public static void Run()
    {
        Console.Clear();
        var height = Console.WindowHeight;

        // 设置滚动区域：第 1 行到倒数第 2 行（留最后一行给状态栏）
        Console.Write($"\x1b[1;{height - 1}r");

        // 在滚动区域内使用 Spectre Panel
        AnsiConsole.Write(new Panel("这是一段测试内容\nThis is test content")
            .Header("[bold]Spectre Panel[/]")
            .Border(BoxBorder.Rounded)
            .BorderColor(Color.Grey));

        AnsiConsole.MarkupLine("[green]Streaming text line 1...[/]");
        AnsiConsole.MarkupLine("[cyan]Streaming text line 2...[/]");
        AnsiConsole.MarkupLine("[yellow]Streaming text line 3...[/]");

        // 渲染状态栏到最后一行
        RenderStatusBar(height, "claude-sonnet-4", 0, "v0.1.0");

        // 模拟高速流式输出
        for (var i = 0; i < 50; i++)
        {
            Console.Write($"Token_{i} ");
            Thread.Sleep(30);
        }
        Console.WriteLine();

        // 更新状态栏
        RenderStatusBar(height, "claude-sonnet-4", 1234, "v0.1.0");

        AnsiConsole.MarkupLine("\n[dim]按任意键测试 resize...[/]");
        Console.ReadKey(true);

        // 模拟 resize
        var newHeight = Console.WindowHeight;
        Console.Write($"\x1b[1;{newHeight - 1}r");
        RenderStatusBar(newHeight, "claude-sonnet-4", 1234, "v0.1.0");

        AnsiConsole.MarkupLine("[dim]按任意键退出...[/]");
        Console.ReadKey(true);

        // 清理：重置滚动区域
        Console.Write("\x1b[r");
        Console.Clear();
    }

    private static void RenderStatusBar(int windowHeight, string model, int tokens, string version)
    {
        // 保存光标
        Console.Write("\x1b[s");
        // 移动到最后一行，清除该行
        Console.Write($"\x1b[{windowHeight};1H\x1b[K");
        // 渲染状态栏内容
        var tokensStr = tokens >= 100_000
            ? $"{tokens / 1000}K tokens"
            : $"{tokens:N0} tokens";
        Console.Write($"\x1b[7m  {model} \u2502 {tokensStr} \u2502 {version}  \x1b[0m");
        // 恢复光标
        Console.Write("\x1b[u");
    }
}
