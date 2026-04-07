namespace StarAgent.Skills;

public interface ISkillParser
{
    /// <summary>
    /// 从 SKILL.md 内容中解析 YAML frontmatter 和 Markdown body。
    /// </summary>
    ParsedSkillFile Parse(string content);

    /// <summary>
    /// 仅解析 frontmatter（用于启动阶段的元数据扫描，避免读取完整文件）。
    /// </summary>
    ParsedSkillFile ParseFrontmatterOnly(StreamReader reader);
}
