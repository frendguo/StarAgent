using Spectre.Console;

namespace StarAgent.PocTests;

/// <summary>
/// POC: CJK 字符在 Spectre.Console Panel 中的渲染验证。
/// 验证中英文混合内容的 Panel 边框对齐。
/// </summary>
public static class PocCjkPanel
{
    public static void Run()
    {
        AnsiConsole.MarkupLine("[bold]CJK Panel 渲染测试[/]\n");

        // 测试 1: 纯中文内容
        AnsiConsole.Write(new Panel("这是中文内容，测试 Panel 边框对齐")
            .Header("[bold]工具结果[/]")
            .Border(BoxBorder.Rounded));

        // 测试 2: 中英文混合 + JSON
        AnsiConsole.Write(new Panel("Mixed 中英文 content: {\"路径\": \"C:\\Users\\test\"}")
            .Header("[bold]Mixed Content[/]")
            .Border(BoxBorder.Rounded)
            .Expand());

        // 测试 3: 多行中文
        AnsiConsole.Write(new Panel(
            "第一行：工具执行成功\n" +
            "第二行：读取文件 C:\\Users\\test\\文档\\readme.md\n" +
            "第三行：共 1,234 字节")
            .Header("[bold green]ReadFile[/]")
            .Border(BoxBorder.Rounded)
            .BorderColor(Color.Grey));

        // 测试 4: 长内容截断
        var longContent = string.Join("\n",
            Enumerable.Range(1, 20).Select(i => $"行 {i}: 这是一段很长的中文内容用于测试截断显示效果"));
        AnsiConsole.Write(new Panel(longContent)
            .Header("[bold]长内容[/]")
            .Border(BoxBorder.Rounded)
            .Expand());

        // 测试 5: Emoji + CJK
        AnsiConsole.Write(new Panel("✓ 执行完成 │ ✗ 执行失败 │ 💭 思考中...")
            .Header("[bold]状态标记[/]")
            .Border(BoxBorder.Rounded));

        AnsiConsole.MarkupLine("\n[dim]按任意键退出...[/]");
        Console.ReadKey(true);
    }
}
