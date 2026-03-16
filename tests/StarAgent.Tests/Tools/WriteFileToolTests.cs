using StarAgent.Tools;

namespace StarAgent.Tests.Tools;

public class WriteFileToolTests : IDisposable
{
    private readonly WriteFileTool _tool = new();
    private readonly string _tempDir;

    public WriteFileToolTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"StarAgent_WriteTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private static Dictionary<string, object?> Args(string path, string content)
    {
        return new Dictionary<string, object?> { ["path"] = path, ["content"] = content };
    }

    [Fact]
    public async Task Should_Write_New_File()
    {
        var path = Path.Combine(_tempDir, "new.txt");
        var result = await _tool.ExecuteAsync(Args(path, "hello world"));

        Assert.False(result.IsError);
        Assert.Equal("hello world", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Should_Overwrite_Existing_File()
    {
        var path = Path.Combine(_tempDir, "existing.txt");
        await File.WriteAllTextAsync(path, "old content");

        var result = await _tool.ExecuteAsync(Args(path, "new content"));

        Assert.False(result.IsError);
        Assert.Equal("new content", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Should_Create_Parent_Directories()
    {
        var path = Path.Combine(_tempDir, "sub", "dir", "file.txt");
        var result = await _tool.ExecuteAsync(Args(path, "nested"));

        Assert.False(result.IsError);
        Assert.True(File.Exists(path));
        Assert.Equal("nested", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Should_Report_Write_Info()
    {
        var path = Path.Combine(_tempDir, "info.txt");
        var content = "line1\nline2\nline3";
        var result = await _tool.ExecuteAsync(Args(path, content));

        Assert.False(result.IsError);
        Assert.Contains("bytes", result.Content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("lines", result.Content, StringComparison.OrdinalIgnoreCase);
    }
}
