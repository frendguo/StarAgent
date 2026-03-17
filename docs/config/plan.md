# 规划：StarAgent 配置体系实现

## Context

StarAgent 当前使用单一 `appsettings.json` + 裸 `AddEnvironmentVariables()` 的简单配置模式。API Key 直接写在 appsettings.json 中（已进入 Git 历史，存在安全隐患）。需要按照 `docs/config/design.md` 的设计，实现分层配置加载和密钥隔离。

**本次范围**：结构化配置（settings.json 分层） + 密钥管理（credentials.json） + CLI 参数 + `--show-config` 诊断。
**排除**：指令系统（AGENTS.md）和记忆系统（MEMORY.md），后续单独实现。

---

## 1. 新增文件与命名空间

所有配置相关代码放在 `src/StarAgent/Configuration/`，命名空间 `StarAgent.Configuration`。

### 1.1 文件清单

| 文件 | 职责 |
|------|------|
| `StarAgentPaths.cs` | 路径常量 + `~` 展开辅助方法 |
| `ProjectRootDetector.cs` | 向上遍历目录树检测项目根 |
| `CredentialEntry.cs` | credentials.json 条目模型 |
| `CredentialProvider.cs` | 密钥发现与解析 |
| `ConfigSource.cs` | 配置来源枚举 + ConfigSourceInfo 记录 |
| `ConfigSourceTracker.cs` | 追踪每项配置值的来源 |
| `ConfigDiagnostics.cs` | `--show-config` 格式化输出 |
| `CliOptions.cs` | CLI 布尔开关（ShowConfig、Verbose 等） |
| `ToolsOptions.cs` | 工具配置容器（含 PowerShellToolOptions 内部类） |
| `ConfigurationPipeline.cs` | 核心管道：组装 ConfigurationBuilder、绑定 Options |

### 1.2 核心类 API 设计

#### StarAgentPaths（静态辅助类）

```csharp
public static class StarAgentPaths
{
    public const string GlobalDirName = ".staragent";
    public const string ProjectDirName = ".staragent";
    public const string SettingsFile = "settings.json";
    public const string LocalSettingsFile = "settings.local.json";
    public const string CredentialsFile = "credentials.json";

    // ~ 展开为 Environment.GetFolderPath(UserProfile)
    public static string GetGlobalDirectory()
        => Path.Combine(Environment.GetFolderPath(
               Environment.SpecialFolder.UserProfile), GlobalDirName);

    public static string GetGlobalSettingsPath()
        => Path.Combine(GetGlobalDirectory(), SettingsFile);

    public static string GetGlobalCredentialsPath()
        => Path.Combine(GetGlobalDirectory(), CredentialsFile);

    public static string GetLogDirectory()
        => Path.Combine(GetGlobalDirectory(), "logs");

    public static string GetProjectConfigDir(string projectRoot)
        => Path.Combine(projectRoot, ProjectDirName);

    public static string GetProjectSettingsPath(string projectRoot)
        => Path.Combine(GetProjectConfigDir(projectRoot), SettingsFile);

    public static string GetProjectLocalSettingsPath(string projectRoot)
        => Path.Combine(GetProjectConfigDir(projectRoot), LocalSettingsFile);

    public static string GetProjectCredentialsPath(string projectRoot)
        => Path.Combine(GetProjectConfigDir(projectRoot), CredentialsFile);
}
```

**~ 展开决策**：使用 `UserProfile`（即 `C:\Users\<user>`），不用 `ApplicationData`（`%APPDATA%`）。全局目录为 `~/.staragent/`，与 `~/.claude/`、`~/.codex/` 等行业约定一致。

**日志目录迁移**：从 `%APPDATA%\StarAgent\logs\` 迁移到 `~/.staragent/logs/`。项目未发布，无兼容负担。

#### ProjectRootDetector

```csharp
public static class ProjectRootDetector
{
    /// <summary>
    /// 从 startDir 向上遍历，找到第一个包含 .git/ 或 .staragent/ 的目录。
    /// 到达文件系统根仍未找到时返回 null。
    /// </summary>
    public static string? Detect(string startDirectory);
}
```

遍历逻辑：
1. 规范化路径：`Path.GetFullPath(startDir)`
2. 每层同时检查 `.git/` 和 `.staragent/` 是否存在（作为子目录）
3. **特殊情况**：如果检测到的项目根 == UserProfile 目录本身，返回 null（避免把 home 目录当作项目根——此时 `~/.staragent/` 既是全局又是项目，语义冲突）
4. 使用 `Environment.CurrentDirectory` 作为起点（不是 `AppContext.BaseDirectory`，后者指向 bin 目录）
5. 起点通过 `ConfigurationPipeline` 构造函数参数注入，方便测试

#### CredentialProvider

```csharp
public class CredentialProvider
{
    /// <param name="envVarResolver">
    ///     可选的环境变量查询委托，默认 Environment.GetEnvironmentVariable。
    ///     测试时注入 mock 避免环境污染。
    /// </param>
    public CredentialProvider(
        string? projectRoot,
        string globalConfigDir,
        ILogger? logger = null,
        Func<string, string?>? envVarResolver = null);

