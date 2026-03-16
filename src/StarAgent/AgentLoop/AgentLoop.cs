using Microsoft.Extensions.AI;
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

    public AgentLoop(IChatClient chatClient, ToolRegistry toolRegistry, AgentOptions agentOptions, LlmOptions llmOptions, IUserInterface ui)
    {
        _chatClient = chatClient;
        _toolRegistry = toolRegistry;
        _options = agentOptions;
        _llmOptions = llmOptions;
        _history = new ConversationHistory(agentOptions.SystemPrompt);
        _ui = ui;
        _aiTools = toolRegistry.GetAITools();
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
                var chatOptions = new ChatOptions
                {
                    Tools = _aiTools,
                    MaxOutputTokens = _llmOptions.MaxTokens
                };

                ChatResponse response;
                try
                {
                    response = await _chatClient.GetResponseAsync(
                        _history.GetMessages(),
                        chatOptions,
                        ct);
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

                // 先输出文本内容（如果有）
                PrintTextContent(lastMessage);

                if (toolCalls.Count == 0)
                {
                    // 纯文本响应，退出内循环
                    break;
                }

                // 5. 执行工具调用
                var resultContents = new List<AIContent>();
                foreach (var toolCall in toolCalls)
                {
                    _ui.WriteLine($"[{toolCall.Name}] Executing...");
                    var result = await _toolRegistry.ExecuteAsync(
                        toolCall.Name, toolCall.Arguments, ct);
                    resultContents.Add(
                        new FunctionResultContent(toolCall.CallId, result.Content));
                    _ui.WriteLine($"[{toolCall.Name}] Done");
                }

                // 6. 将工具结果添加到历史
                _history.AddToolResults(resultContents);

                // 继续内循环，让 LLM 处理工具结果
            }

            // MaxIterations 耗尽时通知用户
            if (iterations >= _options.MaxIterations)
            {
                _ui.WriteLine($"Warning: Max iterations ({_options.MaxIterations}) reached. Stopping this round.");
            }
        }
    }

    private void PrintTextContent(ChatMessage message)
    {
        foreach (var content in message.Contents)
        {
            if (content is TextContent textContent && !string.IsNullOrEmpty(textContent.Text))
            {
                _ui.WriteLine(textContent.Text);
            }
        }
    }
}
