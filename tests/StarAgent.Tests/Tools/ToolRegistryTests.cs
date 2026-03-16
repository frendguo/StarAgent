using System.Text.Json;
using NSubstitute;
using StarAgent.Tools;

namespace StarAgent.Tests.Tools;

public class ToolRegistryTests
{
    private readonly ToolRegistry _registry = new();

    private static ITool CreateMockTool(string name)
    {
        var tool = Substitute.For<ITool>();
        tool.Name.Returns(name);
        tool.Description.Returns($"Description for {name}");
        tool.ParameterSchema.Returns(JsonDocument.Parse("{}").RootElement.Clone());
        return tool;
    }

    [Fact]
    public void Should_Register_And_Retrieve_Tool()
    {
        var tool = CreateMockTool("test_tool");
        _registry.Register(tool);

        var found = _registry.GetTool("test_tool");

        Assert.NotNull(found);
        Assert.Equal("test_tool", found.Name);
    }

    [Fact]
    public async Task Should_Return_Error_For_Unknown_Tool()
    {
        var result = await _registry.ExecuteAsync("unknown_tool", new Dictionary<string, object?>());

        Assert.True(result.IsError);
        Assert.Contains("not found", result.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Should_Generate_AITool_Definitions()
    {
        _registry.Register(CreateMockTool("tool_a"));
        _registry.Register(CreateMockTool("tool_b"));

        var aiTools = _registry.GetAITools();

        Assert.Equal(2, aiTools.Count);
    }

    [Fact]
    public void Should_Throw_On_Duplicate_Registration()
    {
        var tool1 = CreateMockTool("dup_tool");
        var tool2 = CreateMockTool("dup_tool");

        _registry.Register(tool1);
        Assert.Throws<InvalidOperationException>(() => _registry.Register(tool2));
    }
}
