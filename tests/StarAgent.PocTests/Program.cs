using System.Text;
using StarAgent.PocTests;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

var command = args.Length > 0 ? args[0].ToLowerInvariant() : "";

switch (command)
{
    case "scrollregion":
        PocScrollRegion.Run();
        break;
    case "cjk":
        PocCjkPanel.Run();
        break;
    case "readkey":
        PocReadKey.Run();
        break;
    default:
        Console.WriteLine("StarAgent POC Tests");
        Console.WriteLine("用法: dotnet run --project tests/StarAgent.PocTests -- <command>");
        Console.WriteLine();
        Console.WriteLine("可用命令:");
        Console.WriteLine("  scrollregion  - DECSTBM + Spectre Panel 混用验证");
        Console.WriteLine("  cjk           - CJK 字符 Panel 渲染验证");
        Console.WriteLine("  readkey       - Console.ReadKey 按键捕获验证");
        break;
}
