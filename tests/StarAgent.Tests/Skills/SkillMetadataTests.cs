using StarAgent.Skills;

namespace StarAgent.Tests.Skills;

public class SkillMetadataTests
{
    [Fact]
    public void SkillMetadata_DefaultValues_AreCorrect()
    {
        var metadata = new SkillMetadata
        {
            Name = "test",
            Description = "test skill",
            Source = SkillSource.BuiltIn
        };

        Assert.True(metadata.UserInvocable);
        Assert.False(metadata.DisableModelInvocation);
        Assert.Null(metadata.ArgumentHint);
        Assert.Null(metadata.Shell);
        Assert.Null(metadata.Version);
        Assert.Null(metadata.FilePath);
        Assert.Null(metadata.RawContent);
        Assert.Null(metadata.ExtraFields);
    }

    [Fact]
    public void ParsedSkillFile_DefaultValues_AreCorrect()
    {
        var parsed = new ParsedSkillFile
        {
            Name = "test",
            Description = "test skill",
            Body = ""
        };

        Assert.True(parsed.UserInvocable);
        Assert.False(parsed.DisableModelInvocation);
        Assert.Null(parsed.ArgumentHint);
        Assert.Null(parsed.Shell);
        Assert.Null(parsed.Version);
        Assert.Null(parsed.ExtraFields);
    }

    [Theory]
    [InlineData(SkillSource.BuiltIn, 0)]
    [InlineData(SkillSource.User, 1)]
    [InlineData(SkillSource.Project, 2)]
    public void SkillSource_Values_MatchPriority(SkillSource source, int expected)
    {
        Assert.Equal(expected, (int)source);
    }

    [Fact]
    public void SkillSource_ProjectHasHighestPriority()
    {
        Assert.True(SkillSource.Project > SkillSource.User);
        Assert.True(SkillSource.User > SkillSource.BuiltIn);
    }
}
