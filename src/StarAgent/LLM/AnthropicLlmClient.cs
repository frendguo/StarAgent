using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace StarAgent.LLM;

public class AnthropicLlmClient : ILlmClient
{
    private static readonly JsonSerializerOptions s_serializerOptions = new() { WriteIndented = false, MaxDepth = 10 };

    private readonly AnthropicClient _client;
    private readonly string _model;
    private readonly ILogger _logger;

    public AnthropicLlmClient(LlmOptions options, ILogger? logger = null)
    {
        _client = new AnthropicClient
        {
            ApiKey = options.ApiKey,
            BaseUrl = string.IsNullOrEmpty(options.BaseUrl) ? null! : options.BaseUrl
        };
        _model = options.Model;
        _logger = logger ?? NullLogger.Instance;
    }

    public async IAsyncEnumerable<LlmStreamEvent> StreamAsync(
        IList<LlmMessage> messages,
        LlmRequestOptions options,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var param = BuildParams(messages, options);

        // State machine for aggregating content blocks
        var blocks = new List<LlmContentBlock>();
        var currentTexts = new Dictionary<int, StringBuilder>();
        var currentThinkings = new Dictionary<int, StringBuilder>();
        var currentSignatures = new Dictionary<int, StringBuilder>();
        var currentToolCalls = new Dictionary<int, (string Id, string Name, StringBuilder Json)>();
        string? stopReason = null;
        int inputTokens = 0;
        int outputTokens = 0;

        await foreach (var evt in _client.Messages.CreateStreaming(param, ct))
        {
            if (evt.TryPickStart(out var start))
            {
                if (start.Message?.Usage != null)
                    inputTokens = (int)start.Message.Usage.InputTokens;
            }
            else if (evt.TryPickContentBlockStart(out var cbs))
            {
                HandleContentBlockStart((int)cbs.Index, cbs.ContentBlock);
            }
            else if (evt.TryPickContentBlockDelta(out var cbd))
            {
                var index = (int)cbd.Index;
                if (cbd.Delta.TryPickText(out var textDelta))
                {
                    if (currentTexts.TryGetValue(index, out var textSb))
                        textSb.Append(textDelta.Text);
                    yield return new TextDeltaEvent(textDelta.Text);
                }
                else if (cbd.Delta.TryPickThinking(out var thinkingDelta))
                {
                    if (currentThinkings.TryGetValue(index, out var thinkingSb))
                        thinkingSb.Append(thinkingDelta.Thinking);
                    yield return new ThinkingDeltaEvent(thinkingDelta.Thinking);
                }
                else if (cbd.Delta.TryPickInputJson(out var jsonDelta))
                {
                    if (currentToolCalls.TryGetValue(index, out var tc))
                        tc.Json.Append(jsonDelta.PartialJson);
                    yield return new InputJsonDeltaEvent(index, jsonDelta.PartialJson);
                }
                else if (cbd.Delta.TryPickSignature(out var sigDelta))
                {
                    if (!currentSignatures.TryGetValue(index, out var sigSb))
                        currentSignatures[index] = sigSb = new StringBuilder();
                    sigSb.Append(sigDelta.Signature);
                }
            }
            else if (evt.TryPickContentBlockStop(out var cbStop))
            {
                var index = (int)cbStop.Index;
                if (currentTexts.Remove(index, out var textSb))
                {
                    blocks.Add(new TextBlock(textSb.ToString()));
                }
                else if (currentThinkings.Remove(index, out var thinkingSb))
                {
                    var signature = currentSignatures.Remove(index, out var sigSb) ? sigSb.ToString() : "";
                    blocks.Add(new ThinkingBlock(thinkingSb.ToString(), signature));
                }
                else if (currentToolCalls.Remove(index, out var tc))
                {
                    blocks.Add(new ToolCallBlock(tc.Id, tc.Name, tc.Json.ToString()));
                }
                yield return new ContentBlockStopEvent(index);
            }
            else if (evt.TryPickDelta(out var msgDelta))
            {
                stopReason = msgDelta.Delta?.StopReason?.ToString();
                if (msgDelta.Usage != null)
                    outputTokens = (int)msgDelta.Usage.OutputTokens;
            }
            else if (evt.TryPickStop(out _))
            {
                yield return new MessageCompleteEvent(new LlmResponse
                {
                    ContentBlocks = blocks,
                    StopReason = stopReason,
                    InputTokens = inputTokens,
                    OutputTokens = outputTokens
                });
            }
            else
            {
                // SDK 的 TryPick 全部失败 — 某些 API 代理返回的事件格式不被 SDK 严格识别
                // 尝试从序列化 JSON 手动解析 content_block_start
                var fallbackEvent = TryHandleUnrecognizedEvent(evt);
                if (fallbackEvent != null)
                    yield return fallbackEvent;
            }
        }

        // Local function: 处理 content_block_start（SDK 正常路径 + fallback 共用逻辑）
        void HandleContentBlockStart(int index, RawContentBlockStartEventContentBlock contentBlock)
        {
            if (contentBlock.TryPickToolUse(out var toolUse))
            {
                currentToolCalls[index] = (toolUse.ID, toolUse.Name, new StringBuilder());
            }
            else if (contentBlock.TryPickThinking(out _))
            {
                currentThinkings[index] = new StringBuilder();
            }
            else if (contentBlock.TryPickText(out _))
            {
                currentTexts[index] = new StringBuilder();
            }
        }

        // Local function: SDK 无法识别事件时的 fallback 解析
        LlmStreamEvent? TryHandleUnrecognizedEvent(RawMessageStreamEvent evt)
        {
            try
            {
                var json = JsonSerializer.Serialize(evt, s_serializerOptions);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (!root.TryGetProperty("type", out var typeProp) || typeProp.GetString() != "content_block_start")
                {
                    _logger.LogWarning("Unhandled SSE event: {Json}", json.Length > 500 ? json[..500] + "..." : json);
                    return null;
                }

                var index = root.TryGetProperty("index", out var indexProp) ? (int)indexProp.GetInt64() : 0;
                if (!root.TryGetProperty("content_block", out var cb))
                    return null;

                var blockType = cb.TryGetProperty("type", out var btProp) ? btProp.GetString() : null;
                switch (blockType)
                {
                    case "thinking":
                        currentThinkings[index] = new StringBuilder();
                        return null;
                    case "text":
                        currentTexts[index] = new StringBuilder();
                        return null;
                    case "tool_use":
                        var id = cb.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                        var name = cb.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? "" : "";
                        _logger.LogInformation("Fallback parsed tool_use: id={Id}, name={Name}", id, name);
                        currentToolCalls[index] = (id, name, new StringBuilder());
                        return new ToolUseStartEvent(index, id, name);
                    default:
                        _logger.LogWarning("Unknown content_block type in fallback: {Type}", blockType);
                        return null;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Fallback event parsing failed");
                return null;
            }
        }
    }

    private MessageCreateParams BuildParams(IList<LlmMessage> messages, LlmRequestOptions options)
    {
        return new MessageCreateParams
        {
            Model = _model,
            MaxTokens = options.MaxTokens,
            Messages = ConvertMessages(messages),
            System = string.IsNullOrEmpty(options.SystemPrompt) ? null : options.SystemPrompt,
            Tools = ConvertTools(options.Tools)
        };
    }

    private static IReadOnlyList<MessageParam> ConvertMessages(IList<LlmMessage> messages)
    {
        return messages.Select(msg =>
        {
            var role = msg.Role == LlmRole.User ? "user" : "assistant";
            var contentBlocks = msg.Content.Select(ConvertContentBlock).ToList();
            return new MessageParam
            {
                Role = role,
                Content = contentBlocks
            };
        }).ToList();
    }

    private static ContentBlockParam ConvertContentBlock(LlmContentBlock block)
    {
        return block switch
        {
            TextBlock tb => new TextBlockParam { Text = tb.Text },
            ThinkingBlock thb => new ThinkingBlockParam { Thinking = thb.Thinking, Signature = thb.Signature },
            ToolCallBlock tcb => new ToolUseBlockParam
            {
                ID = tcb.Id,
                Name = tcb.Name,
                Input = DeserializeInput(tcb.InputJson)
            },
            ToolResultBlock trb => new ToolResultBlockParam
            {
                ToolUseID = trb.ToolUseId,
                Content = trb.Content,
                IsError = trb.IsError
            },
            _ => throw new ArgumentException($"Unknown content block type: {block.GetType().Name}")
        };
    }

    private static IReadOnlyDictionary<string, JsonElement> DeserializeInput(string inputJson)
    {
        if (string.IsNullOrEmpty(inputJson) || inputJson == "{}")
            return new Dictionary<string, JsonElement>();

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(inputJson)
                   ?? new Dictionary<string, JsonElement>();
        }
        catch
        {
            return new Dictionary<string, JsonElement>();
        }
    }

    private static IReadOnlyList<ToolUnion>? ConvertTools(IList<LlmToolDefinition>? tools)
    {
        if (tools is null or { Count: 0 }) return null;

        return tools.Select(t => (ToolUnion)new Tool
        {
            Name = t.Name,
            Description = t.Description,
            InputSchema = BuildInputSchema(t.InputSchema)
        }).ToList();
    }

    private static InputSchema BuildInputSchema(JsonElement schema)
    {
        Dictionary<string, JsonElement>? properties = null;
        IReadOnlyList<string>? required = null;

        if (schema.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
        {
            properties = new Dictionary<string, JsonElement>();
            foreach (var prop in props.EnumerateObject())
            {
                properties[prop.Name] = prop.Value.Clone();
            }
        }

        if (schema.TryGetProperty("required", out var req) && req.ValueKind == JsonValueKind.Array)
        {
            required = req.EnumerateArray().Select(e => e.GetString()!).ToList();
        }

        return new InputSchema
        {
            Properties = properties,
            Required = required
        };
    }
}
