using System.Text;
using System.Text.Json;

namespace StarAgent.Tools;

public class ListFilesTool : ITool
{
    private const int MaxEntries = 500;

    private static readonly JsonElement s_parameterSchema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "path": {
              "type": "string",
              "description": "The directory path to list"
            },
            "pattern": {
              "type": "string",
              "description": "Glob filter pattern (optional, e.g. *.cs)"
            },
            "recursive": {
              "type": "boolean",
              "description": "Whether to list subdirectories recursively (default false)"
            }
          },
          "required": ["path"]
        }
        """).RootElement.Clone();

    public string Name => "list_files";
    public string Description => "List files and directories at the specified path. Supports pattern filtering and recursive listing. Shows [DIR] for directories and [FILE] for files.";
    public JsonElement ParameterSchema => s_parameterSchema;

    public Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default)
    {
        if (!parameters.TryGetValue("path", out var pathObj) || pathObj is not string path || string.IsNullOrWhiteSpace(path))
        {
            return Task.FromResult(new ToolResult("Parameter 'path' is required.", IsError: true));
        }

        path = Path.GetFullPath(path);

        if (!Directory.Exists(path))
        {
            return Task.FromResult(new ToolResult($"Directory not found: {path}", IsError: true));
        }

        var pattern = parameters.TryGetValue("pattern", out var patObj) && patObj is string pat && !string.IsNullOrWhiteSpace(pat)
            ? pat
            : "*";

        var recursive = parameters.TryGetValue("recursive", out var recObj) && ParameterConverter.ToBool(recObj);
        var searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

        try
        {
            var entries = Directory.EnumerateFileSystemEntries(path, pattern, searchOption);
            var sb = new StringBuilder();
            var count = 0;

            foreach (var entry in entries)
            {
                if (ct.IsCancellationRequested) break;

                if (count >= MaxEntries)
                {
                    sb.AppendLine($"\n... truncated (showing {MaxEntries} of more entries)");
                    break;
                }

                var isDir = Directory.Exists(entry);
                var relativePath = Path.GetRelativePath(path, entry);
                sb.AppendLine(isDir ? $"[DIR]  {relativePath}" : $"[FILE] {relativePath}");
                count++;
            }

            if (count == 0)
            {
                return Task.FromResult(new ToolResult($"No entries found in '{path}' matching pattern '{pattern}'."));
            }

            return Task.FromResult(new ToolResult(sb.ToString()));
        }
        catch (IOException ex)
        {
            return Task.FromResult(new ToolResult($"Error listing directory: {ex.Message}", IsError: true));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(new ToolResult($"Permission denied: {ex.Message}", IsError: true));
        }
    }

}
