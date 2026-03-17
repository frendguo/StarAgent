using Terminal.Gui.Drawing;
using TgAttribute = Terminal.Gui.Drawing.Attribute;

namespace StarAgent.TUI;

/// <summary>
/// TUI 颜色主题。
/// 哲学：背景完全交给终端主题，只用少量前景色区分角色。
/// </summary>
internal static class Theme
{
    // 前景色 — 仅 4 个语义色 + 2 个灰度
    public static readonly Color Dim = new(128, 128, 128);         // 次要信息 / 思考 / 分隔线
    public static readonly Color Blue = new(100, 149, 237);        // 用户输入
    public static readonly Color Green = new(72, 199, 142);        // 工具成功
    public static readonly Color Red = new(239, 68, 68);           // 错误
    public static readonly Color Yellow = new(234, 179, 8);        // 警告

    public static TgAttribute GetLineAttribute(LineType type, TgAttribute normal)
    {
        var bg = normal.Background;
        return type switch
        {
            LineType.UserMessage => new TgAttribute(Blue, bg),
            LineType.AssistantText => normal,                       // 默认终端前景
            LineType.Thinking => new TgAttribute(Dim, bg),
            LineType.ToolPanel => new TgAttribute(Dim, bg),
            LineType.ToolResult => new TgAttribute(Dim, bg),
            LineType.Error => new TgAttribute(Red, bg),
            LineType.Warning => new TgAttribute(Yellow, bg),
            LineType.Separator => normal,
            _ => normal
        };
    }
}
