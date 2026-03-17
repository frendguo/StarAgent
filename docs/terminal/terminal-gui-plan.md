# StarAgent Terminal.Gui 迁移设计方案

> 编写日期: 2026-03-17
> 基于: docs/terminal/research.md 4.7 节团队研讨结论
> 替代: docs/terminal/plan.md（原 Spectre.Console + ANSI 方案）
> 评审修订: 2026-03-17（修复四维评审发现的 26 项问题）

---

## 一、Context

### 为什么迁移

当前 Spectre.Console + ANSI 方案在实现 Claude Code 风格的固定状态栏和输入框时存在根本性冲突：stdout 是一维顺序流，Spectre 的 Panel/Table 不知道 ANSI Scrolling Region 的存在，两者互相干扰。更重要的是，项目的长远目标是"打造强大的 TUI Terminal Agent"——多面板布局、Tab 多会话、鼠标交互等高级功能在 Spectre+ANSI 方案下不可能实现（11 项中 6 项标记为"不可能"）。

### 迁移目标

将 UI 层从 Spectre.Console + 手写 ANSI 迁移到 Terminal.Gui v2，保持 AgentLoop 核心逻辑不变，为后续高级 TUI 功能打下基础。

---

## 二、设计决策

### D1. 采用 Terminal.Gui v2 替代 Spectre.Console

推翻原 plan.md 的 D1 决策。Terminal.Gui v2 (Beta, 目标 2026-03-31 正式发布) 提供完整的控件体系、布局引擎、鼠标支持和主题系统，是实现"强大 TUI Agent"的唯一可行路径。

### D2. AgentLoop 后台线程 + App.Invoke()（方案 A）

Terminal.Gui v2 的 `app.Run()` 独占主线程。AgentLoop 的 while 循环放到后台线程运行，通过 `view.App?.Invoke()` 跨线程更新 UI。

**理由**：
- AgentLoop 核心 while + await foreach 结构**完全保留**
- 与 Terminal.Gui v2 官方推荐的实例化模式一致
- 工具执行（如 PowerShell）自然在后台，不阻塞 UI
- 后台线程用默认 ThreadPool SynchronizationContext，规避已知 SyncContext 陷阱

### D3. IUserInterface 升级为异步

`ReadInput()` 从同步 `Console.ReadLine()` 改为异步 `ReadInputAsync()`，通过 `Channel<string>` 从 TextView 事件传递输入。这是唯一需要修改签名的现有接口。

### D4. 保留 PlainTextRenderer 作为降级方案

非交互环境（管道、CI/CD）下 Terminal.Gui 无法运行。保留 PlainTextRenderer + 原 ConsoleUserInterface 作为 fallback，通过配置或自动检测切换。TUI 初始化失败时自动 fallback 到 Plain 模式。

### D5. 渲染接口体系保持不变

`IAgentOutputRenderer`、`IStatusBarRenderer`、`IInputDecorationRenderer`、`IToolResultRenderer` 四个接口签名不变，新增 `TerminalGuiRenderer` 实现全部四个接口（包括 `OnCandidatesShow`/`OnCandidatesHide`）。AgentLoop 零改动（除 ReadInput 异步化外）。

### D6. 移除 Spectre.Console 依赖

迁移完成后移除 `Spectre.Console` NuGet 包（包括 `tests/StarAgent.PocTests` 项目中的引用）。TerminalGuiRenderer 内不使用任何 Spectre 组件。

### D7. 禁用 Console Logger

Terminal.Gui 接管终端后，`Console.WriteLine` 会破坏 UI。`builder.AddConsole()` 在 TUI 模式下需禁用，仅保留文件日志（Serilog）。

### D8. 输入框使用 TextView（多行支持）

Agent 应用中用户经常需要粘贴代码片段或多行 prompt，使用 `TextView`（多行控件）替代 `TextField`（单行）。通过 Ctrl+Enter 提交输入，Enter 换行。

---

## 三、架构设计

### 3.1 整体架构

```
┌─────────────────────────────────────────────────────┐
│                    Program.cs                        │
│  检测环境 → TUI 模式 / Plain 模式                   │
└──────────────┬────────────────────┬─────────────────┘
               │ TUI 模式           │ Plain 模式
┌──────────────▼──────────────┐  ┌──▼──────────────────┐
│  app = Application.Create() │  │  原有流程            │
│  app.Init()                 │  │  ConsoleUserInterface │
│  app.Run(mainView)          │  │  PlainTextRenderer    │
│  app.Dispose()              │  └──────────────────────┘
└──────────────┬──────────────┘
               │
┌──────────────▼──────────────────────────────────────┐
│                   MainView : Window                  │
│  ┌────────────────────────────────────────────┐     │
│  │  OutputView (自定义 View, 可滚动)           │     │
│  │  ← TerminalGuiRenderer 通过 view.App.Invoke│     │
│  ├────────────────────────────────────────────┤     │
│  │  InputArea (TextView, 多行)                 │     │
│  │  Ctrl+Enter → _inputChannel.Writer.TryWrite │     │
│  ├────────────────────────────────────────────┤     │
│  │  StatusBar (Terminal.Gui 内置, Shortcut)     │     │
│  └────────────────────────────────────────────┘     │
│                                                      │
│  Loaded += Task.Run(AgentLoop.RunAsync)              │
└──────────────┬───────────────────────────────────────┘
               │ Channel<string>
┌──────────────▼──────────────────────────────────────┐
│          后台线程: AgentLoop.RunAsync(ct)            │
│                                                      │
│  while (await inputChannel.ReadAsync(ct))            │
│    history.AddUserMessage(input)                     │
│    while (iterations < MaxIterations)                │
│      await foreach (ev in llm.StreamAsync())         │
│        renderer.OnTextDelta(ev.Text)                 │
│          └→ 内部: _outputView.App?.Invoke(...)       │
│      await toolRegistry.ExecuteAsync(...)            │
│        └→ 工具在后台线程执行，不阻塞 UI             │
└──────────────────────────────────────────────────────┘
```

