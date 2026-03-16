using StarAgent.Tools;

namespace StarAgent.Tests.Tools;

public class ListFilesToolTests : IDisposable
{
    private readonly ListFilesTool _tool = new();
    private readonly string _tempDir;

    public ListFilesToolTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"StarAgent_ListTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private static Dictionary<string, object?> Args(string path, string? pattern = null, bool? recursive = null)
    {
        var args = new Dictionary<string, object?> { ["path"] = path };
        if (pattern is not null) args["pattern"] = pattern;
        if (recursive is not null) args["recursive"] = recursive;
        return args;
    }

    [Fact]
    public async Task Should_List_Directory_Contents()
    {
        File.WriteAllText(Path.Combine(_tempDir, "file1.txt"), "");
        File.WriteAllText(Path.Combine(_tempDir, "file2.cs"), "");
        Directory.CreateDirectory(Path.Combine(_tempDir, "subdir"));

        var result = await _tool.ExecuteAsync(Args(_tempDir));

        Assert.False(result.IsError);
        Assert.Contains("file1.txt", result.Content);
        Assert.Contains("file2.cs", result.Content);
        Assert.Contains("subdir", result.Content);
    }

    [Fact]
    public async Task Should_Distinguish_Files_And_Dirs()
    {
        File.WriteAllText(Path.Combine(_tempDir, "myfile.txt"), "");
        Directory.CreateDirectory(Path.Combine(_tempDir, "mydir"));

        var result = await _tool.ExecuteAsync(Args(_tempDir));

        Assert.False(result.IsError);
        Assert.Contains("[FILE]", result.Content);
        Assert.Contains("[DIR]", result.Content);
    }

    [Fact]
    public async Task Should_Support_Pattern_Filter()
    {
        File.WriteAllText(Path.Combine(_tempDir, "code.cs"), "");
        File.WriteAllText(Path.Combine(_tempDir, "data.txt"), "");
        File.WriteAllText(Path.Combine(_tempDir, "notes.txt"), "");

        var result = await _tool.ExecuteAsync(Args(_tempDir, pattern: "*.txt"));

        Assert.False(result.IsError);
        Assert.Contains("data.txt", result.Content);
        Assert.Contains("notes.txt", result.Content);
        Assert.DoesNotContain("code.cs", result.Content);
    }

    [Fact]
    public async Task Should_Return_Error_For_Missing_Dir()
    {
        var result = await _tool.ExecuteAsync(Args(Path.Combine(_tempDir, "nonexistent")));

        Assert.True(result.IsError);
        Assert.Contains("not found", result.Content, StringComparison.OrdinalIgnoreCase);
    }
}
