using System.Diagnostics;
using StarAgent.AgentLoop;

namespace StarAgent.TUI;

/// <summary>
/// Agent 状态枚举，用于 Ctrl+C 行为分发。
/// </summary>
internal enum AgentState
{
    WaitingInput,
    LlmStreaming,
    ToolExecuting
}

/// <summary>
/// Terminal.Gui TUI 模式的渲染器。
/// 实现所有渲染接口，通过 OutputView 显示内容，通过 App.Invoke() 调度 UI 更新。
/// </summary>
internal sealed class TerminalGuiRenderer
    : IAgentOutputRenderer, IStatusBarRenderer, IInputDecorationRenderer, IToolResultRenderer
{
    private OutputView? _outputView;
    private Stopwatch? _thinkingStopwatch;
    private int _totalInputTokens;
    private int _totalOutputTokens;
    private string _modelName = "";
    private string _version = "";
    private AgentState _state = AgentState.WaitingInput;
    private Action<string>? _statusBarUpdater;
    private Action<bool>? _inputEnabledSetter;
    private bool _hasThinkingOutput;

    public AgentState State => _state;

    /// <summary>
    /// 延迟注入 View 引用（在 MainView 构建后调用）。
    /// </summary>
    public void BindViews(
        OutputView outputView,
        Action<string> statusBarUpdater,
        Action<bool> inputEnabledSetter)
    {
        _outputView = outputView ?? throw new ArgumentNullException(nameof(outputView));
        _statusBarUpdater = statusBarUpdater ?? throw new ArgumentNullException(nameof(statusBarUpdater));
        _inputEnabledSetter = inputEnabledSetter ?? throw new ArgumentNullException(nameof(inputEnabledSetter));
    }

    private OutputView Output
    {
        get
        {
            Debug.Assert(_outputView is not null, "BindViews must be called before using the renderer.");
            return _outputView!;
        }
    }

    // ---- IAgentOutputRenderer ----

    public IAsyncDisposable OnLlmCallStart()
    {
        _state = AgentState.LlmStreaming;
        _hasThinkingOutput = false;
        _inputEnabledSetter?.Invoke(false);
        Output.ShowSpinner("Thinking...");
        return new CallbackAsyncDisposable(() => Output.HideSpinner());
    }

    public void OnThinkingStart()
    {
        Output.HideSpinner();
        _thinkingStopwatch = Stopwatch.StartNew();
        _hasThinkingOutput = true;
    }

    public void OnThinkingDelta(string text)
    {
        Output.AppendThinkingDelta(text);
    }

    public void OnTextStart(bool afterThinking)
    {
        Output.HideSpinner();
        if (afterThinking && _thinkingStopwatch is not null)
        {
            _thinkingStopwatch.Stop();
            Output.ForceFlush();
            Output.AppendThinkingSummary(_thinkingStopwatch.Elapsed.TotalSeconds);
        }
    }

    public void OnTextDelta(string text)
    {
        Output.AppendTextDelta(text);
    }

    public void OnResponseEnd(bool hadOutput)
    {
        _thinkingStopwatch = null;
        Output.ForceFlush();
        if (hadOutput)
        {
            Output.EndCurrentBlock();
        }
        _state = AgentState.WaitingInput;
        _inputEnabledSetter?.Invoke(true);
    }

    public void OnToolCallStart(string toolName, string argsJson)
    {
        _state = AgentState.ToolExecuting;
        Output.AppendToolPanel(toolName, argsJson);
    }

    public void OnToolCallComplete(string toolName, bool isError, string resultContent)
    {
        var summary = GetToolResultSummary(resultContent);
        Output.AppendToolResult(toolName, isError, summary);
    }

    private static string GetToolResultSummary(string content, int maxLines = 3)
    {
        var lines = content.Split('\n');
        if (lines.Length <= maxLines) return content;
        return string.Join('\n', lines.Take(maxLines)) + $"\n... (showing {maxLines} of {lines.Length} lines)";
    }

    public void OnError(string message)
    {
        Output.HideSpinner();
        Output.AppendError(message);
    }

    public void OnWarning(string message)
    {
        Output.AppendWarning(message);
    }

    public void OnTokenUsage(int inputTokens, int outputTokens)
    {
        _totalInputTokens += inputTokens;
        _totalOutputTokens += outputTokens;
        var total = _totalInputTokens + _totalOutputTokens;
        var tokensStr = StringExtensions.FormatTokens(total);
        _statusBarUpdater?.Invoke($"  {_modelName} │ {tokensStr} │ {_version}  ");
    }

    // ---- IStatusBarRenderer ----

    public void InitializeStatusBar(string modelName, string version)
    {
        _modelName = modelName;
        _version = version;
        _statusBarUpdater?.Invoke($"  {modelName} │ 0 tokens │ {version}  ");
    }

    public void CleanupStatusBar()
    {
        // Terminal.Gui 在 App.Shutdown 时自动清理
    }

    // ---- IInputDecorationRenderer ----

    public void OnInputStart()
    {
        _inputEnabledSetter?.Invoke(true);
    }

    public void OnInputEnd()
    {
        // TUI 模式下输入区域始终可见，无需额外操作
    }

    public void OnCandidatesShow(IReadOnlyList<CandidateItem> candidates, int selectedIndex)
    {
        // TODO: 实现候选列表
    }

    public void OnCandidatesHide()
    {
        // TODO: 实现候选列表隐藏
    }

    // ---- IToolResultRenderer ----

    public void ToggleLastToolResult()
    {
        // TODO: 实现工具结果展开/折叠
    }

    public void OnDiff(string filePath, string oldContent, string newContent)
    {
        // TODO: 实现 Diff 视图
    }

    /// <summary>
    /// 处理 Ctrl+C，根据当前状态决定行为。
    /// </summary>
    public void HandleCtrlC(CancellationTokenSource cts)
    {
        switch (_state)
        {
            case AgentState.LlmStreaming:
                cts.Cancel();
                Output.HideSpinner();
                Output.AppendWarning("LLM call cancelled by user.");
                break;
            case AgentState.ToolExecuting:
                cts.Cancel();
                Output.AppendWarning("Tool execution cancelled by user.");
                break;
            case AgentState.WaitingInput:
                // 等待输入时 Ctrl+C 退出程序
                Output.AppendWarning("Exiting...");
                break;
        }
    }

    private sealed class CallbackAsyncDisposable(Action callback) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            callback();
            return ValueTask.CompletedTask;
        }
    }
}
