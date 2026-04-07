namespace StarAgent.Skills;

public class SkillsOptions
{
    public bool Enabled { get; set; } = true;
    public string ProjectSkillsPath { get; set; } = ".starag/skills";
    public int ShellTimeout { get; set; } = 10;
    public int MaxSystemPromptSkills { get; set; } = 20;
    public int MaxDescriptionLength { get; set; } = 256;
}
