namespace StarAgent.Skills;

public interface ISkillRenderer
{
    /// <summary>
    /// 渲染 Skill 内容：
    /// 1. 替换 $ARGUMENTS 系列占位符
    /// 2. 执行 !`command` Shell 预处理
    /// </summary>
    Task<string> RenderAsync(string body, string[] arguments, CancellationToken ct = default);

    /// <summary>
    /// 渲染 Skill 内容，带 Shell 类型检查。
    /// </summary>
    Task<string> RenderAsync(string body, string[] arguments, string? shell, CancellationToken ct = default)
    {
        return RenderAsync(body, arguments, ct);
    }
}