### 3.2 文件变更总览

| 文件 | 操作 | 说明 |
|------|------|------|
| **新增文件** | | |
| `src/StarAgent/TUI/MainView.cs` | 新建 | Terminal.Gui 主窗口，布局和事件绑定 |
| `src/StarAgent/TUI/OutputView.cs` | 新建 | 自定义对话输出 View（高频更新优化） |
| `src/StarAgent/TUI/TerminalGuiRenderer.cs` | 新建 | 实现全部 4 个渲染接口 |
| `src/StarAgent/TUI/ChannelUserInterface.cs` | 新建 | 基于 Channel 的异步用户接口 |
| `src/StarAgent/TUI/SpinnerView.cs` | 新建 | Braille Spinner 自定义 View |
| `src/StarAgent/TUI/OutputLine.cs` | 新建 | 输出行数据模型 |
| **修改文件** | | |
| `src/StarAgent/AgentLoop/IUserInterface.cs` | 修改 | `ReadInput()` → `ReadInputAsync()`（ConsoleUserInterface 在此文件内，一并修改） |
| `src/StarAgent/AgentLoop/AgentLoop.cs` | 修改 | `_ui.ReadInput()` → `await _ui.ReadInputAsync()` |
| `src/StarAgent/Program.cs` | 修改 | 环境检测 + TUI/Plain 分支 + 启动信息 |
| `src/StarAgent/StarAgent.csproj` | 修改 | 添加 Terminal.Gui，移除 Spectre.Console |
| **删除文件** | | |
| `src/StarAgent/AgentLoop/SpectreRenderer.cs` | 删除 | 被 TerminalGuiRenderer 替代 |
| `src/StarAgent/AgentLoop/StatusBar.cs` | 删除 | 被 Terminal.Gui 内置 StatusBar 替代（FormatTokens 迁移到 StringExtensions） |
| `src/StarAgent/AgentLoop/ConsoleSpinner.cs` | 删除 | 被 SpinnerView 替代 |
| **测试文件** | | |
| `tests/StarAgent.Tests/AgentLoop/AgentLoopTests.cs` | 修改 | 7 处 `ReadInput` mock 改为 `ReadInputAsync`（NSubstitute 异步 mock 语法） |
| `tests/StarAgent.Tests/AgentLoop/StatusBarTests.cs` | 修改 | 改为测试 `StringExtensions.FormatTokens()`（FormatTokens 迁移后） |
| `tests/StarAgent.IntegrationTests/Fixtures/TestUserInterface.cs` | 修改 | `ReadInput` → `ReadInputAsync`，从预设队列异步读取 |
| `tests/StarAgent.PocTests/StarAgent.PocTests.csproj` | 修改 | 移除 Spectre.Console 引用 |
| **无需修改** | | |
| `src/StarAgent/AgentLoop/PlainTextRenderer.cs` | 不变 | 只使用 Write/WriteLine，不涉及 ReadInput |
| `tests/StarAgent.IntegrationTests/Fixtures/FakeOutputRenderer.cs` | 不变 | IAgentOutputRenderer 签名未改 |

### 3.3 IUserInterface 异步化

> 注意：`ConsoleUserInterface` 类定义在 `IUserInterface.cs` 同文件内（非独立文件）。

**改动前**：
```csharp
public interface IUserInterface
{
    string? ReadInput(string prompt = "> ");
    void WriteLine(string message);
    void Write(string message);
}
```

**改动后**：
```csharp
public interface IUserInterface
{
    Task<string?> ReadInputAsync(string prompt = "> ", CancellationToken ct = default);
    void WriteLine(string message);
    void Write(string message);
}
```

**ConsoleUserInterface 适配**（同文件内，Plain 模式降级用）：
```csharp
public class ConsoleUserInterface : IUserInterface
{
    public Task<string?> ReadInputAsync(string prompt = "> ", CancellationToken ct = default)
    {
        Console.Write(prompt);
        return Task.FromResult(Console.ReadLine());
    }
    // Write/WriteLine 不变
}
```

**AgentLoop 改动**（仅一行）：
```csharp
// 改动前：var userInput = _ui.ReadInput();
// 改动后：
var userInput = await _ui.ReadInputAsync("> ", ct);
```

### 3.4 ChannelUserInterface（TUI 模式）

