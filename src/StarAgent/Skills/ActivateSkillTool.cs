using System.Text.Json;
using Microsoft.Extensions.Logging;
using StarAgent.AgentLoop;
using StarAgent.Tools;

namespace StarAgent.Skills;

public class ActivateSkillTool : ITool
{
    private readonly ISkillRegistry _registry;
    private readonly ISkillRenderer _renderer;
    private readonly IAgentOutputRenderer _outputRenderer;
    private readonly ILogger<ActivateSkillTool> _logger;

    public ActivateSkillTool(ISkillRegistry registry, ISkillRenderer renderer, IAgentOutputRenderer outputRenderer, ILogger<ActivateSkillTool> logger)
    {
        _registry = registry;
        _renderer = renderer;
        _outputRenderer = outputRenderer;
        _logger = logger;
    }

    public string Name => "activate_skill";

    public string Description => "激活一个 Skill，加载其完整指令到当前对话中。"
        + "仅当用户请求明确匹配某个 Skill 的描述时使用。"
        + "返回的内容是工作指令，请严格按照指令执行。";

    public JsonElement ParameterSchema { get; } = JsonDocument.Parse("""
    {
        "type": "object",
        "properties": {
            "name": {
                "type": "string",
                "description": "要激活的 Skill 名称"
            },
            "arguments": {
                "type": "string",
                "description": "传递给 Skill 的参数（可选，空格分隔）"
            }
        },
        "required": ["name"]
    }
    """).RootElement.Clone();

    public async Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default)
    {
        parameters.TryGetValue("name", out var nameObj);
        var name = nameObj?.ToString();
        if (string.IsNullOrEmpty(name))
            return new ToolResult("Skill name is required.", IsError: true);

        var skill = _registry.FindByName(name);
        if (skill is null)
            return new ToolResult($"Skill '{name}' not found.", IsError: true);

        if (skill.DisableModelInvocation)
            return new ToolResult(
                $"Skill '{name}' is user-only. Ask the user to run /{name}.",
                IsError: true);

        _outputRenderer.OnSkillActivated(name, SkillTrigger.Agent);
        _logger.LogInformation("Skill '{Name}' activated by agent", name);

        var body = _registry.LoadBody(name);
        if (body is null)
            return new ToolResult($"Failed to load Skill '{name}'.", IsError: true);

        parameters.TryGetValue("arguments", out var argsObj);
        var args = argsObj?.ToString() ?? "";
        var argArray = string.IsNullOrWhiteSpace(args)
            ? Array.Empty<string>()
            : args.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var rendered = await _renderer.RenderAsync(body, argArray, skill.Shell, ct);
        return new ToolResult(
            $"以下是 Skill '{name}' 的执行指令，请严格按照步骤执行：\n\n{rendered}");
    }
}
