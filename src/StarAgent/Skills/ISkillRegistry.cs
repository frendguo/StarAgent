namespace StarAgent.Skills;

public interface ISkillRegistry
{
    /// <summary>扫描指定目录，加载所有 SKILL.md 的元数据</summary>
    void ScanDirectory(string directory, SkillSource source);

    /// <summary>注册内嵌 Skill</summary>
    void RegisterBuiltIn(string name, string description, string body);

    /// <summary>获取所有已注册 Skill 的元数据</summary>
    IReadOnlyList<SkillMetadata> GetAll();

    /// <summary>按名称查找</summary>
    SkillMetadata? FindByName(string name);

    /// <summary>
    /// 按需加载完整内容（Markdown body）。
    /// 文件系统 Skill 从 FilePath 读取，内嵌 Skill 从 RawContent 返回。
    /// </summary>
    string? LoadBody(string name);
}
