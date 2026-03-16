using System.Text.Json;
using Microsoft.Extensions.AI;

namespace StarAgent.Tools;

public class ToolAIFunction : AIFunction
{
    private readonly ITool _tool;

    public ToolAIFunction(ITool tool)
    {
        _tool = tool;
    }

    public override string Name => _tool.Name;
    public override string Description => _tool.Description;
    public override JsonElement JsonSchema => _tool.ParameterSchema;

    protected override async ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments,
        CancellationToken cancellationToken)
    {
        var dict = new Dictionary<string, object?>();
        foreach (var kvp in arguments)
        {
            dict[kvp.Key] = kvp.Value;
        }

        var result = await _tool.ExecuteAsync(dict, cancellationToken);
        return result.Content;
    }
}
