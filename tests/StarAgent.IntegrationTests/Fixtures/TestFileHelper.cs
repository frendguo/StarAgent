namespace StarAgent.IntegrationTests.Fixtures;

public class TestFileHelper : IDisposable
{
    public string BasePath { get; }

    public TestFileHelper()
    {
        BasePath = Path.Combine(Path.GetTempPath(), $"StarAgent_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(BasePath);
    }

    public string CreateFile(string relativePath, string content)
    {
        var fullPath = Path.Combine(BasePath, relativePath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(fullPath, content);
        return fullPath;
    }

    public string CreateDirectory(string relativePath)
    {
        var fullPath = Path.Combine(BasePath, relativePath);
        Directory.CreateDirectory(fullPath);
        return fullPath;
    }

    public string GetPath(string relativePath) => Path.Combine(BasePath, relativePath);

    public void Dispose()
    {
        if (Directory.Exists(BasePath))
        {
            try { Directory.Delete(BasePath, recursive: true); }
            catch { /* best effort cleanup */ }
        }
    }
}
