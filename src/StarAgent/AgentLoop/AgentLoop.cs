using System.Text.Json;
using Microsoft.Extensions.Logging;
using StarAgent.LLM;
using StarAgent.Skills;
using StarAgent.Tools;

namespace StarAgent.AgentLoop;

public class AgentLoop
{
    private readonly ILlmClient _llmClient;
    private readonly ToolRegistry _toolRegistry;
    private readonly AgentOptions _options;
    private readonly LlmOptions _llmOptions;
    private readonly ConversationHistory _history;
    private readonly IUserInterface _ui;
    private readonly IAgentOutputRenderer _renderer;
    private readonly IList<LlmToolDefinition> _toolDefinitions;
    private readonly ILogger<AgentLoop> _logger;
    private readonly ISkillRegistry? _skillRegistry;
    private readonly ISkillRenderer? _skillRenderer;
    private readonly string _systemPrompt;

    public AgentLoop(ILlmClient llmClient, ToolRegistry toolRegistry, AgentOptions agentOptions, LlmOptions llmOptions, IUserInterface ui, IAgentOutputRenderer renderer, ILogger<AgentLoop> logger, ISkillRegistry? skillRegistry = null, ISkillRenderer? skillRenderer = null, SkillsOptions? skillsOptions = null)
    {
        _llmClient = llmClient;
        _toolRegistry = toolRegistry;
        _options = agentOptions;
        _llmOptions = llmOptions;
        _history = new ConversationHistory(agentOptions.SystemPrompt);
        _ui = ui;
        _renderer = renderer;
        _toolDefinitions = toolRegistry.GetAll()
            .Select(t => new LlmToolDefinition
            {
                Name = t.Name,
                Description = t.Description,
                InputSchema = t.ParameterSchema
            })
            .ToList();
        _logger = logger;
        _skillRegistry = skillRegistry;
        _skillRenderer = skillRenderer;

        // Skill 列表启动后不变，一次性构建完整 system prompt
        var basePrompt = agentOptions.SystemPrompt;
        if (skillRegistry is not null)
        {
            var maxCount = skillsOptions?.MaxSystemPromptSkills ?? 20;
            var maxDescLen = skillsOptions?.MaxDescriptionLength ?? 256;
            basePrompt += SkillPromptBuilder.Build(skillRegistry.GetAll(), maxCount, maxDescLen);
        }
        _systemPrompt = basePrompt;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            // 1. 读取用户输入
            var userInput = _ui.ReadInput();
            if (userInput is null or "exit" or "quit") break;
            if (string.IsNullOrWhiteSpace(userInput)) continue;

            // 统一输入处理
            var message = await ProcessUserInput(userInput, ct);
            if (message is null) continue;

            _history.AddUserMessage(message);

            // 2. Agent 内循环（处理工具调用）
            var iterations = 0;
            var requestOptions = new LlmRequestOptions
            {
                SystemPrompt = _systemPrompt,
                MaxTokens = _llmOptions.MaxTokens,
                Tools = _toolDefinitions
            };
            while (iterations < _options.MaxIterations)
            {
                iterations++;
                _logger.LogDebug("Calling LLM, iteration={Iteration}, messageCount={Count}",
                    iterations, _history.MessageCount);

                LlmResponse? llmResponse = null;
                bool hasTextOutput = false;
                bool hasThinkingOutput = false;
                try
                {
                    await using var spinner = _renderer.OnLlmCallStart();

                    await foreach (var ev in _llmClient.StreamAsync(
                        _history.GetMessages(), requestOptions, ct))
                    {
                        switch (ev)
                        {
                            case ThinkingDeltaEvent thinking:
                                if (!hasThinkingOutput)
                                {
                                    _renderer.OnThinkingStart();
                                    hasThinkingOutput = true;
                                }
                                _renderer.OnThinkingDelta(thinking.Thinking);
                                break;

                            case TextDeltaEvent text:
                                if (!hasTextOutput)
                                {
                                    _renderer.OnTextStart(afterThinking: hasThinkingOutput);
                                    hasTextOutput = true;
                                }
                                _renderer.OnTextDelta(text.Text);
                                break;

                            case ToolUseStartEvent toolStart:
                                _logger.LogInformation("Tool call started: {ToolName} (id={Id})",
                                    toolStart.Name, toolStart.Id);
                                break;

                            case MessageCompleteEvent complete:
                                llmResponse = complete.Response;
                                _logger.LogInformation("Stream completed: stopReason={StopReason}, input={Input}, output={Output}",
                                    complete.Response.StopReason, complete.Response.InputTokens, complete.Response.OutputTokens);
                                _renderer.OnTokenUsage(complete.Response.InputTokens, complete.Response.OutputTokens);
                                break;
                        }
                    }

                    _renderer.OnResponseEnd(hadOutput: hasTextOutput || hasThinkingOutput);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error during LLM streaming call");
                    _renderer.OnError($"LLM call failed: {ex.Message}");
                    break;
                }

                if (llmResponse is null)
                {
                    _logger.LogWarning("No response received from LLM");
                    break;
                }

                // 添加助手响应到历史
                _history.AddAssistantResponse(llmResponse);

                // 4. 提取工具调用
                var toolCalls = llmResponse.ContentBlocks
                    .OfType<ToolCallBlock>()
                    .ToList();

                if (toolCalls.Count == 0)
                {
                    break;
                }

                // 5. 执行工具调用
                var toolResults = new List<ToolResultBlock>();
                foreach (var toolCall in toolCalls)
                {
                    IDictionary<string, object?> args;
                    try
                    {
                        args = string.IsNullOrEmpty(toolCall.InputJson) || toolCall.InputJson == "{}"
                            ? new Dictionary<string, object?>()
                            : DeserializeToolArgs(toolCall.InputJson);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to deserialize tool args for {ToolName}, using empty args", toolCall.Name);
                        args = new Dictionary<string, object?>();
                    }

                    var displayJson = toolCall.InputJson is "{}" or null or "" ? "" : toolCall.InputJson;
                    _renderer.OnToolCallStart(toolCall.Name, displayJson);
                    _logger.LogInformation("Executing tool {ToolName} with args {Args}", toolCall.Name, displayJson);

                    var result = await _toolRegistry.ExecuteAsync(toolCall.Name, args, ct);
                    _logger.LogInformation("Tool {ToolName} completed, isError={IsError}, result={Result}",
                        toolCall.Name, result.IsError,
                        result.Content.Length > 200 ? result.Content[..200] + "..." : result.Content);

                    toolResults.Add(new ToolResultBlock(toolCall.Id, result.Content, result.IsError));
                    _renderer.OnToolCallComplete(toolCall.Name, result.IsError);
                }

                // 6. 将工具结果添加到历史
                _history.AddToolResults(toolResults);

                // 继续内循环，让 LLM 处理工具结果
            }

            // MaxIterations 耗尽时通知用户
            if (iterations >= _options.MaxIterations)
            {
                _logger.LogWarning("Max iterations ({Max}) reached", _options.MaxIterations);
                _renderer.OnWarning($"Max iterations ({_options.MaxIterations}) reached. Stopping this round.");
            }
        }

