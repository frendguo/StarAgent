namespace StarAgent.AgentLoop;

/// <summary>
/// 输入区域装饰渲染接口。
/// 实现者负责在用户输入前后渲染边框/分隔线，以及候选列表的显示隐藏。
/// </summary>
public interface IInputDecorationRenderer
{
    /// <summary>输入开始前渲染装饰（如上边框）。</summary>
    void OnInputStart();

    /// <summary>输入结束后渲染装饰（如下边框）。</summary>
    void OnInputEnd();

    /// <summary>显示候选列表。</summary>
    void OnCandidatesShow(IReadOnlyList<CandidateItem> candidates, int selectedIndex);

    /// <summary>隐藏候选列表。</summary>
    void OnCandidatesHide();
}
