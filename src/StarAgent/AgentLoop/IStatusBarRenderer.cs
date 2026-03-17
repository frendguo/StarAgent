namespace StarAgent.AgentLoop;

/// <summary>
/// 固定状态栏渲染接口。
/// 实现者负责在终端底部维护一行常驻状态信息。
/// </summary>
public interface IStatusBarRenderer
{
    /// <summary>初始化状态栏（设置滚动区域等）。</summary>
    void InitializeStatusBar(string modelName, string version);

    /// <summary>清理状态栏（恢复滚动区域）。</summary>
    void CleanupStatusBar();
}
