using System.Diagnostics;
using System.Threading.Channels;
using StarAgent.AgentLoop;

namespace StarAgent.TUI;

/// <summary>
/// 基于 Channel 的 IUserInterface 实现，用于 Terminal.Gui TUI 模式。
/// UI 线程通过 SubmitInput() 写入，AgentLoop 线程通过 ReadInputAsync() 读取。
/// </summary>
internal sealed class ChannelUserInterface : IUserInterface
{
    private readonly Channel<string> _channel = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    private int _completed;

    /// <summary>
    /// 从 UI 线程提交用户输入。
    /// </summary>
    public void SubmitInput(string input)
    {
        Debug.Assert(_completed == 0, "SubmitInput called after Complete()");
        _channel.Writer.TryWrite(input);
    }

    /// <summary>
    /// 标记输入流结束（程序退出时调用）。
    /// </summary>
    public void Complete()
    {
        if (Interlocked.Exchange(ref _completed, 1) == 0)
        {
            _channel.Writer.TryComplete();
        }
    }

    public async Task<string?> ReadInputAsync(string prompt = "> ", CancellationToken ct = default)
    {
        try
        {
            return await _channel.Reader.ReadAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (ChannelClosedException)
        {
            return null;
        }
    }

    public void Write(string message)
    {
        Debug.Assert(false, "ChannelUserInterface.Write should not be called directly; use renderer instead.");
    }

    public void WriteLine(string message)
    {
        Debug.Assert(false, "ChannelUserInterface.WriteLine should not be called directly; use renderer instead.");
    }
}
