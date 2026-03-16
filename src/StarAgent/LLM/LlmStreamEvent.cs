namespace StarAgent.LLM;

public abstract record LlmStreamEvent;

public record TextDeltaEvent(string Text) : LlmStreamEvent;

public record ThinkingDeltaEvent(string Thinking) : LlmStreamEvent;

public record ToolUseStartEvent(int Index, string Id, string Name) : LlmStreamEvent;

public record InputJsonDeltaEvent(int Index, string PartialJson) : LlmStreamEvent;

public record ContentBlockStopEvent(int Index) : LlmStreamEvent;

public record MessageCompleteEvent(LlmResponse Response) : LlmStreamEvent;
