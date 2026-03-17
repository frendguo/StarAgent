namespace StarAgent.AgentLoop;

/// <summary>
/// 工具结果条目，支持摘要显示和展开/折叠。
/// 使用 class 而非 record，因为包含可变 UI 状态 (IsExpanded)。
/// </summary>
public class ToolResultEntry
{
    private readonly Lazy<string[]> _lines;
    private readonly Lazy<int> _byteCount;

    public ToolResultEntry(string toolName, string fullContent, bool isError)
    {
        ToolName = toolName;
        FullContent = fullContent;
        IsError = isError;
        _lines = new Lazy<string[]>(() => fullContent.Split('\n'));
        _byteCount = new Lazy<int>(() => System.Text.Encoding.UTF8.GetByteCount(fullContent));
    }

    public string ToolName { get; }
    public string FullContent { get; }
    public bool IsError { get; }
    public bool IsExpanded { get; set; }

    /// <summary>
    /// 获取结果摘要（前 N 行）。
    /// </summary>
    public string GetSummary(int maxLines = 3)
    {
        var lines = _lines.Value;
        if (lines.Length <= maxLines) return FullContent;
        return string.Join('\n', lines.Take(maxLines)) + $"\n... ({maxLines}/{lines.Length} lines)";
    }

    /// <summary>
    /// 获取内容统计信息。
    /// </summary>
    public string GetStats()
    {
        var lineCount = _lines.Value.Length;
        var bytes = _byteCount.Value;
        var sizeStr = bytes >= 1024
            ? $"{bytes / 1024.0:F1}KB"
            : $"{bytes}B";
        return $"{lineCount} lines, {sizeStr}";
    }
}
