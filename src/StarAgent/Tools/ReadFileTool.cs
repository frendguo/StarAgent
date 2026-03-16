using System.Text;
using System.Text.Json;

namespace StarAgent.Tools;

public class ReadFileTool : ITool
{
    private static readonly JsonElement s_parameterSchema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "path": {
              "type": "string",
              "description": "The absolute or relative path to the file to read"
            },
            "offset": {
              "type": "integer",
              "description": "Starting line number (1-based, optional)"
            },
            "limit": {
              "type": "integer",
              "description": "Maximum number of lines to read (optional, defaults to all)"
            }
          },
          "required": ["path"]
        }
        """).RootElement.Clone();

    public string Name => "read_file";
    public string Description => "Read the contents of a file at the specified path. Returns the file contents with line numbers. Supports reading specific line ranges with offset and limit parameters.";
    public JsonElement ParameterSchema => s_parameterSchema;

    public async Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default)
    {
        if (!parameters.TryGetValue("path", out var pathObj) || pathObj is not string path || string.IsNullOrWhiteSpace(path))
        {
            return new ToolResult("Parameter 'path' is required.", IsError: true);
        }

        // 相对路径基于当前工作目录
        path = Path.GetFullPath(path);

        var offset = parameters.TryGetValue("offset", out var offObj) ? ParameterConverter.ToInt(offObj, 1) : 1;
        var limit = parameters.TryGetValue("limit", out var limObj) ? ParameterConverter.ToInt(limObj, 0) : 0;

        if (offset < 1) offset = 1;

        try
        {
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs, Encoding.UTF8);

            var sb = new StringBuilder();
            var lineNumber = 0;
            var linesRead = 0;

            while (await reader.ReadLineAsync(ct) is { } line)
            {
                lineNumber++;

                if (lineNumber < offset) continue;
                if (limit > 0 && linesRead >= limit) break;

                sb.AppendLine($"{lineNumber,5}\t{line}");
                linesRead++;
            }

            if (linesRead == 0)
            {
                return new ToolResult($"File '{path}' is empty or the specified range contains no lines.");
            }

            return new ToolResult(sb.ToString());
        }
        catch (UnauthorizedAccessException) when (Directory.Exists(path))
        {
            return new ToolResult($"'{path}' is a directory, not a file. Use list_files to list directory contents.", IsError: true);
        }
        catch (FileNotFoundException)
        {
            return new ToolResult($"File not found: {path}", IsError: true);
        }
        catch (DirectoryNotFoundException)
        {
            return new ToolResult($"File not found: {path}", IsError: true);
        }
        catch (IOException ex)
        {
            return new ToolResult($"Error reading file: {ex.Message}", IsError: true);
        }
    }
}