        _logger.LogInformation("Agent loop ended");
    }

    /// <summary>
    /// 处理用户输入，返回应加入 history 的消息。
    /// </summary>
    internal async Task<string?> ProcessUserInput(string input, CancellationToken ct)
    {
        if (_skillRegistry is null || !input.StartsWith('/'))
            return input;

        var parts = input[1..].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return input;

        var commandName = parts[0];
        var rawArgs = parts.Length > 1 ? parts[1] : "";
        var arguments = string.IsNullOrWhiteSpace(rawArgs)
            ? Array.Empty<string>()
            : rawArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        switch (commandName)
        {
            case "help":
                ShowSkillHelp();
                return null;
            case "skills":
                ListSkills();
                return null;
        }

        var skill = _skillRegistry.FindByName(commandName);
        if (skill is null)
        {
            _renderer.OnWarning($"未知命令: /{commandName}。输入 /skills 查看可用 Skill。");
            return null;
        }
        if (!skill.UserInvocable)
        {
            _renderer.OnWarning($"Skill '{commandName}' 不支持用户直接调用。");
            return null;
        }

        _renderer.OnSkillActivated(commandName, SkillTrigger.User);
        _logger.LogInformation("Skill '{Name}' activated by user", commandName);

        var body = _skillRegistry.LoadBody(commandName);
        if (body is null)
        {
            _renderer.OnWarning($"无法加载 Skill '{commandName}' 的内容。");
            return null;
        }

        if (_skillRenderer is not null)
        {
            var rendered = await _skillRenderer.RenderAsync(body, arguments, skill.Shell, ct);
            return $"[Skill: {commandName}]\n\n{rendered}";
        }

        return $"[Skill: {commandName}]\n\n{body}";
    }

    private void ShowSkillHelp()
    {
        _ui.WriteLine("可用命令:");
        _ui.WriteLine("  /help    - 显示此帮助信息");
        _ui.WriteLine("  /skills  - 列出所有已注册的 Skill");
        _ui.WriteLine("");
        if (_skillRegistry is not null)
        {
            var skills = _skillRegistry.GetAll().Where(s => s.UserInvocable).ToList();
            if (skills.Count > 0)
            {
                _ui.WriteLine("可用 Skill:");
                foreach (var s in skills)
                {
                    var hint = s.ArgumentHint is not null ? $" {s.ArgumentHint}" : "";
                    _ui.WriteLine($"  /{s.Name}{hint} - {s.Description}");
                }
            }
        }
    }

    private void ListSkills()
    {
        var skills = _skillRegistry!.GetAll();
        if (skills.Count == 0)
        {
            _ui.WriteLine("没有已注册的 Skill。");
            return;
        }

        _ui.WriteLine($"已注册 {skills.Count} 个 Skill:");
        foreach (var s in skills)
        {
            var flags = new List<string>();
            if (!s.UserInvocable) flags.Add("agent-only");
            if (s.DisableModelInvocation) flags.Add("user-only");
            var flagStr = flags.Count > 0 ? $" [{string.Join(", ", flags)}]" : "";
            _ui.WriteLine($"  {s.Name} ({s.Source}) - {s.Description}{flagStr}");
        }
    }

    private static IDictionary<string, object?> DeserializeToolArgs(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, object?>();
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            result[prop.Name] = prop.Value.ValueKind switch
            {
                JsonValueKind.String => prop.Value.GetString(),
                JsonValueKind.Number when prop.Value.TryGetInt64(out var l) => l,
                JsonValueKind.Number => prop.Value.GetDouble(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => prop.Value.Clone()
            };
        }
        return result;
    }
}
