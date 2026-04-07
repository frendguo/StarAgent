namespace StarAgent.Skills;

/// <summary>
/// Skill 来源层级。数值越大优先级越高，不依赖扫描顺序。
/// </summary>
public enum SkillSource
{
    BuiltIn = 0,
    User = 1,
    Project = 2
}

/// <summary>
/// Skill 的元数据，启动时从 YAML frontmatter 解析。
/// 常驻内存，用于列表展示和 Agent 自动匹配。
/// </summary>
public record SkillMetadata
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool DisableModelInvocation { get; init; }
    public bool UserInvocable { get; init; } = true;
    public string? ArgumentHint { get; init; }
    public string? Shell { get; init; }
    public string? Version { get; init; }
    public required SkillSource Source { get; init; }

    /// <summary>
    /// SKILL.md 文件的完整路径。对于内嵌 Skill 为 null，内容由 RawContent 提供。
    /// </summary>
    public string? FilePath { get; init; }

    /// <summary>
    /// 内嵌 Skill 的原始内容（仅 BuiltIn 类型使用）。
    /// 文件系统 Skill 此字段为 null，按需从 FilePath 加载。
    /// </summary>
    public string? RawContent { get; init; }

    /// <summary>未识别的 frontmatter 字段，供未来扩展使用。</summary>
    public IReadOnlyDictionary<string, string>? ExtraFields { get; init; }
}
