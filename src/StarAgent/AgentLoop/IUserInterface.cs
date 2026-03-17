namespace StarAgent.AgentLoop;

public interface IUserInterface
{
    Task<string?> ReadInputAsync(string prompt = "> ", CancellationToken ct = default);
    void WriteLine(string message);
    void Write(string message);
}

public class ConsoleUserInterface : IUserInterface
{
    public Task<string?> ReadInputAsync(string prompt = "> ", CancellationToken ct = default)
    {
        Console.Write(prompt);
        return Task.FromResult(Console.ReadLine());
    }

    public void WriteLine(string message) => Console.WriteLine(message);
    public void Write(string message) => Console.Write(message);
}
