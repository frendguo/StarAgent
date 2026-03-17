namespace StarAgent.TUI;

internal enum LineType
{
    UserMessage,
    AssistantText,
    Thinking,
    ToolPanel,
    ToolResult,
    Error,
    Warning,
    Separator
}

internal record OutputLine(LineType Type, string Text);
