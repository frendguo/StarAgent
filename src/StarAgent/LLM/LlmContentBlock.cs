namespace StarAgent.LLM;

public abstract record LlmContentBlock;

public record TextBlock(string Text) : LlmContentBlock;

public record ThinkingBlock(string Thinking, string Signature) : LlmContentBlock;

public record ToolCallBlock(string Id, string Name, string InputJson) : LlmContentBlock;

public record ToolResultBlock(string ToolUseId, string Content, bool IsError = false) : LlmContentBlock;
