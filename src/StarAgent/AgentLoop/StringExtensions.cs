namespace StarAgent.AgentLoop;

internal static class StringExtensions
{
    /// <summary>
    /// 截断字符串到指定最大长度，超出部分用 "..." 替代。
    /// </summary>
    public static string Truncate(this string value, int maxLength)
    {
        if (value.Length <= maxLength) return value;
        return value[..maxLength] + "...";
    }

    /// <summary>
    /// 格式化 token 数量为可读字符串。
    /// >= 1M → "1.2M tokens"，>= 1K → "12.3K tokens"，否则 "1,234 tokens"。
    /// </summary>
    public static string FormatTokens(int total)
    {
        return total switch
        {
            >= 1_000_000 => $"{total / 1_000_000.0:F1}M tokens",
            >= 1_000 => $"{total / 1_000.0:F1}K tokens",
            _ => $"{total:N0} tokens"
        };
    }
}