    /// <summary>解析指定 provider 的 API Key（三步 fallback）。</summary>
    public string? ResolveApiKey(string providerName);

    /// <summary>获取密钥来源描述（用于日志和 --show-config）。</summary>
    public string? GetKeySource(string providerName);

    /// <summary>检查项目 credentials.json 是否在 .gitignore 中。</summary>
    public bool IsProjectCredentialsGitignored(string projectRoot);
}
```

**密钥发现三步流程**：
```
1. credentials.json 中的 env_key → 读对应环境变量
   (项目级 credentials.json 优先于全局级)
2. 行业标准环境变量名
   (anthropic → ANTHROPIC_API_KEY, felo → FELO_API_KEY)
3. 返回 null — 由调用方决定是否报错
```

**credentials.json 解析**：用 `System.Text.Json` 的 `JsonDocument` 手动解析（动态键结构不适合 Configuration 绑定），允许 `//` 注释（`JsonCommentHandling.Skip`），解析失败记 warning 日志但不阻塞启动。

**gitignore 检查**：读取项目根的 `.gitignore` 文件，检查是否包含 `.staragent/credentials.json` 模式。简单的字符串包含检查即可（不需要完整的 gitignore 解析器），只用于输出安全提示。

#### ConfigSourceTracker + ConfigSource

```csharp
public enum ConfigSource
{
    Default,              // Options 类属性默认值
    GlobalSettings,       // ~/.staragent/settings.json
    ProjectSettings,      // .staragent/settings.json
    LocalSettings,        // .staragent/settings.local.json
    EnvironmentVariable,  // STARAGENT_* 环境变量
    CommandLine,          // CLI 参数
    Credential            // credentials.json → 环境变量
}

public record ConfigSourceInfo(
    string Key,           // 配置键（如 "llm.model"）
    string DisplayValue,  // 显示值（敏感值已掩码）
    ConfigSource Source,  // 来源类型
    string? SourceDetail  // 详细来源（文件路径 / 环境变量名 / CLI 参数名）
);

public class ConfigSourceTracker
{
    public void Track(string key, string value, ConfigSource source, string? detail = null);
    public ConfigSourceInfo? GetSource(string key);
    public IReadOnlyList<ConfigSourceInfo> GetAll();  // 按 key 排序
}
```

**来源追踪实现**：`Microsoft.Extensions.Configuration` 没有直接的 "哪个 Provider 贡献了哪个键" API。在 `ConfigurationPipeline.Build()` 之后，通过逆序遍历 `IConfigurationRoot.Providers`，对每个已知键调用 `provider.TryGet(key, out value)` 来判断实际生效的来源。最后注册的 Provider（最高优先级）如果能提供值，就是最终来源。

已知键列表通过反射自动生成：在 `Resolve<T>(sectionKey)` 调用时，枚举 `T` 的所有公开属性，拼接为 `sectionKey:PropertyName` 形式的配置路径，然后查询来源。这样新增 Options 属性时无需手动同步键列表。

```csharp
private IReadOnlyList<string> GetKeysFromOptions<T>(string sectionKey) where T : class, new()
{
    return typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Select(p => $"{sectionKey}:{p.Name}")
        .ToList();
}
```

对于嵌套 Options（如 `ToolsOptions.PowerShell`），递归展开子对象属性。简单类型（string、int、bool 等）作为叶子节点记录，复杂类型继续递归。

#### ConfigDiagnostics

```csharp
public static class ConfigDiagnostics
{
    /// <summary>格式化并输出 --show-config 诊断信息。</summary>
    public static void PrintConfig(
        ConfigSourceTracker tracker,
        CredentialProvider credentials,
        TextWriter output);

    /// <summary>掩码 API Key：保留前 3 位和后 4 位。</summary>
    public static string MaskApiKey(string apiKey);
}
```

