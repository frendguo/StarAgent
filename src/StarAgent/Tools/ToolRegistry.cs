using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace StarAgent.Tools;

public class ToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new();
    private readonly ILogger<ToolRegistry>? _logger;

    public ToolRegistry(ILogger<ToolRegistry>? logger = null)
    {
        _logger = logger;
    }

    public void Register(ITool tool)
    {
        if (!_tools.TryAdd(tool.Name, tool))
        {
            throw new InvalidOperationException($"Tool '{tool.Name}' is already registered.");
        }
        _logger?.LogDebug("Registered tool {ToolName}", tool.Name);
    }

    public ITool? GetTool(string name)
    {
        _tools.TryGetValue(name, out var tool);
        return tool;
    }

    public IReadOnlyList<ITool> GetAll() => _tools.Values.ToList();

    public async Task<ToolResult> ExecuteAsync(string name, IDictionary<string, object?>? parameters, CancellationToken ct = default)
    {
        if (!_tools.TryGetValue(name, out var tool))
        {
            _logger?.LogWarning("Tool not found: {ToolName}", name);
            return new ToolResult($"Tool '{name}' not found.", IsError: true);
        }

        try
        {
            return await tool.ExecuteAsync(parameters ?? new Dictionary<string, object?>(), ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Tool {ToolName} threw an exception", name);
            return new ToolResult($"Tool '{name}' failed: {ex.Message}", IsError: true);
        }
    }

    public IList<AITool> GetAITools()
    {
        return _tools.Values
            .Select(tool => (AITool)new ToolAIFunction(tool))
            .ToList();
    }
}
