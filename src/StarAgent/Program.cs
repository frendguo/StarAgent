using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using StarAgent.AgentLoop;
using StarAgent.LLM;
using StarAgent.Tools;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

// 加载配置
var configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

// 绑定配置
var llmOptions = config.GetSection("LLM").Get<LlmOptions>() ?? new LlmOptions();
var agentOptions = config.GetSection("Agent").Get<AgentOptions>() ?? new AgentOptions();

// API Key 优先级: appsettings.json > 环境变量 ANTHROPIC_API_KEY
string apiKeySource;
if (!string.IsNullOrEmpty(llmOptions.ApiKey))
{
    apiKeySource = $"appsettings.json ({configPath})";
}
else
{
    var envApiKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
    if (!string.IsNullOrEmpty(envApiKey))
    {
        llmOptions.ApiKey = envApiKey;
        apiKeySource = "环境变量 ANTHROPIC_API_KEY";
    }
    else
    {
        Console.Error.WriteLine("Error: API Key not configured.");
        Console.Error.WriteLine("Please set the ANTHROPIC_API_KEY environment variable or configure it in appsettings.json.");
        return 1;
    }
}

// PowerShell 发现
var psConfiguredPath = config["PowerShell:ExecutablePath"];
string psPath;
string psVersion;
try
{
    psPath = PowerShellDiscovery.Resolve(string.IsNullOrEmpty(psConfiguredPath) ? null : psConfiguredPath);
    psVersion = PowerShellDiscovery.GetVersion(psPath);
}
catch (FileNotFoundException ex)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}

// 构建 LoggerFactory
var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
var logFilePath = Path.Combine(appDataPath, "StarAgent", "logs", "staragent-.log");

using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder.AddConfiguration(config.GetSection("Logging"));
    builder.AddConsole();
    builder.AddFile(logFilePath);
});

// 创建 LLM 客户端
IChatClient chatClient;
try
{
    chatClient = LlmClientFactory.Create(llmOptions, loggerFactory.CreateLogger(typeof(LlmClientFactory).FullName!));
}
catch (NotSupportedException ex)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}

// 注册工具
var toolRegistry = new ToolRegistry(loggerFactory.CreateLogger<ToolRegistry>());
toolRegistry.Register(new ExecutePowerShellTool(string.IsNullOrEmpty(psConfiguredPath) ? null : psConfiguredPath));
toolRegistry.Register(new ReadFileTool());
toolRegistry.Register(new WriteFileTool());
toolRegistry.Register(new ListFilesTool());

// 创建用户界面
var ui = new ConsoleUserInterface();

// 欢迎信息
var startupLogger = loggerFactory.CreateLogger("StarAgent.Startup");
startupLogger.LogInformation("API Key 来源: {ApiKeySource}", apiKeySource);
startupLogger.LogInformation("BaseUrl: {BaseUrl}", string.IsNullOrEmpty(llmOptions.BaseUrl) ? "(默认)" : llmOptions.BaseUrl);

Console.WriteLine("=== StarAgent ===");
Console.WriteLine($"LLM Provider: {llmOptions.Provider}");
Console.WriteLine($"Model: {llmOptions.Model}");
Console.WriteLine($"API Key 来源: {apiKeySource}");
Console.WriteLine($"PowerShell: {psPath} (v{psVersion})");
Console.WriteLine($"Available tools: {string.Join(", ", toolRegistry.GetAll().Select(t => t.Name))}");
Console.WriteLine("Type 'exit' or 'quit' to exit, or press Ctrl+C.");
Console.WriteLine();

// 创建 Agent Loop
var agent = new StarAgent.AgentLoop.AgentLoop(chatClient, toolRegistry, agentOptions, llmOptions, ui,
    loggerFactory.CreateLogger<StarAgent.AgentLoop.AgentLoop>());

// Ctrl+C 优雅退出
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
    Console.WriteLine("\nExiting...");
};

// 运行
try
{
    await agent.RunAsync(cts.Token);
}
catch (HttpRequestException ex)
{
    Console.Error.WriteLine($"Network error: {ex.Message}");
    return 1;
}
catch (OperationCanceledException)
{
    // Ctrl+C — normal exit
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Unexpected error: {ex}");
    return 1;
}

return 0;
