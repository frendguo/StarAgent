using StarAgent.AgentLoop;

namespace StarAgent.IntegrationTests.Fixtures;

/// <summary>
/// 集成测试用的渲染器。装饰 PlainTextRenderer，在转发输出的同时记录事件调用。
/// </summary>
public class FakeOutputRenderer : IAgentOutputRenderer
{
    private readonly PlainTextRenderer _inner;
    private readonly List<string> _events = new();

    public FakeOutputRenderer(IUserInterface ui)
    {
        _inner = new PlainTextRenderer(ui);
    }

    public IReadOnlyList<string> Events => _events;

    public IAsyncDisposable OnLlmCallStart()
    {
        _events.Add("LlmCallStart");
        return _inner.OnLlmCallStart();
    }

    public void OnThinkingStart()
    {
        _events.Add("ThinkingStart");
        _inner.OnThinkingStart();
    }

    public void OnThinkingDelta(string text)
    {
        _events.Add($"ThinkingDelta:{text}");
        _inner.OnThinkingDelta(text);
    }

    public void OnTextStart(bool afterThinking)
    {
        _events.Add($"TextStart:afterThinking={afterThinking}");
        _inner.OnTextStart(afterThinking);
    }

    public void OnTextDelta(string text)
    {
        _events.Add($"TextDelta:{text}");
        _inner.OnTextDelta(text);
    }

    public void OnResponseEnd(bool hadOutput)
    {
        _events.Add($"ResponseEnd:hadOutput={hadOutput}");
        _inner.OnResponseEnd(hadOutput);
    }

    public void OnToolCallStart(string toolName, string argsJson)
    {
        _events.Add($"ToolCallStart:{toolName}");
        _inner.OnToolCallStart(toolName, argsJson);
    }

    public void OnToolCallComplete(string toolName, bool isError)
    {
        _events.Add($"ToolCallComplete:{toolName}:isError={isError}");
        _inner.OnToolCallComplete(toolName, isError);
    }

    public void OnError(string message)
    {
        _events.Add($"Error:{message}");
        _inner.OnError(message);
    }

    public void OnWarning(string message)
    {
        _events.Add($"Warning:{message}");
        _inner.OnWarning(message);
    }

    public void OnSkillActivated(string skillName, SkillTrigger trigger)
    {
        _events.Add($"SkillActivated:{skillName}:{trigger}");
        ((IAgentOutputRenderer)_inner).OnSkillActivated(skillName, trigger);
    }

    public void OnShellPreprocess(string command)
    {
        _events.Add($"ShellPreprocess:{command}");
        ((IAgentOutputRenderer)_inner).OnShellPreprocess(command);
    }
}
