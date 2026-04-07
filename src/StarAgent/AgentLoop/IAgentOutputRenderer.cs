namespace StarAgent.AgentLoop;

public enum SkillTrigger { User, Agent }

/// <summary>
/// Agent Loop 的输出渲染策略接口。
/// AgentLoop 仅依赖此接口，不关心具体渲染实现（纯文本 / Rich UI）。
/// </summary>
public interface IAgentOutputRenderer
{
    /// <summary>
    /// LLM 调用开始（可用于显示 Spinner）。
    /// 返回的 IAsyncDisposable 在 Dispose 时自动停止 Spinner。
    /// </summary>
    IAsyncDisposable OnLlmCallStart();

    /// <summary>收到第一个 ThinkingDelta 时调用。</summary>
    void OnThinkingStart();

    /// <summary>收到 ThinkingDelta 增量文本。</summary>
    void OnThinkingDelta(string text);

    /// <summary>收到第一个 TextDelta 时调用。</summary>
    /// <param name="afterThinking">是否紧跟在思考块之后。</param>
    void OnTextStart(bool afterThinking);

    /// <summary>收到 TextDelta 增量文本。</summary>
    void OnTextDelta(string text);

    /// <summary>一次 LLM 响应的流式输出结束（TextDelta/ThinkingDelta 全部到达后）。</summary>
    /// <param name="hadOutput">是否有任何文本/思考输出。</param>
    void OnResponseEnd(bool hadOutput);

    /// <summary>开始执行工具调用。</summary>
    void OnToolCallStart(string toolName, string argsJson);

    /// <summary>工具调用执行完成。</summary>
    void OnToolCallComplete(string toolName, bool isError);

    /// <summary>LLM 调用出错。</summary>
    void OnError(string message);

    /// <summary>警告信息（如 MaxIterations 耗尽）。</summary>
    void OnWarning(string message);

    /// <summary>
    /// LLM 响应完成后报告 token 使用情况（用于状态栏等）。
    /// </summary>
    void OnTokenUsage(int inputTokens, int outputTokens) { }

    /// <summary>Skill 被激活时调用。</summary>
    void OnSkillActivated(string skillName, SkillTrigger trigger) { }

    /// <summary>Shell 预处理执行命令时调用（用于审计展示）。</summary>
    void OnShellPreprocess(string command) { }
}

/// <summary>空的 IAsyncDisposable 实现，用于不需要 Spinner 的场景。</summary>
public sealed class NullAsyncDisposable : IAsyncDisposable
{
    public static readonly NullAsyncDisposable Instance = new();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
