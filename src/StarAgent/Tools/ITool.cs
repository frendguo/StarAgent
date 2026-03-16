using System.Text.Json;

namespace StarAgent.Tools;

public interface ITool
{
    string Name { get; }
    string Description { get; }
    JsonElement ParameterSchema { get; }
    Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default);
}
