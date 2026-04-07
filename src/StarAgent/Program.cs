using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using StarAgent.AgentLoop;
using StarAgent.LLM;
using StarAgent.Skills;
using StarAgent.Tools;
using StarAgent.Tools.Web;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

// 加载配置
var configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

// 工作目录 = 启动 exe 时的当前目录
var workingDirectory = Environment.CurrentDirectory;

// 绑定配置
var llmOptions = config.GetSection("LLM").Get<LlmOptions>() ?? new LlmOptions();
var agentOptions = config.GetSection("Agent").Get<AgentOptions>() ?? new AgentOptions();

// 将工作目录注入 System Prompt
agentOptions.SystemPrompt += $"\n\nWorking directory: {workingDirectory}";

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
ILlmClient llmClient;
try
{
    llmClient = LlmClientFactory.Create(llmOptions, loggerFactory.CreateLogger<StarAgent.LLM.AnthropicLlmClient>());
}
catch (NotSupportedException ex)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}

// 启动日志
var startupLogger = loggerFactory.CreateLogger("StarAgent.Startup");

// 注册工具
var toolRegistry = new ToolRegistry(loggerFactory.CreateLogger<ToolRegistry>());
toolRegistry.Register(new ExecutePowerShellTool(string.IsNullOrEmpty(psConfiguredPath) ? null : psConfiguredPath));
toolRegistry.Register(new ReadFileTool());
toolRegistry.Register(new WriteFileTool());
toolRegistry.Register(new ListFilesTool());

// Felo Web 工具（可选，需要 FELO_API_KEY）
FeloApiClient? feloClient = null;
var feloOptions = config.GetSection("Felo").Get<FeloOptions>() ?? new FeloOptions();
if (string.IsNullOrEmpty(feloOptions.ApiKey))
{
    feloOptions.ApiKey = Environment.GetEnvironmentVariable("FELO_API_KEY");
}
if (!string.IsNullOrEmpty(feloOptions.ApiKey))
{
    feloClient = new FeloApiClient(feloOptions);
    toolRegistry.Register(new WebSearchTool(feloClient));
    toolRegistry.Register(new XSearchTweetsTool(feloClient));
    toolRegistry.Register(new XUserInfoTool(feloClient));
    toolRegistry.Register(new WebFetchTool(feloClient, feloOptions));
    startupLogger.LogInformation("Felo web tools registered (API Key configured)");
}
else
{
    startupLogger.LogWarning("Felo API Key not configured, web search tools disabled");
}

// 创建用户界面和渲染器
var ui = new ConsoleUserInterface();
var renderer = new SpectreRenderer();

// === Skill 系统初始化 ===
var skillsOptions = config.GetSection("Skills").Get<SkillsOptions>() ?? new SkillsOptions();
ISkillRegistry? skillRegistry = null;
ISkillRenderer? skillRenderer = null;

if (skillsOptions.Enabled)
{
    var shellExecutor = new PowerShellExecutor(
        psPath, workingDirectory,
        loggerFactory.CreateLogger<PowerShellExecutor>());
    var skillParser = new SkillParser();
    skillRenderer = new SkillRenderer(
        shellExecutor, skillsOptions, renderer,
        loggerFactory.CreateLogger<SkillRenderer>());
    skillRegistry = new SkillRegistry(
        skillParser,
        loggerFactory.CreateLogger<SkillRegistry>());

    // 扫描（顺序无关，优先级由 SkillSource 数值决定）
    skillRegistry.ScanDirectory(
        Path.Combine(workingDirectory, skillsOptions.ProjectSkillsPath),
        SkillSource.Project);
    skillRegistry.ScanDirectory(
        Path.Combine(appDataPath, "StarAgent", "skills"),
        SkillSource.User);

    // 注册 activate_skill 工具
    toolRegistry.Register(new ActivateSkillTool(
        skillRegistry, skillRenderer, renderer,
        loggerFactory.CreateLogger<ActivateSkillTool>()));

    startupLogger.LogInformation("Skill system enabled, {Count} skills loaded",
        skillRegistry.GetAll().Count);
}

// 欢迎信息
startupLogger.LogInformation("API Key 来源: {ApiKeySource}", apiKeySource);
startupLogger.LogInformation("BaseUrl: {BaseUrl}", string.IsNullOrEmpty(llmOptions.BaseUrl) ? "(默认)" : llmOptions.BaseUrl);

renderer.RenderStartupInfo(
    llmOptions.Provider,
    llmOptions.Model,
    apiKeySource,
    psPath,
    psVersion,
    workingDirectory,
    toolRegistry.GetAll().Select(t => t.Name));

// 创建 Agent Loop
var agent = new StarAgent.AgentLoop.AgentLoop(llmClient, toolRegistry, agentOptions, llmOptions, ui, renderer,
    loggerFactory.CreateLogger<StarAgent.AgentLoop.AgentLoop>(),
    skillRegistry, skillRenderer, skillsOptions);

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
finally
{
    feloClient?.Dispose();
}

return 0;