```csharp
public class ChannelUserInterface : IUserInterface
{
    private readonly Channel<string> _inputChannel = Channel.CreateUnbounded<string>();
    private bool _completed;

    /// <summary>TextView Ctrl+Enter 事件调用此方法写入输入。</summary>
    public void SubmitInput(string input) => _inputChannel.Writer.TryWrite(input);

    /// <summary>AgentLoop 后台线程调用此方法等待输入。</summary>
    public async Task<string?> ReadInputAsync(string prompt = "> ", CancellationToken ct = default)
    {
        try
        {
            return await _inputChannel.Reader.ReadAsync(ct);
        }
        catch (Exception) when (ex is OperationCanceledException or ChannelClosedException)
        {
            return null;  // 触发 AgentLoop 退出
        }
    }

    /// <summary>通知 AgentLoop 退出（用户关闭窗口时）。</summary>
    public void Complete()
    {
        if (_completed) return;
        _completed = true;
        _inputChannel.Writer.TryComplete();
    }

    // Write/WriteLine 在 TUI 模式下为空操作（输出由 Renderer 管理）
    // 加 Debug.Assert 防止误用
    public void WriteLine(string message)
    {
        Debug.Assert(false, "ChannelUserInterface.WriteLine should not be called in TUI mode");
    }
    public void Write(string message)
    {
        Debug.Assert(false, "ChannelUserInterface.Write should not be called in TUI mode");
    }
}
```

### 3.5 MainView 布局

```csharp
public class MainView : Window
{
    private readonly OutputView _outputView;
    private readonly TextView _inputArea;
    private readonly StatusBar _statusBar;
    private readonly ChannelUserInterface _channelUi;
    private readonly AgentLoop _agentLoop;
    private readonly CancellationTokenSource _cts = new();
    private Task? _agentTask;  // 保存后台 Task 引用，Dispose 时等待

    // 暴露给 TerminalGuiRenderer 绑定
    public OutputView OutputView => _outputView;
    public TextView InputArea => _inputArea;
    public StatusBar AppStatusBar => _statusBar;

    public MainView(AgentLoop agentLoop, ChannelUserInterface channelUi)
    {
        _agentLoop = agentLoop;
        _channelUi = channelUi;
        Title = "StarAgent";

        // 输出区：填满除底部 3 行外的全部空间（留 2 行给输入 + 1 行给状态栏）
        _outputView = new OutputView
        {
            X = 0, Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(3)
        };

        // 输入区：多行 TextView，倒数第 3 行，高度 2 行
        var inputLabel = new Label
        {
            X = 0, Y = Pos.AnchorEnd(3),
            Text = "> ",
            CanFocus = false
        };

        _inputArea = new TextView
        {
            X = 2, Y = Pos.AnchorEnd(3),
            Width = Dim.Fill(),
            Height = 2,
            CanFocus = true,
            WordWrap = true
        };

        // Ctrl+Enter 提交输入
        _inputArea.KeyDown += (sender, e) =>
        {
            if (e.KeyCode == (KeyCode.Enter | KeyCode.CtrlMask))
            {
                e.Handled = true;
                SubmitCurrentInput();
            }
        };

        // 状态栏：最底行，使用 Shortcut（v2 API）
        _statusBar = new StatusBar(new Shortcut[]
        {
            new(Key.Empty, "model", null),
            new(Key.Empty, "0 tokens", null),
            new(Key.Empty, "v0.1.0", null)
        });

        Add(_outputView, inputLabel, _inputArea, _statusBar);

        // 订阅 Loaded 事件（v2 推荐事件模式而非 override）
        Loaded += OnLoaded;
    }

    private void OnLoaded(object? sender, EventArgs e)
    {
        _inputArea.SetFocus();

        // 在后台线程启动 AgentLoop，保存 Task 引用
        _agentTask = Task.Run(async () =>
        {
            try
            {
                await _agentLoop.RunAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                // 将异常显示到 UI，而非静默吞掉
                App?.Invoke(() => _outputView.AppendError($"AgentLoop 异常: {ex.Message}"));
            }
            finally
            {
                App?.Invoke(() =>
                {
                    try { App?.RequestStop(); }
                    catch { /* Application 可能已在关闭 */ }
                });
            }
        });
    }

    private void SubmitCurrentInput()
    {
        var text = _inputArea.Text?.Trim();
        if (string.IsNullOrEmpty(text)) return;

        _channelUi.SubmitInput(text);
        _inputArea.Text = "";
        _outputView.AppendUserMessage(text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts.Cancel();
            _channelUi.Complete();
            // 等待 AgentLoop Task 完成（最多 3 秒），避免资源竞争
            _agentTask?.Wait(TimeSpan.FromSeconds(3));
            _cts.Dispose();
        }
        base.Dispose(disposing);
    }
}
```

### 3.6 OutputView（自定义高频更新 View）

Terminal.Gui 官方建议高频文本流使用自定义 View 而非 TextView。

