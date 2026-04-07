using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarAgent.AgentLoop;
using StarAgent.Skills;

namespace StarAgent.Tests.Skills;

public class ActivateSkillToolTests
{
    private readonly ISkillRegistry _mockRegistry = Substitute.For<ISkillRegistry>();
    private readonly ISkillRenderer _mockRenderer = Substitute.For<ISkillRenderer>();
    private readonly IAgentOutputRenderer _mockOutputRenderer = Substitute.For<IAgentOutputRenderer>();
    private readonly ActivateSkillTool _tool;

    public ActivateSkillToolTests()
    {
        _tool = new ActivateSkillTool(_mockRegistry, _mockRenderer, _mockOutputRenderer,
            NullLogger<ActivateSkillTool>.Instance);
    }

    [Fact]
    public void Name_IsActivateSkill()
    {
        Assert.Equal("activate_skill", _tool.Name);
    }

    [Fact]
    public void ParameterSchema_IsValid()
    {
        Assert.Equal("object", _tool.ParameterSchema.GetProperty("type").GetString());
        Assert.True(_tool.ParameterSchema.GetProperty("properties").TryGetProperty("name", out _));
    }

    [Fact]
    public async Task Execute_NormalActivation_ReturnsContent()
    {
        var skill = new SkillMetadata
        {
            Name = "review",
            Description = "Code review",
            Source = SkillSource.User
        };
        _mockRegistry.FindByName("review").Returns(skill);
        _mockRegistry.LoadBody("review").Returns("Review steps here");
        _mockRenderer.RenderAsync("Review steps here", Arg.Any<string[]>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns("Review steps here");

        var result = await _tool.ExecuteAsync(new Dictionary<string, object?> { ["name"] = "review" });

        Assert.False(result.IsError);
        Assert.Contains("Review steps here", result.Content);
        _mockOutputRenderer.Received().OnSkillActivated("review", SkillTrigger.Agent);
    }

    [Fact]
    public async Task Execute_SkillNotFound_ReturnsError()
    {
        _mockRegistry.FindByName("missing").Returns((SkillMetadata?)null);

        var result = await _tool.ExecuteAsync(new Dictionary<string, object?> { ["name"] = "missing" });

        Assert.True(result.IsError);
        Assert.Contains("not found", result.Content);
    }

    [Fact]
    public async Task Execute_DisableModelInvocation_ReturnsError()
    {
        var skill = new SkillMetadata
        {
            Name = "deploy",
            Description = "Deploy",
            Source = SkillSource.User,
            DisableModelInvocation = true
        };
        _mockRegistry.FindByName("deploy").Returns(skill);

        var result = await _tool.ExecuteAsync(new Dictionary<string, object?> { ["name"] = "deploy" });

        Assert.True(result.IsError);
        Assert.Contains("user-only", result.Content);
    }

    [Fact]
    public async Task Execute_WithArguments_PassesToRenderer()
    {
        var skill = new SkillMetadata
        {
            Name = "review",
            Description = "Review",
            Source = SkillSource.User
        };
        _mockRegistry.FindByName("review").Returns(skill);
        _mockRegistry.LoadBody("review").Returns("Review $ARGUMENTS");
        _mockRenderer.RenderAsync("Review $ARGUMENTS", Arg.Is<string[]>(a => a.Length == 2 && a[0] == "src/" && a[1] == "test/"), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns("Review src/ test/");

        var result = await _tool.ExecuteAsync(new Dictionary<string, object?>
        {
            ["name"] = "review",
            ["arguments"] = "src/ test/"
        });

        Assert.False(result.IsError);
        Assert.Contains("Review src/ test/", result.Content);
    }

    [Fact]
    public async Task Execute_MissingName_ReturnsError()
    {
        var result = await _tool.ExecuteAsync(new Dictionary<string, object?> { ["name"] = null });

        Assert.True(result.IsError);
        Assert.Contains("required", result.Content);
    }

    [Fact]
    public async Task Execute_LoadBodyFailed_ReturnsError()
    {
        var skill = new SkillMetadata
        {
            Name = "broken",
            Description = "Broken",
            Source = SkillSource.User
        };
        _mockRegistry.FindByName("broken").Returns(skill);
        _mockRegistry.LoadBody("broken").Returns((string?)null);

        var result = await _tool.ExecuteAsync(new Dictionary<string, object?> { ["name"] = "broken" });

        Assert.True(result.IsError);
        Assert.Contains("Failed to load", result.Content);
    }
}