输出到 `TextWriter`（纯文本），不依赖 Spectre.Console，因为 `--show-config` 后直接退出不需要 Rich UI：

```
StarAgent Configuration
========================
llm.provider        = Anthropic                [default]
llm.model           = claude-opus-4-6          [--model CLI]
llm.baseUrl         = https://cc2.069809.xyz   [~/.staragent/settings.json]
llm.maxTokens       = 8192                     [.staragent/settings.json]
llm.apiKey           = sk-****...5571           [env:ANTHROPIC_API_KEY]
agent.maxIterations  = 50                       [default]
agent.systemPrompt   = You are a helpful...     [default]
tools.ps.execPath    = (auto-detected)          [default]
tools.felo.baseUrl   = https://openapi.felo.ai  [default]
tools.felo.apiKey    = (not set)                [—]
```

#### CliOptions

```csharp
public class CliOptions
{
    public bool ShowConfig { get; set; }
    public bool Verbose { get; set; }
    // 以下两个为未来保留，本次实现占位
    public bool NoMemory { get; set; }
    public bool NoAgentsMd { get; set; }
}
```

#### ToolsOptions

```csharp
public class ToolsOptions
{
    public PowerShellToolOptions PowerShell { get; set; } = new();
}

public class PowerShellToolOptions
{
    public string ExecutablePath { get; set; } = "";
}
```

FeloOptions 保留在原位 `Tools/Web/FeloOptions.cs` 不动（详见第 2 节）。

#### ConfigurationPipeline

```csharp
public class ConfigurationPipeline
{
    public string? ProjectRoot { get; }
    public string GlobalConfigDirectory { get; }
    public IConfiguration Configuration { get; }
    public ConfigSourceTracker SourceTracker { get; }
    public CliOptions CliOptions { get; }

    /// <param name="args">Main 方法的 args。</param>
    /// <param name="workingDirectory">起始目录，默认 CWD，测试时注入。</param>
    /// <param name="globalDirectoryOverride">全局目录覆盖，测试时注入。</param>
    public ConfigurationPipeline(
        string[] args,
        string? workingDirectory = null,
        string? globalDirectoryOverride = null);

    /// <summary>绑定指定 section 到 Options 类。</summary>
    public T Resolve<T>(string sectionKey) where T : class, new()
        => Configuration.GetSection(sectionKey).Get<T>() ?? new T();
}
```

`workingDirectory` 和 `globalDirectoryOverride` 构造参数是核心测试策略——测试中传入临时目录，完全隔离于真实文件系统。

---

## 2. Options 类调整

### 2.1 LlmOptions — ApiKey 保留

```csharp
// src/StarAgent/LLM/LlmOptions.cs — 改动极小
public class LlmOptions
{
    public string Provider { get; set; } = "Anthropic";
    public string Model { get; set; } = "claude-sonnet-4-6";  // 去掉日期后缀
    public string ApiKey { get; set; } = "";   // 保留，由 CredentialProvider 注入
    public string BaseUrl { get; set; } = "";
    public int MaxTokens { get; set; } = 8192;
}
```

**为什么不从 LlmOptions 移除 ApiKey**：
- `AnthropicLlmClient(LlmOptions options)` 构造函数直接读 `options.ApiKey`
- `LlmClientFactory.Create(LlmOptions options)` 传入整个对象
- 移除 ApiKey 会级联修改这两个类的签名——改动链太长
- 保留属性但不从 settings.json 绑定（settings.json 中不放 apiKey），由 `CredentialProvider` 注入值

### 2.2 FeloOptions — 保留原位，ApiKey 保留

```csharp
// src/StarAgent/Tools/Web/FeloOptions.cs — 不改
```

绑定 section 从 `"Felo"` 变为 `"tools:felo"`。`FeloApiClient` 构造函数接受 `FeloOptions`，不需要改动。

### 2.3 AgentOptions — 不改

### 2.4 Section 名大小写

`Microsoft.Extensions.Configuration` 键名大小写不敏感。代码中统一使用 camelCase 字符串常量（`"llm"`、`"agent"`、`"tools:felo"`）。JSON 文件中用 camelCase，绑定到 PascalCase C# 属性自动生效。

### 2.5 新增 PowerShellToolOptions

当前 PowerShell 路径通过 `config["PowerShell:ExecutablePath"]` 裸读取。新方案绑定到 `ToolsOptions.PowerShell.ExecutablePath`，对应 JSON 路径 `tools.powershell.executablePath`。