```csharp
/// <summary>
/// 自定义对话输出视图。
/// 维护内部文本缓冲区，支持高频增量追加和自动滚动。
/// </summary>
public class OutputView : View
{
    private readonly List<OutputLine> _lines = new();
    private int _scrollOffset;
    private bool _isAutoScroll = true;  // 自动滚动标志
    private readonly Lock _lock = new();
    private const int MaxLines = 10_000;  // 内存上限

    // 批量更新缓冲（80ms flush，与 SpectreRenderer 一致）
    private readonly StringBuilder _pendingText = new();
    private Timer? _flushTimer;

    /// <summary>追加流式文本增量（线程安全，通过 Invoke 调度到主线程）。</summary>
    public void AppendTextDelta(string text)
    {
        lock (_lock)
        {
            _pendingText.Append(text);
            _flushTimer ??= new Timer(_ => Flush(), null, 80, Timeout.Infinite);
            _flushTimer.Change(80, Timeout.Infinite);
        }
    }

    /// <summary>强制刷新缓冲区（OnResponseEnd 前调用，确保文本不丢失）。</summary>
    public void ForceFlush()
    {
        Flush();
    }

    private void Flush()
    {
        // lock 仅保护 buffer 读写，Invoke 在 lock 外调用（防止潜在死锁）
        string text;
        lock (_lock)
        {
            if (_pendingText.Length == 0) return;
            text = _pendingText.ToString();
            _pendingText.Clear();
        }

        App?.Invoke(() =>
        {
            AppendToCurrentBlock(text);
            if (_isAutoScroll) ScrollToBottom();
            SetNeedsDraw();
        });
    }

    // --- 鼠标滚轮处理：控制自动滚动 ---

    protected override bool OnMouseEvent(MouseEventArgs args)
    {
        if (args.Flags.HasFlag(MouseFlags.WheeledUp))
        {
            _isAutoScroll = false;
            ScrollUp();
            return true;
        }
        if (args.Flags.HasFlag(MouseFlags.WheeledDown))
        {
            ScrollDown();
            // 滚到底部时恢复自动滚动
            if (IsAtBottom()) _isAutoScroll = true;
            return true;
        }
        return base.OnMouseEvent(args);
    }

    // End 键恢复自动滚动
    protected override bool OnKeyDown(Key key)
    {
        if (key.KeyCode == KeyCode.End)
        {
            _isAutoScroll = true;
            ScrollToBottom();
            SetNeedsDraw();
            return true;
        }
        return base.OnKeyDown(key);
    }

    // 其他方法：AppendUserMessage, AppendToolPanel, AppendThinkingSummary,
    //           AppendError, AppendWarning, ShowSpinner, HideSpinner, Clear 等
    // 每个方法通过 App.Invoke 在主线程操作 _lines，然后 SetNeedsDraw

    /// <summary>超出上限时移除最旧的行。</summary>
    private void TrimIfNeeded()
    {
        if (_lines.Count > MaxLines)
        {
            var removeCount = _lines.Count - MaxLines;
            _lines.RemoveRange(0, removeCount);
            _scrollOffset = Math.Max(0, _scrollOffset - removeCount);
        }
    }

    protected override bool OnDrawingContent()
    {
        // 遍历可见行，逐行绘制到 Viewport
        // 使用 Rune.GetColumns() 计算 CJK 宽字符显示宽度
        // 不同 LineType 用不同 ColorScheme 着色（通过主题系统）
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _flushTimer?.Dispose();
        base.Dispose(disposing);
    }
}
```

**OutputLine 数据模型**：
```csharp
internal enum LineType { UserMessage, AssistantText, Thinking, ToolPanel, ToolResult, Error, Warning, Separator }

internal record OutputLine(LineType Type, string Text);
```

### 3.7 TerminalGuiRenderer

> 注意：TerminalGuiRenderer 不是 View 子类，没有 `App` 属性。
> 通过持有的 View 引用间接调用 `_outputView.App?.Invoke(...)`。

