using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using StarAgent.LLM;
using StarAgent.Tools;

namespace StarAgent.AgentLoop;

public class AgentLoop
{
    private readonly IChatClient _chatClient;
    private readonly ToolRegistry _toolRegistry;
    private readonly AgentOptions _options;
    private readonly LlmOptions _llmOptions;
    private readonly ConversationHistory _history;
    private readonly IUserInterface _ui;
    private readonly IList<AITool> _aiTools;
    private readonly ILogger<AgentLoop> _logger;

    public AgentLoop(IChatClient chatClient, ToolRegistry toolRegistry, AgentOptions agentOptions, LlmOptions llmOptions, IUserInterface ui, ILogger<AgentLoop> logger)
    {
        _chatClient = chatClient;
        _toolRegistry = toolRegistry;
        _options = agentOptions;
        _llmOptions = llmOptions;
        _history = new ConversationHistory(agentOptions.SystemPrompt);
        _ui = ui;
        _aiTools = toolRegistry.GetAITools();
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            // 1. 读取用户输入
            var userInput = _ui.ReadInput();
            if (userInput is null or "exit" or "quit") break;
            if (string.IsNullOrWhiteSpace(userInput)) continue;

            _history.AddUserMessage(userInput);

            // 2. Agent 内循环（处理工具调用）
            var iterations = 0;
            while (iterations < _options.MaxIterations)
            {
                iterations++;

                // 3. 调用 LLM
                _logger.LogDebug("Calling LLM, iteration={Iteration}, messageCount={Count}",
                    iterations, _history.MessageCount);

                var chatOptions = new ChatOptions
                {
                    Tools = _aiTools,
                    MaxOutputTokens = _llmOptions.MaxTokens
                };

                ChatResponse response;
                try
                {
                    var updates = new List<ChatResponseUpdate>();
                    bool hasTextOutput = false;

                    await foreach (var update in _chatClient.GetStreamingResponseAsync(
                        _history.GetMessages(), chatOptions, ct))
                    {
                        if (!string.IsNullOrEmpty(update.Text))
                        {
                            _ui.Write(update.Text);
                            hasTextOutput = true;
                        }
                        updates.Add(update);
                    }

                    if (hasTextOutput)
                    {
                        _ui.WriteLine("");
                    }

                    response = updates.ToChatResponse();
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                // 添加助手响应到历史
                _history.AddResponse(response);

                // 4. 提取工具调用
                var lastMessage = response.Messages[^1];
                var toolCalls = lastMessage.Contents
                    .OfType<FunctionCallContent>()
                    .ToList();

                _logger.LogInformation("LLM response received, iteration={Iteration}, toolCallCount={Count}",
                    iterations, toolCalls.Count);

                if (toolCalls.Count == 0)
                {
                    // 纯文本响应，退出内循环
                    break;
                }

                // 5. 执行工具调用
                var resultContents = new List<AIContent>();
                foreach (var toolCall in toolCalls)
                {
                    var argsJson = toolCall.Arguments is { Count: > 0 }
                        ? JsonSerializer.Serialize(toolCall.Arguments)
                        : "";
                    _ui.WriteLine($"[{toolCall.Name}]({argsJson})");
                    _logger.LogInformation("Executing tool {ToolName} with args {Args}", toolCall.Name, argsJson);
                    var result = await _toolRegistry.ExecuteAsync(
                        toolCall.Name, toolCall.Arguments, ct);
                    _logger.LogInformation("Tool {ToolName} completed, isError={IsError}", toolCall.Name, result.IsError);
                    resultContents.Add(
                        new FunctionResultContent(toolCall.CallId, result.Content));
                    _ui.WriteLine($"[{toolCall.Name}] Done.");
                }

                // 6. 将工具结果添加到历史
                _history.AddToolResults(resultContents);

                // 继续内循环，让 LLM 处理工具结果
            }

            // MaxIterations 耗尽时通知用户
            if (iterations >= _options.MaxIterations)
            {
                _logger.LogWarning("Max iterations ({Max}) reached", _options.MaxIterations);
                _ui.WriteLine($"Warning: Max iterations ({_options.MaxIterations}) reached. Stopping this round.");
            }
        }

        _logger.LogInformation("Agent loop ended");
    }
}
