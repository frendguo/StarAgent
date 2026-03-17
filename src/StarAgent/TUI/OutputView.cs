using Terminal.Gui.ViewBase;
using Terminal.Gui.Drawing;
using Terminal.Gui.Text;
using TgAttribute = Terminal.Gui.Drawing.Attribute;

namespace StarAgent.TUI;

/// <summary>
/// 输出区域视图，显示对话内容（用户消息、助手回答、工具调用等）。
/// 支持流式追加文本、自动滚动、CJK 宽字符处理和行数上限截断。
/// </summary>
internal sealed class OutputView : View, IDisposable
{
    private const int MaxLines = 10_000;
    private const int TrimBatch = 1_000;

    private readonly List<OutputLine> _lines = new();
    private readonly Lock _bufferLock = new();
    private readonly System.Text.StringBuilder _pendingBuffer = new();
    private readonly AgentSpinnerView _spinner;
    private volatile bool _flushRequested;

    public OutputView()
    {
        Width = Dim.Fill();
        Height = Dim.Fill();
        CanFocus = true;

        _spinner = new AgentSpinnerView
        {
            X = 0,
            Y = Pos.AnchorEnd(1),
            Width = Dim.Fill(),
            Height = 1
        };
        Add(_spinner);
    }

    // ---- 公开方法 ----

    public void AppendUserMessage(string text)
    {
        AddLine(new OutputLine(LineType.UserMessage, $"> {text}"));
        AddLine(new OutputLine(LineType.Separator, ""));
    }

    public void AppendToolPanel(string toolName, string argsJson)
    {
        var display = string.IsNullOrEmpty(argsJson) ? "(no arguments)" : argsJson;
        AddLine(new OutputLine(LineType.ToolPanel, $"[{toolName}] {display}"));
    }

    public void AppendToolResult(string toolName, bool isError, string summary)
    {
        var prefix = isError ? "✗" : "✓";
        AddLine(new OutputLine(LineType.ToolResult, $"{prefix} {toolName}: {summary}"));
    }

    public void AppendThinkingDelta(string text)
    {
        lock (_bufferLock)
        {
            _pendingBuffer.Append(text);
        }
        RequestFlush();
    }

    public void AppendThinkingSummary(double elapsedSeconds)
    {
        AddLine(new OutputLine(LineType.Thinking, $"── 思考 {elapsedSeconds:F1}s ──"));
    }

    public void AppendTextDelta(string text)
    {
        lock (_bufferLock)
        {
            _pendingBuffer.Append(text);
        }
        RequestFlush();
    }

    public void AppendError(string message)
    {
        AddLine(new OutputLine(LineType.Error, $"Error: {message}"));
    }

    public void AppendWarning(string message)
    {
        AddLine(new OutputLine(LineType.Warning, $"Warning: {message}"));
    }

    public void AppendStartupInfo(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            AddLine(new OutputLine(LineType.AssistantText, line));
        }
    }

    public void ShowSpinner(string text)
    {
        App?.Invoke(() => _spinner.Start(text));
    }

    public void HideSpinner()
    {
        App?.Invoke(() => _spinner.Stop());
    }

    public void EndCurrentBlock()
    {
        ForceFlush();
        AddLine(new OutputLine(LineType.Separator, ""));
    }

    public void Clear()
    {
        lock (_bufferLock)
        {
            _lines.Clear();
            _pendingBuffer.Clear();
        }
        App?.Invoke(() => SetNeedsDraw());
    }

    /// <summary>
    /// 立即刷新缓冲区中的增量文本到行列表。
    /// </summary>
    public void ForceFlush()
    {
        FlushPendingBuffer();
    }

    // ---- 绘制 ----

    protected override bool OnDrawingContent(DrawContext? context)
    {
        var viewport = Viewport;
        var maxVisibleLines = viewport.Height;
        var normalAttr = GetAttributeForRole(VisualRole.Normal);

        int lineCount;
        lock (_bufferLock)
        {
            lineCount = _lines.Count;
        }

        var startLine = Math.Max(0, lineCount - maxVisibleLines);

        for (var row = 0; row < maxVisibleLines; row++)
        {
            var lineIndex = startLine + row;
            Move(0, row);

            if (lineIndex < lineCount)
            {
                OutputLine line;
                lock (_bufferLock)
                {
                    line = lineIndex < _lines.Count ? _lines[lineIndex] : new OutputLine(LineType.Separator, "");
                }

                var attr = GetAttributeForLineType(line.Type, normalAttr);
                SetAttribute(attr);

                var col = 0;
                foreach (var rune in line.Text.EnumerateRunes())
                {
                    var width = RuneExtensions.GetColumns(rune);
                    if (col + width > viewport.Width) break;
                    AddRune(rune);
                    col += width;
                }

                SetAttribute(normalAttr);
                for (; col < viewport.Width; col++)
                {
                    AddRune(' ');
                }
            }
            else
            {
                SetAttribute(normalAttr);
                for (var col = 0; col < viewport.Width; col++)
                {
                    AddRune(' ');
                }
            }
        }

        return true;
    }

    // ---- 内部方法 ----

    private void AddLine(OutputLine line)
    {
        lock (_bufferLock)
        {
            _lines.Add(line);
            TrimIfNeeded();
        }
        App?.Invoke(() => SetNeedsDraw());
    }

    private void TrimIfNeeded()
    {
        if (_lines.Count > MaxLines)
        {
            _lines.RemoveRange(0, TrimBatch);
        }
    }

    /// <summary>
    /// 请求在下一个 UI 帧刷新缓冲区并重绘。
    /// 多次调用会合并为一次 Invoke，避免队列堆积。
    /// </summary>
    private void RequestFlush()
    {
        if (_flushRequested) return;
        _flushRequested = true;
        App?.Invoke(() =>
        {
            _flushRequested = false;
            FlushPendingBuffer();
            SetNeedsDraw();
        });
    }

    private void FlushPendingBuffer()
    {
        lock (_bufferLock)
        {
            if (_pendingBuffer.Length == 0) return;

            var text = _pendingBuffer.ToString();
            _pendingBuffer.Clear();

            var textLines = text.Split('\n');

            if (_lines.Count > 0 && _lines[^1].Type == LineType.AssistantText)
            {
                _lines[^1] = _lines[^1] with { Text = _lines[^1].Text + textLines[0] };
                for (var i = 1; i < textLines.Length; i++)
                {
                    _lines.Add(new OutputLine(LineType.AssistantText, textLines[i]));
                }
            }
            else
            {
                foreach (var line in textLines)
                {
                    _lines.Add(new OutputLine(LineType.AssistantText, line));
                }
            }
            TrimIfNeeded();
        }
    }

    private static TgAttribute GetAttributeForLineType(LineType type, TgAttribute normal)
        => Theme.GetLineAttribute(type, normal);

    public new void Dispose()
    {
        _spinner.Dispose();
        base.Dispose();
    }
}