```csharp
public class TerminalGuiRenderer : IAgentOutputRenderer, IStatusBarRenderer,
                                    IInputDecorationRenderer, IToolResultRenderer, IDisposable
{
    private OutputView? _outputView;
    private StatusBar? _statusBar;
    private TextView? _inputArea;
    private readonly List<ToolResultEntry> _toolResults = new();
    private int _totalInputTokens, _totalOutputTokens;
    private Stopwatch? _thinkingTimer;
    private AgentState _state = AgentState.WaitingInput;

    private enum AgentState { WaitingInput, LlmStreaming, ToolExecuting }

    /// <summary>
    /// 绑定 View 引用。必须在 app.Run() 之前调用。
    /// </summary>
    public void BindViews(OutputView outputView, StatusBar statusBar, TextView inputArea)
    {
        _outputView = outputView ?? throw new ArgumentNullException(nameof(outputView));
        _statusBar = statusBar ?? throw new ArgumentNullException(nameof(statusBar));
        _inputArea = inputArea ?? throw new ArgumentNullException(nameof(inputArea));
    }

    // 通过 View 引用间接 Invoke
    private void Invoke(Action action)
    {
        Debug.Assert(_outputView is not null, "BindViews must be called before any render method");
        _outputView.App?.Invoke(action);
    }

    // --- IAgentOutputRenderer ---

    public IAsyncDisposable OnLlmCallStart()
    {
        _state = AgentState.LlmStreaming;
        Invoke(() =>
        {
            _outputView!.ShowSpinner("Thinking...");
            _inputArea!.Enabled = false;  // LLM 生成中禁用输入框
        });
        return new SpinnerDisposable(this);
    }

    public void OnThinkingStart()
    {
        Invoke(() => _outputView!.HideSpinner());
        _thinkingTimer = Stopwatch.StartNew();
    }

    public void OnThinkingDelta(string text)
    {
        Invoke(() => _outputView!.AppendThinkingDelta(text));
    }

    public void OnTextStart(bool afterThinking)
    {
        Invoke(() =>
        {
            _outputView!.HideSpinner();
            if (afterThinking && _thinkingTimer is not null)
            {
                _thinkingTimer.Stop();
                _outputView!.AppendThinkingSummary(_thinkingTimer.Elapsed);
            }
        });
    }

    public void OnTextDelta(string text)
    {
        // 使用 OutputView 的批量缓冲机制（内部处理 Invoke）
        _outputView?.AppendTextDelta(text);
    }

    public void OnResponseEnd(bool hadOutput)
    {
        // 先强制刷新缓冲区，确保最后一批文本不丢失
        _outputView?.ForceFlush();
        _state = AgentState.WaitingInput;
        Invoke(() =>
        {
            _outputView!.EndCurrentBlock();
            _inputArea!.Enabled = true;  // 恢复输入框
            _inputArea!.SetFocus();
        });
    }

    public void OnToolCallStart(string toolName, string argsJson)
    {
        _state = AgentState.ToolExecuting;
        Invoke(() => _outputView!.AppendToolPanel(toolName, argsJson));
    }

    public void OnToolCallComplete(string toolName, bool isError, string resultContent)
    {
        var entry = new ToolResultEntry(toolName, resultContent, isError);
        _toolResults.Add(entry);
        // OutputView 只追加摘要行，完整内容保留在 ToolResultEntry 中
        Invoke(() => _outputView!.AppendToolResult(toolName, isError, entry.GetStats(), entry.GetSummary()));
    }

    public void OnError(string message)
    {
        Invoke(() => _outputView!.AppendError(message));
    }

    public void OnWarning(string message)
    {
        Invoke(() => _outputView!.AppendWarning(message));
    }

    public void OnTokenUsage(int inputTokens, int outputTokens)
    {
        _totalInputTokens += inputTokens;
        _totalOutputTokens += outputTokens;
        var total = _totalInputTokens + _totalOutputTokens;
        Invoke(() => UpdateStatusBar(total));
    }

    // --- IStatusBarRenderer ---

    public void InitializeStatusBar(string modelName, string version)
    {
        Invoke(() => { /* 更新 StatusBar 的 Shortcut 项文本 */ });
    }

    public void CleanupStatusBar() { /* Terminal.Gui 自动清理 */ }

    // --- IInputDecorationRenderer ---

    public void OnInputStart()
    {
        Invoke(() =>
        {
            _inputArea!.Enabled = true;
            _inputArea!.SetFocus();
        });
    }

    public void OnInputEnd()
    {
        // TUI 模式下输入框始终可见，无需装饰线
    }

    public void OnCandidatesShow(IReadOnlyList<CandidateItem> candidates)
    {
        // TODO: 后续实现补全候选弹出面板
    }

    public void OnCandidatesHide()
    {
        // TODO: 后续实现隐藏补全候选
    }

    // --- IToolResultRenderer ---

    public void ToggleLastToolResult()
    {
        // 展开/折叠最后工具结果：将 ToolResultEntry 全文追加到 OutputView
        // 或在独立弹窗中显示
    }

    public void OnDiff(string filePath, string oldContent, string newContent) { /* 未来实现 */ }

    // --- Ctrl+C 处理 ---

    /// <summary>由 MainView 的 KeyDown handler 调用。</summary>
    public bool HandleCtrlC(CancellationTokenSource cts)
    {
        return _state switch
        {
            AgentState.LlmStreaming => Do(() => cts.Cancel()),
            AgentState.ToolExecuting => Do(() => cts.Cancel()),
            AgentState.WaitingInput => false,  // 不处理
            _ => false
        };

        static bool Do(Action action) { action(); return true; }
    }

    public void Dispose()
    {
        _outputView = null;
        _statusBar = null;
        _inputArea = null;
    }
}
```

### 3.8 SpinnerView

```csharp
/// <summary>
/// Braille 字符旋转动画 View，通过 App.AddTimeout 驱动。
/// </summary>
public class SpinnerView : View
{
    private static readonly string[] Frames = ["⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏"];
    private int _frameIndex;
    private string _text = "Thinking...";
    private object? _timerId;

    public void Start(string text)
    {
        _text = text;
        _frameIndex = 0;
        Visible = true;
        // v2 回调签名：Func<bool>（无参数）
        _timerId = App?.AddTimeout(TimeSpan.FromMilliseconds(80), () =>
        {
            _frameIndex = (_frameIndex + 1) % Frames.Length;
            SetNeedsDraw();
            return true;  // 继续计时
        });
    }

    public void Stop()
    {
        Visible = false;
        if (_timerId is not null)
            App?.RemoveTimeout(_timerId);
        _timerId = null;
    }

    protected override bool OnDrawingContent()
    {
        var frame = Frames[_frameIndex % Frames.Length];
        Move(0, 0);
        // 使用 ColorScheme 而非硬编码颜色，适配不同终端
        var attr = new Attribute(GetNormalColor().Foreground, GetNormalColor().Background);
        SetAttribute(attr);
        AddStr($"{frame} {_text}");
        return true;
    }
}
```

### 3.9 Program.cs 改造

> 注意：现有 Program.cs 有 168 行，包含 API Key 优先级逻辑、PowerShell 发现、
> Felo 可选工具注册、`RenderStartupInfo()` 欢迎面板、Ctrl+C 事件处理等。
> TUI/Plain 分支前的公共初始化代码约 115 行，需仔细组织。