---

## 3. ConfigurationBuilder 管道组装

### 3.1 分层注册（低 → 高优先级）

```csharp
var builder = new ConfigurationBuilder();

// 层 1：全局
builder.AddJsonFile(globalSettingsPath, optional: true, reloadOnChange: false);

// 层 2 + 3：项目 + 本地覆盖（仅 ProjectRoot != null 时）
if (ProjectRoot is not null)
{
    builder.AddJsonFile(projectSettingsPath, optional: true, reloadOnChange: false);
    builder.AddJsonFile(localSettingsPath, optional: true, reloadOnChange: false);
}

// 层 4：环境变量（STARAGENT_ 前缀，自动剥离）
builder.AddEnvironmentVariables("STARAGENT_");

// 层 5：CLI 参数
builder.AddCommandLine(remainingArgs, switchMappings);
```

- `optional: true` — 所有文件可选，保证零配置启动
- `reloadOnChange: false` — 控制台应用不需要热重载
- 环境变量 `STARAGENT_LLM__MODEL` 自动映射到 `llm:model`（前缀剥离 + `__` → `:` 转换）

### 3.2 新增 NuGet 包

```xml
<PackageReference Include="Microsoft.Extensions.Configuration.CommandLine" Version="10.0.*" />
```

### 3.3 CLI Switch Mappings

```csharp
private static readonly Dictionary<string, string> s_switchMappings = new()
{
    { "--model", "llm:model" },
    { "-m", "llm:model" },
    { "--max-tokens", "llm:maxTokens" },
    { "--max-iterations", "agent:maxIterations" },
    { "--system-prompt", "agent:systemPrompt" },
};
```

### 3.4 CLI 布尔开关预处理

`AddCommandLine` 不支持无值布尔开关，所以先手动提取再传 remainingArgs：

```csharp
CliOptions = ParseCliFlags(args, out var remainingArgs);

private static CliOptions ParseCliFlags(string[] args, out string[] remainingArgs)
{
    var cli = new CliOptions();
    var remaining = new List<string>();
    foreach (var arg in args)
    {
        switch (arg)
        {
            case "--show-config": cli.ShowConfig = true; break;
            case "--verbose" or "-v": cli.Verbose = true; break;
            case "--no-memory": cli.NoMemory = true; break;
            case "--no-agents-md": cli.NoAgentsMd = true; break;
            default: remaining.Add(arg); break;
        }
    }
    remainingArgs = remaining.ToArray();
    return cli;
}
```

### 3.5 JSON 注释支持

所有 settings.json 文件均支持 `//` 和 `/* */` 注释，与 credentials.json 的 `JsonCommentHandling.Skip` 保持一致。

实现方式：自定义 `AddJsonFileWithComments` 扩展方法，在 `JsonConfigurationSource` 上设置 `SerializerOptions = new() { ReadCommentHandling = JsonCommentHandling.Skip }`（.NET 9+ 支持）。

如果 JSON 解析仍然失败，catch `FormatException` 后输出文件路径 + 友好提示。

---

## 4. credentials.json 解析细节

### 4.1 文件结构

```json
{
  "anthropic": { "env_key": "ANTHROPIC_API_KEY" },
  "felo": { "env_key": "FELO_API_KEY" }
}
```

### 4.2 加载逻辑

用 `JsonDocument.Parse` 手动解析，允许注释（`JsonCommentHandling.Skip`）。`catch (JsonException)` 记 warning 返回空字典，不阻塞启动。

### 4.3 行业标准环境变量名映射

```csharp
private static string? GetStandardEnvKey(string provider) => provider.ToLowerInvariant() switch
{
    "anthropic" => "ANTHROPIC_API_KEY",
    "felo" => "FELO_API_KEY",
    "openai" => "OPENAI_API_KEY",  // 预留
    _ => null
};
```

### 4.4 CredentialEntry

```csharp
internal record CredentialEntry(string ProviderName, string EnvKey, string SourceFile);
```

---

## 5. Program.cs 重构

### 5.1 新启动流程

