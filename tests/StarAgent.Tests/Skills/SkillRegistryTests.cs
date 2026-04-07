using Microsoft.Extensions.Logging.Abstractions;
using StarAgent.Skills;

namespace StarAgent.Tests.Skills;

public class SkillRegistryTests : IDisposable
{
    private readonly SkillParser _parser = new();
    private readonly SkillRegistry _registry;
    private readonly string _tempDir;

    public SkillRegistryTests()
    {
        _registry = new SkillRegistry(_parser, NullLogger<SkillRegistry>.Instance);
        _tempDir = Path.Combine(Path.GetTempPath(), "StarAgentTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    private void CreateSkillFile(string skillName, string content, string? baseDir = null)
    {
        var dir = Path.Combine(baseDir ?? _tempDir, skillName);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "SKILL.md"), content);
    }

    [Fact]
    public void ScanDirectory_MultipleSkills_AllRegistered()
    {
        CreateSkillFile("review", "---\nname: review\ndescription: Code review\n---\nReview body");
        CreateSkillFile("explain", "---\nname: explain\ndescription: Explain code\n---\nExplain body");

        _registry.ScanDirectory(_tempDir, SkillSource.Project);

        var all = _registry.GetAll();
        Assert.Equal(2, all.Count);
        Assert.NotNull(_registry.FindByName("review"));
        Assert.NotNull(_registry.FindByName("explain"));
    }

    [Fact]
    public void ScanDirectory_DirectoryNotExists_SilentReturn()
    {
        _registry.ScanDirectory(Path.Combine(_tempDir, "nonexistent"), SkillSource.User);

        Assert.Empty(_registry.GetAll());
    }

    [Fact]
    public void ScanDirectory_PriorityOverride_ProjectOverridesUser()
    {
        var userDir = Path.Combine(_tempDir, "user");
        var projectDir = Path.Combine(_tempDir, "project");
        Directory.CreateDirectory(userDir);
        Directory.CreateDirectory(projectDir);

        CreateSkillFile("review", "---\nname: review\ndescription: User review\n---\nUser body", userDir);
        CreateSkillFile("review", "---\nname: review\ndescription: Project review\n---\nProject body", projectDir);

        // 不管扫描顺序如何，Project 总是优先
        _registry.ScanDirectory(projectDir, SkillSource.Project);
        _registry.ScanDirectory(userDir, SkillSource.User);

        var skill = _registry.FindByName("review");
        Assert.NotNull(skill);
        Assert.Equal("Project review", skill.Description);
        Assert.Equal(SkillSource.Project, skill.Source);
    }

    [Fact]
    public void ScanDirectory_PriorityOverride_ReverseOrder()
    {
        var userDir = Path.Combine(_tempDir, "user");
        var projectDir = Path.Combine(_tempDir, "project");
        Directory.CreateDirectory(userDir);
        Directory.CreateDirectory(projectDir);

        CreateSkillFile("review", "---\nname: review\ndescription: User review\n---\nUser body", userDir);
        CreateSkillFile("review", "---\nname: review\ndescription: Project review\n---\nProject body", projectDir);

        // 先扫描 User，再扫描 Project → Project 应覆盖 User
        _registry.ScanDirectory(userDir, SkillSource.User);
        _registry.ScanDirectory(projectDir, SkillSource.Project);

        var skill = _registry.FindByName("review");
        Assert.NotNull(skill);
        Assert.Equal("Project review", skill.Description);
        Assert.Equal(SkillSource.Project, skill.Source);
    }

    [Fact]
    public void FindByName_CaseInsensitive()
    {
        CreateSkillFile("Review", "---\nname: Review\ndescription: Code review\n---\nBody");

        _registry.ScanDirectory(_tempDir, SkillSource.User);

        Assert.NotNull(_registry.FindByName("review"));
        Assert.NotNull(_registry.FindByName("REVIEW"));
        Assert.NotNull(_registry.FindByName("Review"));
    }

    [Fact]
    public void RegisterBuiltIn_NormalRegistration()
    {
        _registry.RegisterBuiltIn("help", "Show help", "Help content");

        var skill = _registry.FindByName("help");
        Assert.NotNull(skill);
        Assert.Equal("help", skill.Name);
        Assert.Equal("Show help", skill.Description);
        Assert.Equal(SkillSource.BuiltIn, skill.Source);
    }

    [Fact]
    public void RegisterBuiltIn_LoadBody_ReturnsRawContent()
    {
        _registry.RegisterBuiltIn("help", "Show help", "Help content body");

        var body = _registry.LoadBody("help");
        Assert.Equal("Help content body", body);
    }

    [Fact]
    public void LoadBody_FileSkill_ReturnsBody()
    {
        CreateSkillFile("review", "---\nname: review\ndescription: Review\n---\nThis is the body");

        _registry.ScanDirectory(_tempDir, SkillSource.User);

        var body = _registry.LoadBody("review");
        Assert.Equal("This is the body", body);
    }

    [Fact]
    public void LoadBody_NotFound_ReturnsNull()
    {
        Assert.Null(_registry.LoadBody("nonexistent"));
    }

    [Fact]
    public void ScanDirectory_ParseFailure_SkipsAndContinues()
    {
        CreateSkillFile("good", "---\nname: good\ndescription: Good skill\n---\nBody");
        // Bad skill: missing required fields
        CreateSkillFile("bad", "No frontmatter here");

        _registry.ScanDirectory(_tempDir, SkillSource.User);

        Assert.Single(_registry.GetAll());
        Assert.NotNull(_registry.FindByName("good"));
        Assert.Null(_registry.FindByName("bad"));
    }

    [Fact]
    public void LoadBody_FileDeleted_ReturnsNull()
    {
        CreateSkillFile("review", "---\nname: review\ndescription: Review\n---\nBody");
        _registry.ScanDirectory(_tempDir, SkillSource.User);

        // 删除文件
        File.Delete(Path.Combine(_tempDir, "review", "SKILL.md"));

        var body = _registry.LoadBody("review");
        Assert.Null(body);
    }
}
