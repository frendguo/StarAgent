using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using StarAgent.AgentLoop;
using StarAgent.LLM;
using StarAgent.Tools;
using StarAgent.Tools.Web;
using StarAgent.TUI;
using Terminal.Gui.App;
using Terminal.Gui.Input;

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

// 日志路径
var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
var logFilePath = Path.Combine(appDataPath, "StarAgent", "logs", "staragent-.log");

// 环境检测：决定使用 TUI 还是 Plain 模式
var forcePlain = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STARAGEN_PLAIN"))
    || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SSH_CONNECTION"))
    || Console.IsOutputRedirected
    || Console.IsInputRedirected;

// ---- 公共初始化 ----

ILoggerFactory CreateLoggerFactory(bool includeConsole)
{
    return LoggerFactory.Create(builder =>
    {
        builder.AddConfiguration(config.GetSection("Logging"));
        if (includeConsole) builder.AddConsole();
        builder.AddFile(logFilePath);
    });
}

ToolRegistry CreateToolRegistry(ILoggerFactory lf)
{
    var registry = new ToolRegistry(lf.CreateLogger<ToolRegistry>());
    registry.Register(new ExecutePowerShellTool(string.IsNullOrEmpty(psConfiguredPath) ? null : psConfiguredPath));
    registry.Register(new ReadFileTool());
    registry.Register(new WriteFileTool());
    registry.Register(new ListFilesTool());
    return registry;
}

FeloApiClient? RegisterFeloTools(ToolRegistry registry, ILoggerFactory lf)
{
    var options = config.GetSection("Felo").Get<FeloOptions>() ?? new FeloOptions();
    if (string.IsNullOrEmpty(options.ApiKey))
    {
        options.ApiKey = Environment.GetEnvironmentVariable("FELO_API_KEY");
    }
    if (!string.IsNullOrEmpty(options.ApiKey))
    {
        var client = new FeloApiClient(options);
        registry.Register(new WebSearchTool(client));
        registry.Register(new XSearchTweetsTool(client));
        registry.Register(new XUserInfoTool(client));
        registry.Register(new WebFetchTool(client, options));
        lf.CreateLogger("StarAgent.Startup").LogInformation("Felo web tools registered (API Key configured)");
        return client;
    }
    lf.CreateLogger("StarAgent.Startup").LogWarning("Felo API Key not configured, web search tools disabled");
    return null;
}

string BuildStartupInfoText(IEnumerable<string> toolNames)
{
    return $"StarAgent v0.1.0\n" +
           $"Provider: {llmOptions.Provider}\n" +
           $"Model: {llmOptions.Model}\n" +
           $"API Key: {apiKeySource}\n" +
           $"PowerShell: {psPath} (v{psVersion})\n" +
           $"Tools: {string.Join(", ", toolNames)}\n" +
           $"Type 'exit' or 'quit' to exit, or press Ctrl+C.";
}

if (forcePlain)
{
    return await RunPlainMode();
}
else
{
    return await RunTuiMode();
}

// ---- Plain 模式 ----
async Task<int> RunPlainMode()
{
    using var loggerFactory = CreateLoggerFactory(includeConsole: true);

    ILlmClient llmClient;
    try
    {
        llmClient = LlmClientFactory.Create(llmOptions, loggerFactory.CreateLogger<AnthropicLlmClient>());
    }
    catch (NotSupportedException ex)
    {
        Console.Error.WriteLine($"Error: {ex.Message}");
        return 1;
    }

    var startupLogger = loggerFactory.CreateLogger("StarAgent.Startup");
    startupLogger.LogInformation("API Key 来源: {ApiKeySource}", apiKeySource);
    startupLogger.LogInformation("BaseUrl: {BaseUrl}", string.IsNullOrEmpty(llmOptions.BaseUrl) ? "(默认)" : llmOptions.BaseUrl);

    var toolRegistry = CreateToolRegistry(loggerFactory);
    var feloClient = RegisterFeloTools(toolRegistry, loggerFactory);

    try
    {
        var ui = new ConsoleUserInterface();
        var renderer = new PlainTextRenderer(ui);

        Console.WriteLine(BuildStartupInfoText(toolRegistry.GetAll().Select(t => t.Name)));
        Console.WriteLine();

        var agent = new StarAgent.AgentLoop.AgentLoop(llmClient, toolRegistry, agentOptions, llmOptions, ui, renderer,
            loggerFactory.CreateLogger<StarAgent.AgentLoop.AgentLoop>());

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
            Console.WriteLine("\nExiting...");
        };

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
    }
    finally
    {
        feloClient?.Dispose();
    }
}

// ---- TUI 模式 ----
async Task<int> RunTuiMode()
{
    using var loggerFactory = CreateLoggerFactory(includeConsole: false);

    ILlmClient llmClient;
    try
    {
        llmClient = LlmClientFactory.Create(llmOptions, loggerFactory.CreateLogger<AnthropicLlmClient>());
    }
    catch (NotSupportedException ex)
    {
        Console.Error.WriteLine($"Error: {ex.Message}");
        return 1;
    }

    var startupLogger = loggerFactory.CreateLogger("StarAgent.Startup");
    startupLogger.LogInformation("API Key 来源: {ApiKeySource}", apiKeySource);
    startupLogger.LogInformation("BaseUrl: {BaseUrl}", string.IsNullOrEmpty(llmOptions.BaseUrl) ? "(默认)" : llmOptions.BaseUrl);
    startupLogger.LogInformation("Mode: TUI");

    var toolRegistry = CreateToolRegistry(loggerFactory);
    var feloClient = RegisterFeloTools(toolRegistry, loggerFactory);

    IApplication? app = null;
    try
    {
        app = Application.Create().Init();
    }
    catch (Exception ex)
    {
        startupLogger.LogWarning(ex, "Terminal.Gui Init failed, falling back to Plain mode");
        app?.Dispose();
        feloClient?.Dispose();
        return await RunPlainMode();
    }

    try
    {
        app.Keyboard.QuitKey = Key.Q.WithCtrl;

        var channelUi = new ChannelUserInterface();
        var renderer = new TerminalGuiRenderer();

        var agent = new StarAgent.AgentLoop.AgentLoop(llmClient, toolRegistry, agentOptions, llmOptions, channelUi, renderer,
            loggerFactory.CreateLogger<StarAgent.AgentLoop.AgentLoop>());

        using var cts = new CancellationTokenSource();
        using var mainView = new MainView();

        renderer.BindViews(
            mainView.OutputArea,
            text => mainView.UpdateStatusBar(text),
            enabled => mainView.SetInputEnabled(enabled));

        mainView.SetInputSubmitHandler(input => channelUi.SubmitInput(input));
        mainView.OutputArea.AppendStartupInfo(
            BuildStartupInfoText(toolRegistry.GetAll().Select(t => t.Name)));

        renderer.InitializeStatusBar(llmOptions.Model, "v0.1.0");

        mainView.StartAgentLoop(ct => agent.RunAsync(ct), cts.Token);

        app.Run(mainView);

        channelUi.Complete();
        cts.Cancel();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Unexpected error: {ex}");
        return 1;
    }
    finally
    {
        app.Dispose();
        feloClient?.Dispose();
    }

    return 0;
}