```
Step 1   构建 ConfigurationPipeline（检测项目根 + 加载分层配置 + 解析 CLI）
Step 2   检查 --show-config → 打印诊断并退出
Step 3   绑定 Options（LlmOptions、AgentOptions、ToolsOptions、FeloOptions）
Step 4   创建 CredentialProvider → 注入 API Key 到 Options
Step 5   验证必需密钥（Anthropic）→ 缺失则报错退出 + 安全警告检查
Step 6   PowerShell 发现
Step 7   创建 LoggerFactory（日志路径迁到 ~/.staragent/logs/）
Step 8   创建 LLM 客户端
Step 9   注册工具
Step 10  启动 AgentLoop
```

### 5.2 需要移除的旧代码

| 旧代码 | 替代方式 |
|--------|----------|
| `ConfigurationBuilder().AddJsonFile("appsettings.json")` | `new ConfigurationPipeline(args)` |
| `config.GetSection("LLM").Get<LlmOptions>()` | `pipeline.Resolve<LlmOptions>("llm")` |
| `config.GetSection("Agent").Get<AgentOptions>()` | `pipeline.Resolve<AgentOptions>("agent")` |
| `config.GetSection("Felo").Get<FeloOptions>()` | `pipeline.Resolve<FeloOptions>("tools:felo")` |
| `config["PowerShell:ExecutablePath"]` 裸读取 | `pipeline.Resolve<ToolsOptions>("tools").PowerShell.ExecutablePath` |
| 手动 API Key if/else 优先级逻辑（L24-L44） | `credentialProvider.ResolveApiKey("anthropic")` |
| 手动 Felo ApiKey 环境变量 fallback（L97-L100） | `credentialProvider.ResolveApiKey("felo")` |
| `var appDataPath = ...GetFolderPath(ApplicationData)` | `StarAgentPaths.GetLogDirectory()` |

### 5.3 不需要独立 Bootstrapper 类

`ConfigurationPipeline` + `CredentialProvider` 已封装核心逻辑，Program.cs top-level statements 编排即可。

---

## 6. appsettings.json 移除

- 直接删除 `src/StarAgent/appsettings.json`
- 从 `.csproj` 移除 `<Content Include="appsettings.json"><CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory></Content>`
- Logging 配置迁到 settings.json 的 `logging` 节（键名大小写不敏感，camelCase 正常工作）
- 安全：当前 appsettings.json 含明文 API Key 且已提交 Git，建议迁移后轮换密钥

---

## 7. .gitignore 更新

在文件末尾添加：

```gitignore
# StarAgent - local configuration (do not commit)
.staragent/settings.local.json
.staragent/credentials.json
```

不 gitignore 整个 `.staragent/`，因为 `.staragent/settings.json` 需要版本控制。

---

## 8. 错误处理策略

| 场景 | 处理方式 |
|------|----------|
| settings.json JSON 无效 | catch `FormatException`，输出文件路径 + 友好提示 |
| credentials.json JSON 无效 | 记 warning 日志，返回空字典，不阻塞启动 |
| env_key 指向不存在的环境变量 | 不报错，继续 fallback |
| 必需密钥缺失（Anthropic） | 输出错误 + 修复指引（设环境变量或创建 credentials.json） |
| 可选密钥缺失（Felo） | 记 warning 日志，跳过 web 工具注册 |
| 文件 IO 异常（锁/权限） | 记 warning 日志，跳过该配置源 |
| credentials.json 不在 .gitignore | 输出安全警告 |

---

## 9. 首次运行体验

- **零配置启动**：只需 `ANTHROPIC_API_KEY` 环境变量，不需任何目录或文件
- **自动创建**：仅 `~/.staragent/logs/` 在启动时自动创建（日志必需）。不创建 settings.json/credentials.json 模板
- **渐进提示**：`--show-config` 输出时若 `~/.staragent/` 不存在，附提示 "Create ~/.staragent/settings.json for persistent global configuration."

---

## 10. 测试策略

### 10.1 新增测试文件

| 文件 | 覆盖内容 |
|------|----------|
| `tests/StarAgent.Tests/Configuration/StarAgentPathsTests.cs` | 路径拼接、UserProfile 展开 |
| `tests/StarAgent.Tests/Configuration/ProjectRootDetectorTests.cs` | 向上遍历、边界情况 |
| `tests/StarAgent.Tests/Configuration/CredentialProviderTests.cs` | 三步 fallback、JSON 解析、来源报告 |
| `tests/StarAgent.Tests/Configuration/ConfigurationPipelineTests.cs` | 分层合并、Resolve 绑定、CLI 覆盖 |
| `tests/StarAgent.Tests/Configuration/ConfigDiagnosticsTests.cs` | MaskApiKey、格式化输出 |

