using StarAgent.Tools;

namespace StarAgent.Tests.Tools;

public class ReadFileToolTests : IDisposable
{
    private readonly ReadFileTool _tool = new();
    private readonly string _tempDir;

    public ReadFileToolTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"StarAgent_ReadTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private string CreateTempFile(string content, string fileName = "test.txt")
    {
        var path = Path.Combine(_tempDir, fileName);
        File.WriteAllText(path, content);
        return path;
    }

    private static Dictionary<string, object?> Args(string path, int? offset = null, int? limit = null)
    {
        var args = new Dictionary<string, object?> { ["path"] = path };
        if (offset is not null) args["offset"] = offset;
        if (limit is not null) args["limit"] = limit;
        return args;
    }

    [Fact]
    public async Task Should_Read_Existing_File()
    {
        var path = CreateTempFile("hello world");
        var result = await _tool.ExecuteAsync(Args(path));

        Assert.False(result.IsError);
        Assert.Contains("hello world", result.Content);
    }

    [Fact]
    public async Task Should_Return_Error_For_Missing_File()
    {
        var result = await _tool.ExecuteAsync(Args(Path.Combine(_tempDir, "nonexistent.txt")));

        Assert.True(result.IsError);
        Assert.Contains("not found", result.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Should_Support_Offset_And_Limit()
    {
        var lines = string.Join("\n", Enumerable.Range(1, 10).Select(i => $"line{i}"));
        var path = CreateTempFile(lines);

        var result = await _tool.ExecuteAsync(Args(path, offset: 3, limit: 2));

        Assert.False(result.IsError);
        Assert.Contains("line3", result.Content);
        Assert.Contains("line4", result.Content);
        Assert.DoesNotContain("line2", result.Content);
        Assert.DoesNotContain("line5", result.Content);
    }

    [Fact]
    public async Task Should_Show_Line_Numbers()
    {
        var path = CreateTempFile("first\nsecond\nthird");
        var result = await _tool.ExecuteAsync(Args(path));

        Assert.False(result.IsError);
        // Line numbers should be present (tab-separated format)
        Assert.Contains("1\t", result.Content);
        Assert.Contains("2\t", result.Content);
        Assert.Contains("3\t", result.Content);
    }

    [Fact]
    public async Task Should_Return_Error_For_Directory()
    {
        var result = await _tool.ExecuteAsync(Args(_tempDir));

        Assert.True(result.IsError);
        Assert.Contains("directory", result.Content, StringComparison.OrdinalIgnoreCase);
    }
}
