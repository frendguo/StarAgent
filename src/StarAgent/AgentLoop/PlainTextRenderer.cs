namespace StarAgent.AgentLoop;

/// <summary>
/// 纯文本渲染器，封装 AgentLoop 原有的 [思考中]/[回答]/[tool] 标签输出行为。
/// </summary>
public class PlainTextRenderer : IAgentOutputRenderer
{
    private readonly IUserInterface _ui;

    public PlainTextRenderer(IUserInterface ui)
    {
        _ui = ui;
    }

    public IAsyncDisposable OnLlmCallStart() => NullAsyncDisposable.Instance;

    public void OnThinkingStart() => _ui.WriteLine("[思考中]");

    public void OnThinkingDelta(string text) => _ui.Write(text);

    public void OnTextStart(bool afterThinking)
    {
        if (afterThinking)
        {
            _ui.WriteLine("");
            _ui.WriteLine("[回答]");
        }
    }

    public void OnTextDelta(string text) => _ui.Write(text);

    public void OnResponseEnd(bool hadOutput)
    {
        if (hadOutput)
        {
            _ui.WriteLine("");
        }
    }

    public void OnToolCallStart(string toolName, string argsJson)
    {
        var display = string.IsNullOrEmpty(argsJson) ? "" : argsJson;
        _ui.WriteLine($"[{toolName}]({display})");
    }

    public void OnToolCallComplete(string toolName, bool isError, string resultContent)
    {
        _ui.WriteLine($"[{toolName}] Done. {resultContent.Truncate(200)}");
    }

    public void OnError(string message) => _ui.WriteLine($"[Error] {message}");

    public void OnWarning(string message) => _ui.WriteLine($"Warning: {message}");
}