### 10.2 文件系统隔离

所有需要文件系统的测试使用临时目录 + IDisposable 清理。`ConfigurationPipeline` 通过 `workingDirectory` 和 `globalDirectoryOverride` 构造参数注入临时路径。

### 10.3 环境变量隔离

`CredentialProvider` 通过 `Func<string, string?>` 参数注入查询委托，测试中不需要设置真实环境变量：

```csharp
var provider = new CredentialProvider(projectRoot, globalDir,
    envVarResolver: name => name == "MY_KEY" ? "test-value" : null);
```

`ConfigurationPipeline` 的 `AddEnvironmentVariables("STARAGENT_")` 无法注入，但 `STARAGENT_` 前缀冲突概率极低。必要时测试中 set/cleanup。

### 10.4 关键测试用例

**ProjectRootDetectorTests**：
- 从 `project/src/deep/` 向上找到 `project/.git/`
- `.staragent/` 作为备选标记
- 到根目录仍未找到 → null
- 检测到 home 目录本身 → 返回 null

**CredentialProviderTests**：
- 项目级 credentials.json → 解析成功
- 全局级 fallback
- 行业标准环境变量名 fallback
- 项目级覆盖全局级同名 provider
- JSON 畸形 → 不崩溃
- env_key 指向不存在的变量 → 继续 fallback

**ConfigurationPipelineTests**：
- 只有全局配置时正确加载
- 全局 + 项目正确合并（项目覆盖同名键，保留全局独有键）
- settings.local.json 覆盖 settings.json
- CLI `--model` 覆盖一切
- 所有文件缺失 → 使用默认值
- Resolve\<LlmOptions\> camelCase 绑定到 PascalCase 属性

### 10.5 现有测试不受影响

AgentLoop 单元/集成测试全部通过 `new AgentOptions { ... }` 直接创建 Options，不依赖配置管道，无需修改。

---

## 11. 涉及修改的文件汇总

### 新建

- `src/StarAgent/Configuration/StarAgentPaths.cs`
- `src/StarAgent/Configuration/ProjectRootDetector.cs`
- `src/StarAgent/Configuration/CredentialEntry.cs`
- `src/StarAgent/Configuration/CredentialProvider.cs`
- `src/StarAgent/Configuration/ConfigSource.cs`
- `src/StarAgent/Configuration/ConfigSourceTracker.cs`
- `src/StarAgent/Configuration/ConfigDiagnostics.cs`
- `src/StarAgent/Configuration/CliOptions.cs`
- `src/StarAgent/Configuration/ToolsOptions.cs`
- `src/StarAgent/Configuration/ConfigurationPipeline.cs`
- `tests/StarAgent.Tests/Configuration/StarAgentPathsTests.cs`
- `tests/StarAgent.Tests/Configuration/ProjectRootDetectorTests.cs`
- `tests/StarAgent.Tests/Configuration/CredentialProviderTests.cs`
- `tests/StarAgent.Tests/Configuration/ConfigurationPipelineTests.cs`
- `tests/StarAgent.Tests/Configuration/ConfigDiagnosticsTests.cs`

### 修改

- `src/StarAgent/Program.cs` — 完全重构启动流程
- `src/StarAgent/StarAgent.csproj` — 添加 CommandLine 包，移除 appsettings CopyToOutput
- `src/StarAgent/LLM/LlmOptions.cs` — Model 默认值去掉日期后缀
- `.gitignore` — 添加 `.staragent/settings.local.json` 和 `.staragent/credentials.json`

### 删除

- `src/StarAgent/appsettings.json`

---

## 12. 验证方式

1. **单元测试**：`dotnet test tests/StarAgent.Tests` — 所有新增 Configuration 测试通过
2. **全部测试**：`dotnet test` — 现有 AgentLoop 单元/集成测试不被破坏
3. **零配置启动**：设置 `ANTHROPIC_API_KEY` 环境变量后 `dotnet run --project src/StarAgent` — 正常启动
4. **--show-config**：`dotnet run --project src/StarAgent -- --show-config` — 输出配置诊断并退出
5. **CLI 覆盖**：`dotnet run --project src/StarAgent -- --model claude-opus-4-6` — 模型被 CLI 覆盖
6. **分层合并**：创建 `~/.staragent/settings.json` 和 `.staragent/settings.json`，验证合并行为
7. **credentials.json**：创建 `~/.staragent/credentials.json` 设置 env_key，验证密钥解析
