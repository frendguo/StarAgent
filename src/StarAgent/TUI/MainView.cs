using Terminal.Gui.App;
using Terminal.Gui.Configuration;
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using TgAttribute = Terminal.Gui.Drawing.Attribute;

namespace StarAgent.TUI;

/// <summary>
/// TUI 主窗口。布局（自上而下）：
///   OutputView  — 输出区域（填充剩余空间）
///   ──────────  — 上分隔线
///   ❯ [input]   — 提示符 + 单行输入
///   ──────────  — 下分隔线
///   status bar  — 状态栏
/// </summary>
internal sealed class MainView : Window, IDisposable
{
    private readonly OutputView _outputView;
    private readonly TextField _inputField;
    private readonly Bar _statusBar;
    private readonly Shortcut _statusShortcut;
    private Task? _agentTask;

    public OutputView OutputArea => _outputView;

    private const string TransparentSchemeName = "StarAgent.Transparent";

    public MainView()
    {
        Title = "StarAgent";

        // 注册透明背景 Scheme：前景用 Color.None（跟随终端默认），背景用 Color.None（终端原生背景透过）
        SchemeManager.AddScheme(TransparentSchemeName, new Scheme
        {
            Normal = new TgAttribute(Color.None, Color.None),
            Focus = new TgAttribute(Color.None, Color.None),
            Editable = new TgAttribute(Color.None, Color.None),
            HotNormal = new TgAttribute(Color.None, Color.None),
            HotFocus = new TgAttribute(Color.None, Color.None),
            Disabled = new TgAttribute(Theme.Dim, Color.None),
        });

        // 输出区（填满上方，留 4 行给底部）
        _outputView = new OutputView
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(4)
        };

        // 上分隔线
        var topLine = new Line
        {
            X = 0,
            Y = Pos.AnchorEnd(4),
            Width = Dim.Fill(),
            Height = 1,
            Orientation = Orientation.Horizontal
        };

        // 提示符
        var prompt = new Label
        {
            X = 0,
            Y = Pos.AnchorEnd(3),
            Width = 2,
            Height = 1,
            Text = "❯ ",
            SchemeName = TransparentSchemeName
        };

        // 单行输入框（紧跟提示符，无背景色）
        _inputField = new TextField
        {
            X = 2,
            Y = Pos.AnchorEnd(3),
            Width = Dim.Fill(),
            Height = 1,
            CanFocus = true,
            TabStop = TabBehavior.TabStop,
            SchemeName = TransparentSchemeName
        };

        // 下分隔线
        var bottomLine = new Line
        {
            X = 0,
            Y = Pos.AnchorEnd(2),
            Width = Dim.Fill(),
            Height = 1,
            Orientation = Orientation.Horizontal
        };

        // 状态栏
        _statusShortcut = new Shortcut
        {
            Title = "StarAgent",
            Key = Key.Empty
        };
        _statusBar = new Bar
        {
            Y = Pos.AnchorEnd(1),
            Width = Dim.Fill(),
            Orientation = Orientation.Horizontal
        };
        _statusBar.Add(_statusShortcut);
        _statusBar.Add(new Shortcut { Title = "Ctrl+Q Quit", Key = Key.Empty });

        Add(_outputView, topLine, prompt, _inputField, bottomLine, _statusBar);

        _inputField.KeyDown += OnInputKeyDown;
        Initialized += OnLoaded;
    }

    private void OnInputKeyDown(object? sender, Key e)
    {
        if (e == Key.Enter)
        {
            e.Handled = true;
            SubmitInput();
        }
    }

    private void SubmitInput()
    {
        var text = _inputField.Text?.Trim();
        if (string.IsNullOrEmpty(text)) return;

        _inputField.Text = "";
        _outputView.AppendUserMessage(text);
        _inputSubmitHandler?.Invoke(text);
    }

    private Action<string>? _inputSubmitHandler;

    public void SetInputSubmitHandler(Action<string> handler)
        => _inputSubmitHandler = handler;

    public void UpdateStatusBar(string text)
        => App?.Invoke(() => _statusShortcut.Title = text);

    public void SetInputEnabled(bool enabled)
    {
        App?.Invoke(() =>
        {
            _inputField.Enabled = enabled;
            if (enabled) _inputField.SetFocus();
        });
    }

    public void StartAgentLoop(Func<CancellationToken, Task> agentRunner, CancellationToken ct)
    {
        _agentTask = Task.Run(async () =>
        {
            try
            {
                await agentRunner(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                App?.Invoke(() => _outputView.AppendError($"Agent loop crashed: {ex.Message}"));
            }
            finally
            {
                App?.Invoke(() => App?.RequestStop());
            }
        }, ct);
    }

    private void OnLoaded(object? sender, EventArgs e)
        => _inputField.SetFocus();

    public new void Dispose()
    {
        if (_agentTask is { IsCompleted: false })
        {
            try { _agentTask.Wait(TimeSpan.FromSeconds(3)); }
            catch { /* 超时忽略 */ }
        }
        base.Dispose();
    }
}
