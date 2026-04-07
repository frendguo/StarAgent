using StarAgent.Skills;

namespace StarAgent.Tests.Skills;

public class SkillPromptBuilderTests
{
    [Fact]
    public void Build_EmptyList_ReturnsEmpty()
    {
        var result = SkillPromptBuilder.Build([]);
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void Build_NormalList_GeneratesCorrectFormat()
    {
        var skills = new List<SkillMetadata>
        {
            new() { Name = "review", Description = "Code review", Source = SkillSource.BuiltIn },
            new() { Name = "explain", Description = "Explain code", Source = SkillSource.User }
        };

        var result = SkillPromptBuilder.Build(skills);

        Assert.Contains("review: Code review", result);
        Assert.Contains("explain: Explain code", result);
        Assert.Contains("activate_skill", result);
    }

    [Fact]
    public void Build_ExceedsMaxCount_Truncated()
    {
        var skills = Enumerable.Range(0, 5)
            .Select(i => new SkillMetadata { Name = $"skill-{i}", Description = $"Desc {i}", Source = SkillSource.BuiltIn })
            .ToList();

        var result = SkillPromptBuilder.Build(skills, maxCount: 3);

        Assert.Contains("skill-0", result);
        Assert.Contains("skill-2", result);
        Assert.DoesNotContain("skill-3", result);
    }

    [Fact]
    public void Build_DisableModelInvocation_Excluded()
    {
        var skills = new List<SkillMetadata>
        {
            new() { Name = "review", Description = "Review", Source = SkillSource.BuiltIn },
            new() { Name = "deploy", Description = "Deploy", Source = SkillSource.BuiltIn, DisableModelInvocation = true }
        };

        var result = SkillPromptBuilder.Build(skills);

        Assert.Contains("review", result);
        Assert.DoesNotContain("deploy", result);
    }

    [Fact]
    public void Build_LongDescription_Truncated()
    {
        var longDesc = new string('x', 300);
        var skills = new List<SkillMetadata>
        {
            new() { Name = "test", Description = longDesc, Source = SkillSource.BuiltIn }
        };

        var result = SkillPromptBuilder.Build(skills, maxDescriptionLength: 50);

        Assert.Contains("...", result);
        Assert.DoesNotContain(longDesc, result);
    }
}