```csharp
// ... 公共初始化代码（约 115 行）：
//   配置加载、API Key、PowerShell 发现、LLM 客户端创建、工具注册
//   这部分代码在 TUI 和 Plain 两个分支前执行，完全不变

// 环境检测
bool isTuiMode = !Console.IsOutputRedirected && !Console.IsInputRedirected
                 && Environment.GetEnvironmentVariable("STARAGEN_PLAIN") is null;

if (isTuiMode)
{
    // --- TUI 模式 ---
    // 禁用 Console Logger（Terminal.Gui 接管终端）
    using var loggerFactory = LoggerFactory.Create(builder =>
    {
        builder.AddConfiguration(config.GetSection("Logging"));
        // 不添加 builder.AddConsole()
        builder.AddFile(logFilePath);
    });

    var channelUi = new ChannelUserInterface();
    var renderer = new TerminalGuiRenderer();

    var agent = new AgentLoop(llmClient, toolRegistry, agentOptions, llmOptions,
        channelUi, renderer, loggerFactory.CreateLogger<AgentLoop>());

    // v2 实例化模式（静态 Application.Init/Run/Shutdown 已废弃）
    try
    {
        using var app = Application.Create().Init();
        var mainView = new MainView(agent, channelUi);
        renderer.BindViews(mainView.OutputView, mainView.AppStatusBar, mainView.InputArea);
        // 在 OutputView 中显示启动信息（替代原 SpectreRenderer.RenderStartupInfo）
        mainView.OutputView.AppendStartupInfo(agentOptions.ModelId, "v0.1.0");
        app.Run(mainView);
    }
    catch (Exception ex)
    {
        // TUI 初始化失败时 fallback 到 Plain 模式
        Console.Error.WriteLine($"TUI 初始化失败，降级到 Plain 模式: {ex.Message}");
        RunPlainMode(llmClient, toolRegistry, agentOptions, llmOptions, config, logFilePath);
    }
}
else
{
    RunPlainMode(llmClient, toolRegistry, agentOptions, llmOptions, config, logFilePath);
}

// 抽取 Plain 模式为独立方法，避免代码重复
static async Task RunPlainMode(...)
{
    using var loggerFactory = LoggerFactory.Create(builder =>
    {
        builder.AddConfiguration(config.GetSection("Logging"));
        builder.AddConsole();
        builder.AddFile(logFilePath);
    });

    var ui = new ConsoleUserInterface();
    var renderer = new PlainTextRenderer(ui);
    // Plain 模式也需要启动信息
    renderer.RenderStartupInfo(agentOptions.ModelId, "v0.1.0");
    var agent = new AgentLoop(llmClient, toolRegistry, agentOptions, llmOptions,
        ui, renderer, loggerFactory.CreateLogger<AgentLoop>());

    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
    await agent.RunAsync(cts.Token);
}
```

### 3.10 StatusBar.FormatTokens 迁移

删除 `StatusBar.cs` 前，将 `FormatTokens()` 静态方法迁移到 `StringExtensions.cs`，保持现有 StatusBarTests 可用：

```csharp
// StringExtensions.cs 中新增：
public static string FormatTokens(int totalTokens) => totalTokens switch
{
    >= 1_000_000 => $"{totalTokens / 1_000_000.0:F1}M tokens",
    >= 1_000 => $"{totalTokens / 1_000.0:F1}K tokens",
    _ => $"{totalTokens} tokens"
};
```

`StatusBarTests.cs` 改为测试 `StringExtensions.FormatTokens()`。

---

## 四、关键技术细节

### 4.1 TextDelta 批量更新防闪烁

高频 `App.Invoke()` 会导致事件队列积压和闪烁。采用与当前 SpectreRenderer 相同的策略：

1. `OnTextDelta()` 将文本追加到 `StringBuilder` 缓冲区
2. 启动 80ms 延迟定时器（与现有 SpectreRenderer 保持一致）
3. 定时器触发时：lock 仅保护 buffer 读写 → 释放 lock → `App.Invoke()` 追加到 OutputView
4. OutputView 调用 `SetNeedsDraw()` 标记脏区域（非全屏重绘）
5. **关键**：`OnResponseEnd()` 前强制 `ForceFlush()`，确保最后一批文本不丢失

### 4.2 自动滚动 + 用户回滚

- `OutputView._isAutoScroll` 标志控制滚动行为
- 默认模式：`_isAutoScroll = true`，Flush 后自动 `ScrollToBottom()`
- 用户鼠标滚轮上滚时：`_isAutoScroll = false`，显示"↓ 回到底部"提示
- 滚到底部时自动恢复 `_isAutoScroll = true`
- 用户按 End 键：恢复自动滚动
- **与 Flush 的配合**：Flush 内检查 `_isAutoScroll`，为 false 时只追加不滚动

### 4.3 Ctrl+C 中断处理

Terminal.Gui v2 默认退出键是 **Esc**（非 Ctrl+Q）。需要：
- 设置 `Application.QuitKey = Key.Q.WithCtrl` 改为 Ctrl+Q 退出
- Ctrl+C 通过 MainView.KeyDown 事件拦截，委托 `TerminalGuiRenderer.HandleCtrlC()`
- `HandleCtrlC()` 根据 `AgentState` 枚举（`WaitingInput` / `LlmStreaming` / `ToolExecuting`）决定行为：
  - `LlmStreaming` → `cts.Cancel()` 取消当前生成
  - `ToolExecuting` → `cts.Cancel()` 取消工具执行
  - `WaitingInput` → 不做任何事
- 注意：Ctrl+C 与 Terminal.Gui 默认 Copy 快捷键冲突，需将 Copy 改为 Ctrl+Shift+C

### 4.4 快捷键绑定

