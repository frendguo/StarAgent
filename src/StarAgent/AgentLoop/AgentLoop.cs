using System.Text.Json;
using Microsoft.Extensions.Logging;
using StarAgent.LLM;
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
    private readonly IStatusBarRenderer? _statusBarRenderer;
    private readonly IInputDecorationRenderer? _inputDecorationRenderer;
    private readonly IList<LlmToolDefinition> _toolDefinitions;
    private readonly ILogger<AgentLoop> _logger;

    public AgentLoop(ILlmClient llmClient, ToolRegistry toolRegistry, AgentOptions agentOptions, LlmOptions llmOptions, IUserInterface ui, IAgentOutputRenderer renderer, ILogger<AgentLoop> logger)
    {
        _llmClient = llmClient;
        _toolRegistry = toolRegistry;
        _options = agentOptions;
        _llmOptions = llmOptions;
        _history = new ConversationHistory(agentOptions.SystemPrompt);
        _ui = ui;
        _renderer = renderer;
        _statusBarRenderer = renderer as IStatusBarRenderer;
        _inputDecorationRenderer = renderer as IInputDecorationRenderer;
        _toolDefinitions = toolRegistry.GetAll()
            .Select(t => new LlmToolDefinition
            {
                Name = t.Name,
                Description = t.Description,
                InputSchema = t.ParameterSchema
            })
            .ToList();
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            await RunLoopAsync(ct);
        }
        finally
        {
            _statusBarRenderer?.CleanupStatusBar();
        }
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            // 1. 读取用户输入
            _inputDecorationRenderer?.OnInputStart();
            var userInput = await _ui.ReadInputAsync("> ", ct);
            _inputDecorationRenderer?.OnInputEnd();
            if (userInput is null or "exit" or "quit") break;
            if (string.IsNullOrWhiteSpace(userInput)) continue;

            _history.AddUserMessage(userInput);

            // 2. Agent 内循环（处理工具调用）
            var iterations = 0;
            var requestOptions = new LlmRequestOptions
            {
                SystemPrompt = _history.SystemPrompt,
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
                        result.Content.Truncate(200));

                    toolResults.Add(new ToolResultBlock(toolCall.Id, result.Content, result.IsError));
                    _renderer.OnToolCallComplete(toolCall.Name, result.IsError, result.Content);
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
