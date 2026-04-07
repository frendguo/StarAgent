namespace StarAgent.Skills;

/// <summary>
/// ISkillParser 的返回类型，将 frontmatter 映射为强类型。
/// 不含 Source / FilePath 等运行时上下文字段。
/// </summary>
public record ParsedSkillFile
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool DisableModelInvocation { get; init; }
    public bool UserInvocable { get; init; } = true;
    public string? ArgumentHint { get; init; }
    public string? Shell { get; init; }
    public string? Version { get; init; }
    public IReadOnlyDictionary<string, string>? ExtraFields { get; init; }

    /// <summary>YAML frontmatter 之后的 Markdown 原始内容</summary>
    public required string Body { get; init; }
}