| 快捷键 | 功能 | 实现 |
|--------|------|------|
| Ctrl+Enter | 提交输入 | TextView.KeyDown 事件拦截 |
| Enter | 输入换行（多行） | TextView 默认行为 |
| Ctrl+Q | 退出程序 | Application.QuitKey |
| Esc | 不退出（覆盖 v2 默认） | 禁用默认 Esc 退出 |
| Ctrl+C | 中断当前生成 | MainView.KeyDown → HandleCtrlC |
| Ctrl+Shift+C | 复制文本 | 替代原 Ctrl+C 复制 |
| Ctrl+O | 展开/折叠工具结果 | Application.KeyBindings |
| Ctrl+L | 清屏 | OutputView.Clear() |
| ↑↓ | 输入历史（TODO） | 后续实现 |

### 4.5 输入框状态管理

LLM 生成过程中禁用输入框（策略 A），防止用户在 AgentLoop 不等待输入时误提交：

- `OnLlmCallStart()` → `_inputArea.Enabled = false`（灰化输入框）
- `OnResponseEnd()` / `OnInputStart()` → `_inputArea.Enabled = true` + `SetFocus()`

### 4.6 内存管理

- `OutputView._lines` 设置上限 `MaxLines = 10,000`
- 超出时移除最旧的行，调整 `_scrollOffset`
- 工具输出只追加摘要行（`GetSummary()` 的结果），完整内容保留在 `ToolResultEntry` 中
- 展开操作 `ToggleLastToolResult()` 时再追加全文或在弹窗中显示

### 4.7 降级模式检测

```csharp
bool isTuiMode = !Console.IsOutputRedirected
                 && !Console.IsInputRedirected
                 && Environment.GetEnvironmentVariable("STARAGEN_PLAIN") is null
                 && Environment.GetEnvironmentVariable("SSH_CONNECTION") is null;  // SSH 降级
```

额外安全网：`Application.Create().Init()` 包在 try-catch 中，初始化失败自动 fallback 到 Plain 模式。

### 4.8 CJK 宽字符处理

OutputView 的绘制和换行逻辑中：
- 使用 `Rune.GetColumns()` 计算显示宽度而非 `string.Length`
- 手动换行时按显示宽度截断
- `_scrollOffset` 计算基于实际渲染行数而非逻辑行数

### 4.9 测试适配

**单元测试**（AgentLoopTests.cs）：
- 7 处 `_mockUi.ReadInput(Arg.Any<string>()).Returns(...)` 改为：
  ```csharp
  _mockUi.ReadInputAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
         .Returns(Task.FromResult<string?>("input"));
  ```
- 其余 mock 不变

**集成测试**（TestUserInterface）：
- `ReadInput()` → `ReadInputAsync()`，从 `Queue<string>` 异步读取
- `FakeOutputRenderer` 不变（IAgentOutputRenderer 签名未改）
- 涉及文件：`AgentLoopMultiTurnTests.cs`、`AgentLoopToolExecutionTests.cs`、`AgentLoopEdgeCaseTests.cs`

**StatusBarTests.cs**：
- 改为测试 `StringExtensions.FormatTokens()`（方法签名不变，仅类名更换）

---

## 五、NuGet 依赖变更

| 操作 | 包 | 版本 | 项目 |
|------|-----|------|------|
| 添加 | `Terminal.Gui` | 2.0.0-beta.1（正式发布后升级） | StarAgent |
| 移除 | `Spectre.Console` | 0.54.0 | StarAgent, StarAgent.PocTests |

---

## 六、目标 UI

```
┌─ StarAgent ──────────────────────────────────────────┐
│                                                      │
│  You > 帮我分析 src/Program.cs                       │
│                                                      │
│  ─── 思考 1.2s ─────────────────────────────────     │
│                                                      │
│  ╭─ read_file ─────────────────────────────────╮     │
│  │ {"path": "src/Program.cs"}                  │     │
│  ╰─────────────────────────────────────────────╯     │
│  ✓ read_file done. (128 lines, 3.2KB)               │
│  │ using System.Text;                                │
│  │ using Microsoft.Extensions.Configuration;         │
│  │ ... (3/128 lines)                                 │
│                                                      │
│  这是一个 .NET 10 控制台应用的入口文件...            │
│                                                      │
├──────────────────────────────────────────────────────┤
│ > 帮我重构这个文件█                                  │
│                                                      │
├──────────────────────────────────────────────────────┤
│ claude-sonnet-4 │ 2.1K tokens │ v0.1.0              │
└──────────────────────────────────────────────────────┘
```

---

## 七、关键文件路径

### 需要修改的现有文件

- `src/StarAgent/AgentLoop/IUserInterface.cs` — ReadInput → ReadInputAsync + ConsoleUserInterface 适配（同文件）
- `src/StarAgent/AgentLoop/AgentLoop.cs:64` — `_ui.ReadInput()` → `await _ui.ReadInputAsync()`
- `src/StarAgent/AgentLoop/StringExtensions.cs` — 新增 `FormatTokens()` 从 StatusBar.cs 迁移
- `src/StarAgent/Program.cs` — 环境检测 + TUI/Plain 分支 + 启动信息
- `src/StarAgent/StarAgent.csproj` — 添加 Terminal.Gui，移除 Spectre.Console
- `tests/StarAgent.Tests/AgentLoop/AgentLoopTests.cs` — 7 处 ReadInput mock → ReadInputAsync
- `tests/StarAgent.Tests/AgentLoop/StatusBarTests.cs` — 改为测试 StringExtensions.FormatTokens
- `tests/StarAgent.IntegrationTests/Fixtures/TestUserInterface.cs` — 适配异步
- `tests/StarAgent.PocTests/StarAgent.PocTests.csproj` — 移除 Spectre.Console 引用

