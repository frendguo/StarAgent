using StarAgent.Skills;

namespace StarAgent.Tests.Skills;

public class SkillsOptionsTests
{
    [Fact]
    public void DefaultValues_AreCorrect()
    {
        var options = new SkillsOptions();

        Assert.True(options.Enabled);
        Assert.Equal(".starag/skills", options.ProjectSkillsPath);
        Assert.Equal(10, options.ShellTimeout);
        Assert.Equal(20, options.MaxSystemPromptSkills);
        Assert.Equal(256, options.MaxDescriptionLength);
    }
}
