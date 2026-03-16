using System.Text;
using System.Text.Json;

namespace StarAgent.Tools;

public class WriteFileTool : ITool
{
    private static readonly JsonElement s_parameterSchema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "path": {
              "type": "string",
              "description": "The path of the file to write"
            },
            "content": {
              "type": "string",
              "description": "The content to write to the file"
            }
          },
          "required": ["path", "content"]
        }
        """).RootElement.Clone();

    public string Name => "write_file";
    public string Description => "Write content to a file at the specified path. Creates the file if it doesn't exist, or overwrites it if it does. Automatically creates parent directories.";
    public JsonElement ParameterSchema => s_parameterSchema;

    public async Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default)
    {
        if (!parameters.TryGetValue("path", out var pathObj) || pathObj is not string path || string.IsNullOrWhiteSpace(path))
        {
            return new ToolResult("Parameter 'path' is required.", IsError: true);
        }

        if (!parameters.TryGetValue("content", out var contentObj) || contentObj is not string content)
        {
            return new ToolResult("Parameter 'content' is required.", IsError: true);
        }

        path = Path.GetFullPath(path);

        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            await File.WriteAllTextAsync(path, content, utf8NoBom, ct);

            var byteCount = utf8NoBom.GetByteCount(content);
            var lineCount = content.AsSpan().Count('\n') + 1;

            return new ToolResult($"Successfully wrote {byteCount} bytes ({lineCount} lines) to {path}");
        }
        catch (IOException ex)
        {
            return new ToolResult($"Error writing file: {ex.Message}", IsError: true);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ToolResult($"Permission denied: {ex.Message}", IsError: true);
        }
    }
}