### 无需修改的文件

- `src/StarAgent/AgentLoop/PlainTextRenderer.cs` — 只使用 Write/WriteLine，不涉及 ReadInput
- `tests/StarAgent.IntegrationTests/Fixtures/FakeOutputRenderer.cs` — IAgentOutputRenderer 签名不变

### 需要删除的文件

- `src/StarAgent/AgentLoop/SpectreRenderer.cs`
- `src/StarAgent/AgentLoop/StatusBar.cs`（FormatTokens 已迁移到 StringExtensions）
- `src/StarAgent/AgentLoop/ConsoleSpinner.cs`

### 需要新建的文件

- `src/StarAgent/TUI/MainView.cs`
- `src/StarAgent/TUI/OutputView.cs`
- `src/StarAgent/TUI/TerminalGuiRenderer.cs`
- `src/StarAgent/TUI/ChannelUserInterface.cs`
- `src/StarAgent/TUI/SpinnerView.cs`
- `src/StarAgent/TUI/OutputLine.cs`

### 可复用的现有代码

- `ToolResultEntry.cs` — 工具结果缓存和摘要，TerminalGuiRenderer 直接复用
- `CandidateItem.cs` — 补全候选项模型，后续输入增强时复用
- `StringExtensions.cs` — Truncate + FormatTokens 方法，TerminalGuiRenderer 复用
- `ConversationHistory.cs` — 零改动
- `ILlmClient` / `AnthropicLlmClient` — 零改动
- `ToolRegistry` / `ITool` — 零改动

---

## 八、验证方案

### 8.1 构建验证

```bash
dotnet build
```

### 8.2 单元测试

```bash
dotnet test tests/StarAgent.Tests
```

验证点：
- AgentLoop 使用 mock 的 `ReadInputAsync` 正常运行
- 渲染事件调用序列不变
- StatusBarTests（迁移到 StringExtensions 后）通过

### 8.3 集成测试

```bash
dotnet test tests/StarAgent.IntegrationTests
```

验证点：
- FakeLlmClient + TestUserInterface + FakeOutputRenderer 端到端流程正常
- 多轮对话历史维护正确

### 8.4 手动验证

```bash
dotnet run --project src/StarAgent
```

验证点：
- Terminal.Gui 窗口正常显示三段式布局
- 多行输入框能接受输入并通过 Ctrl+Enter 提交
- LLM 流式输出逐步显示在输出区，无闪烁
- 用户回滚时新内容不强制跳回底部
- 工具调用面板正确显示（仅摘要行）
- 状态栏实时更新 token 统计
- Ctrl+C 能中断当前生成
- Ctrl+Q 能退出程序
- LLM 生成中输入框灰化禁用

### 8.5 降级验证

```bash
# 管道模式自动降级
echo "hello" | dotnet run --project src/StarAgent

# 环境变量强制 Plain 模式
STARAGEN_PLAIN=1 dotnet run --project src/StarAgent

# SSH 环境自动降级
SSH_CONNECTION=x dotnet run --project src/StarAgent
```

---

## 九、风险与缓解

| 风险 | 缓解 |
|------|------|
| Terminal.Gui v2 Beta 不稳定 | 目标 3/31 正式发布；开发期间锁定 beta 版本 |
| 高频 TextDelta 闪烁 | 自定义 OutputView + 80ms 批量更新 + SetNeedsDraw |
| SyncContext 死锁 | AgentLoop 在后台线程 + ConfigureAwait(false)，lock 范围缩小到仅 buffer |
| 终端兼容性差异 | Terminal.Gui v2 纯 ANSI 驱动；SSH 场景自动降级；Init 失败 try-catch fallback |
| 测试回归 | IAgentOutputRenderer 签名不变；AgentLoopTests 7 处 mock 需改但模式一致 |
| 后台 Task 异常丢失 | Task.Run 中捕获所有 Exception 并 Invoke 到 UI 显示 |
| BindViews 时序错误 | Debug.Assert + ArgumentNullException 保护；调用顺序在 Program.cs 中注释说明 |
| Channel 关闭后异常 | ReadInputAsync 同时捕获 OperationCanceledException 和 ChannelClosedException |
| OutputView 内存无限增长 | MaxLines = 10,000 上限 + 工具输出只追加摘要 |

---

## 十、后续迭代 TODO

以下项目不阻塞首次迁移，但应在后续版本中完善：

- [ ] 输入历史 ↑↓ 键：内存存储 `List<string>`，最大 100 条，持久化到 `%APPDATA%/StarAgent/history.txt`
- [ ] 补全候选 `OnCandidatesShow/Hide` 实际实现（弹出面板）
- [ ] 自适应刷新间隔：首次 80ms，`OnDrawingContent` 耗时超 20ms 时自动调整到 120ms
- [ ] 虚拟滚动：超过 10,000 行时序列化到临时文件，用户上滚到边界时按需加载
- [ ] 颜色主题系统：为 OutputView 定义自定义 `ColorScheme`（UserMessage / AssistantText / Thinking / Error），适配 8/16/TrueColor 终端
- [ ] Diff 视图：`OnDiff()` 实现侧边栏或弹窗对比显示
- [ ] 空输入微反馈：空 Enter 时输入框短暂变色提示
