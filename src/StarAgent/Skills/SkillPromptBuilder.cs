namespace StarAgent.Skills;

public static class SkillPromptBuilder
{
    public static string Build(IReadOnlyList<SkillMetadata> skills, int maxCount = 20, int maxDescriptionLength = 256)
    {
        var eligible = skills
            .Where(s => !s.DisableModelInvocation)
            .Take(maxCount)
            .ToList();

        if (eligible.Count == 0)
            return string.Empty;

        var lines = new List<string>
        {
            "",
            "",
            "## 可用 Skills",
            "",
            "你可以通过 activate_skill 工具激活以下 Skill。",
            "仅当用户请求明确且直接匹配某个 Skill 的核心功能时才调用 activate_skill。",
            "activate_skill 返回的内容是你应该遵循的工作指令，请严格按照指令执行。",
            ""
        };

        foreach (var skill in eligible)
        {
            var desc = skill.Description;
            if (desc.Length > maxDescriptionLength)
            {
                desc = desc[..(maxDescriptionLength - 3)] + "...";
            }
            lines.Add($"- {skill.Name}: {desc}");
        }

        lines.Add("");
        lines.Add("标记为仅用户触发的 Skill 不可通过 activate_skill 调用。");

        return string.Join("\n", lines);
    }
}
