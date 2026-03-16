using StarAgent.IntegrationTests.Fixtures;
using StarAgent.Tools;

namespace StarAgent.IntegrationTests.Tools;

public class ToolRegistryIntegrationTests : IDisposable
{
    private readonly ToolRegistry _registry = new();
    private readonly TestFileHelper _files = new();

    public ToolRegistryIntegrationTests()
    {
        _registry.Register(new ExecutePowerShellTool());
        _registry.Register(new ReadFileTool());
        _registry.Register(new WriteFileTool());
        _registry.Register(new ListFilesTool());
    }

    [Fact]
    public async Task Should_Register_All_Tools_And_Execute_By_Name()
    {
        // ReadFileTool — 读取一个预创建的文件
        var filePath = _files.CreateFile("test.txt", "hello world");
        var readResult = await _registry.ExecuteAsync("read_file",
            new Dictionary<string, object?> { ["path"] = filePath });
        Assert.False(readResult.IsError);
        Assert.Contains("hello world", readResult.Content);

        // WriteFileTool — 写入一个新文件
        var newPath = _files.GetPath("new.txt");
        var writeResult = await _registry.ExecuteAsync("write_file",
            new Dictionary<string, object?> { ["path"] = newPath, ["content"] = "test content" });
        Assert.False(writeResult.IsError);
        Assert.Contains("Successfully wrote", writeResult.Content);

        // ListFilesTool — 列举目录
        var listResult = await _registry.ExecuteAsync("list_files",
            new Dictionary<string, object?> { ["path"] = _files.BasePath });
        Assert.False(listResult.IsError);
        Assert.Contains("test.txt", listResult.Content);
        Assert.Contains("new.txt", listResult.Content);

        // ExecutePowerShellTool — 执行简单命令
        var psResult = await _registry.ExecuteAsync("execute_powershell",
            new Dictionary<string, object?> { ["command"] = "Write-Output 'registry-test'" });
        Assert.False(psResult.IsError);
        Assert.Contains("registry-test", psResult.Content);
    }

    [Fact]
    public void Should_Return_All_Registered_Tools()
    {
        var allTools = _registry.GetAll();

        Assert.Equal(4, allTools.Count);
        foreach (var tool in allTools)
        {
            Assert.False(string.IsNullOrEmpty(tool.Name));
            Assert.False(string.IsNullOrEmpty(tool.Description));
        }
    }

    [Fact]
    public async Task Should_Return_Error_Result_For_Unknown_Tool()
    {
        var result = await _registry.ExecuteAsync("nonexistent_tool",
            new Dictionary<string, object?>());

        Assert.True(result.IsError);
        Assert.Contains("not found", result.Content, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose() => _files.Dispose();
}
