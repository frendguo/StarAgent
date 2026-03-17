namespace StarAgent.AgentLoop;

/// <summary>
/// 候选项（用于斜杠命令补全等场景）。
/// </summary>
public record CandidateItem(
    string Label,
    string? Description = null,
    string? Group = null,
    int HighlightStart = 0,
    int HighlightLength = 0);
