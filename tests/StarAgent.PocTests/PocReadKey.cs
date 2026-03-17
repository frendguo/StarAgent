namespace StarAgent.PocTests;

/// <summary>
/// POC: Console.ReadKey 跨终端按键捕获行为验证。
/// 验证特殊按键在不同终端中的行为。
/// </summary>
public static class PocReadKey
{
    public static void Run()
    {
        Console.WriteLine("按键捕获测试 (按 Ctrl+C 退出)");
        Console.WriteLine("请依次测试: ↑ ↓ ← → Tab Esc Enter Ctrl+O Ctrl+C");
        Console.WriteLine(new string('-', 60));

        while (true)
        {
            var key = Console.ReadKey(intercept: true);

            if (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control))
            {
                Console.WriteLine("\nCtrl+C 检测到，退出...");
                break;
            }

            Console.WriteLine(
                $"Key={key.Key,-15} Char=0x{(int)key.KeyChar:X4} ({(int)key.KeyChar,5}) " +
                $"Modifiers={key.Modifiers,-20} " +
                $"Display={GetKeyDisplay(key)}");
        }
    }

    private static string GetKeyDisplay(ConsoleKeyInfo key) => key.Key switch
    {
        ConsoleKey.UpArrow => "↑",
        ConsoleKey.DownArrow => "↓",
        ConsoleKey.LeftArrow => "←",
        ConsoleKey.RightArrow => "→",
        ConsoleKey.Tab => "Tab",
        ConsoleKey.Escape => "Esc",
        ConsoleKey.Enter => "Enter",
        ConsoleKey.Backspace => "Backspace",
        ConsoleKey.Delete => "Delete",
        ConsoleKey.Home => "Home",
        ConsoleKey.End => "End",
        ConsoleKey.O when key.Modifiers.HasFlag(ConsoleModifiers.Control) => "Ctrl+O",
        _ when key.Modifiers.HasFlag(ConsoleModifiers.Control) => $"Ctrl+{key.Key}",
        _ when key.Modifiers.HasFlag(ConsoleModifiers.Alt) => $"Alt+{key.Key}",
        _ => key.KeyChar.ToString()
    };
}
