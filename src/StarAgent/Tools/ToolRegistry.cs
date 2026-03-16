using Microsoft.Extensions.AI;

namespace StarAgent.Tools;

public class ToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new();

    public void Register(ITool tool)
    {
        if (!_tools.TryAdd(tool.Name, tool))
        {
            throw new InvalidOperationException($"Tool '{tool.Name}' is already registered.");
        }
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
            return new ToolResult($"Tool '{name}' not found.", IsError: true);
        }

        return await tool.ExecuteAsync(parameters ?? new Dictionary<string, object?>(), ct);
    }

    public IList<AITool> GetAITools()
    {
        return _tools.Values
            .Select(tool => (AITool)new ToolAIFunction(tool))
            .ToList();
    }
}
