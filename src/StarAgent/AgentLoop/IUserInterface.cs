namespace StarAgent.AgentLoop;

public interface IUserInterface
{
    string? ReadInput(string prompt = "> ");
    void WriteLine(string message);
    void Write(string message);
}

public class ConsoleUserInterface : IUserInterface
{
    public string? ReadInput(string prompt = "> ")
    {
        Console.Write(prompt);
        return Console.ReadLine();
    }

    public void WriteLine(string message) => Console.WriteLine(message);
    public void Write(string message) => Console.Write(message);
}
