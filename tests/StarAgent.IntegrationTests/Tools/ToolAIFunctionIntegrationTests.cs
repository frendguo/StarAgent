using Microsoft.Extensions.AI;
using StarAgent.IntegrationTests.Fixtures;
using StarAgent.Tools;

namespace StarAgent.IntegrationTests.Tools;

public class ToolAIFunctionIntegrationTests : IDisposable
{
    private readonly TestFileHelper _files = new();

    [Fact]
    public void Should_Convert_All_Tools_To_Valid_AIFunctions()
    {
        var registry = new ToolRegistry();
        registry.Register(new ExecutePowerShellTool());
        registry.Register(new ReadFileTool());
        registry.Register(new WriteFileTool());
        registry.Register(new ListFilesTool());

        var aiTools = registry.GetAITools();

        Assert.Equal(4, aiTools.Count);

        var expectedNames = new HashSet<string> { "execute_powershell", "read_file", "write_file", "list_files" };
        foreach (var aiTool in aiTools)
        {
            var func = Assert.IsType<ToolAIFunction>(aiTool);
            Assert.True(expectedNames.Remove(func.Name), $"Unexpected tool: {func.Name}");
            Assert.False(string.IsNullOrEmpty(func.Description));
        }
        Assert.Empty(expectedNames);
    }

    [Fact]
    public async Task Should_Invoke_Tool_Through_AIFunction()
    {
        var filePath = _files.CreateFile("ai_func_test.txt", "ai function content");
        var tool = new ReadFileTool();
        var aiFunc = new ToolAIFunction(tool);

        var args = new AIFunctionArguments(new Dictionary<string, object?>
        {
            ["path"] = filePath
        });
        var result = await aiFunc.InvokeAsync(args);

        Assert.NotNull(result);
        Assert.Contains("ai function content", result.ToString());
    }

    [Fact]
    public async Task Should_Pass_Parameters_Correctly_Through_Adapter()
    {
        // 写一个 5 行的文件，然后通过 AIFunction 读取指定行
        var content = "L1\nL2\nL3\nL4\nL5";
        var filePath = _files.CreateFile("params_test.txt", content);

        var tool = new ReadFileTool();
        var aiFunc = new ToolAIFunction(tool);

        var args = new AIFunctionArguments(new Dictionary<string, object?>
        {
            ["path"] = filePath,
            ["offset"] = 2,
            ["limit"] = 2
        });
        var result = await aiFunc.InvokeAsync(args);
        var resultStr = result?.ToString() ?? "";

        // 应只包含 L2 和 L3
        Assert.Contains("L2", resultStr);
        Assert.Contains("L3", resultStr);
        Assert.DoesNotContain("L1", resultStr);
        Assert.DoesNotContain("L4", resultStr);
    }

    [Fact]
    public async Task Should_Handle_Tool_Error_Through_AIFunction()
    {
        var tool = new ReadFileTool();
        var aiFunc = new ToolAIFunction(tool);

        var args = new AIFunctionArguments(new Dictionary<string, object?>
        {
            ["path"] = _files.GetPath("does_not_exist.txt")
        });

        // 不应抛异常
        var result = await aiFunc.InvokeAsync(args);
        Assert.NotNull(result);
        Assert.Contains("not found", result.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Should_Be_Accepted_By_ChatOptions_Tools()
    {
        var registry = new ToolRegistry();
        registry.Register(new ReadFileTool());
        registry.Register(new WriteFileTool());

        var aiTools = registry.GetAITools();

        // ChatOptions.Tools 应能接受这些工具定义
        var options = new ChatOptions
        {
            Tools = aiTools
        };

        Assert.NotNull(options.Tools);
        Assert.Equal(2, options.Tools.Count);
    }

    public void Dispose() => _files.Dispose();
}
