using StarAgent.AgentLoop;

namespace StarAgent.IntegrationTests.Fixtures;

public class TestUserInterface : IUserInterface
{
    private readonly Queue<string?> _inputs;
    private readonly List<string> _outputLines = new();

    public TestUserInterface(params string?[] inputs)
    {
        _inputs = new Queue<string?>(inputs);
    }

    public Task<string?> ReadInputAsync(string prompt = "> ", CancellationToken ct = default)
        => Task.FromResult(_inputs.Count > 0 ? _inputs.Dequeue() : (string?)null);

    public void WriteLine(string message) => _outputLines.Add(message);
    public void Write(string message) => _outputLines.Add(message);

    public IReadOnlyList<string> OutputLines => _outputLines;

    public bool OutputContains(string text)
        => _outputLines.Any(line => line.Contains(text));
}
