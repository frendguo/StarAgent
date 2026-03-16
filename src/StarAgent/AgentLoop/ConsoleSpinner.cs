using Spectre.Console;

namespace StarAgent.AgentLoop;

/// <summary>
/// 轻量级自定义 Spinner，不依赖 Spectre.Console 的 Status/Live 组件。
/// 使用 Braille 字符动画 + ANSI 行清除实现，与流式文本输出不冲突。
/// </summary>
public sealed class ConsoleSpinner : IAsyncDisposable
{
    private static readonly string[] FrameChars = ["⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏"];
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(80);

    private readonly IAnsiConsole _console;
    private readonly Text[] _frames;
    private readonly Text _clearLine;
    private readonly Lock _writeLock = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _animationTask;
    private int _stopped; // 0 = running, 1 = stopped (for Interlocked)

    public ConsoleSpinner(IAnsiConsole console, string text)
    {
        _console = console;

        // 预构建所有帧，避免循环内分配
        _frames = FrameChars.Select(f => new Text($"\r{f} {text}")).ToArray();
        _clearLine = new Text("\r" + new string(' ', text.Length + 4) + "\r");

        _animationTask = RunAsync(_cts.Token);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var frameIndex = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                lock (_writeLock)
                {
                    if (_stopped == 0)
                    {
                        _console.Write(_frames[frameIndex % _frames.Length]);
                    }
                }
                frameIndex++;
                await Task.Delay(Interval, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // 正常取消
        }
    }

    /// <summary>
    /// 停止 Spinner 动画并清除 Spinner 行。
    /// </summary>
    public void Stop()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0) return;

        _cts.Cancel();
        lock (_writeLock)
        {
            _console.Write(_clearLine);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Stop();
        try
        {
            await _animationTask;
        }
        catch (OperationCanceledException)
        {
            // Expected
        }
        _cts.Dispose();
    }
}
