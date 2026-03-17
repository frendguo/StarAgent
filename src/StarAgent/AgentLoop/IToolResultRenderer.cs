namespace StarAgent.AgentLoop;

/// <summary>
/// 工具结果展开/折叠渲染接口。
/// 实现者负责管理工具结果的展开/折叠状态和 Diff 视图。
/// </summary>
public interface IToolResultRenderer
{
    /// <summary>切换最近一个工具结果的展开/折叠状态。</summary>
    void ToggleLastToolResult();

    /// <summary>渲染 Diff 视图。</summary>
    void OnDiff(string filePath, string oldContent, string newContent);
}
