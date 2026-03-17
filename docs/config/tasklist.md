# 任务列表：StarAgent 配置体系实现

基于 `docs/config/plan.md` 拆分，共 8 个任务，6 个执行阶段。

---

## 依赖关系图

```
阶段 1（并行）          阶段 2              阶段 3（并行）       阶段 4          阶段 5        阶段 6
┌────────────┐       ┌────────────┐      ┌────────────┐    ┌────────────┐  ┌────────────┐  ┌────────────┐
│ #1 基础     │──────►│ #3 密钥     │─────►│ #5 诊断     │───►│ #6 重构     │─►│ #7 清理     │─►│ #8 验证     │
│ 模型类      │  ┌──►│ Provider   │  ┌─►│ 输出        │    │ Program   │  │ 旧配置      │  │ 端到端      │
└────────────┘  │   └────────────┘  │  └────────────┘    └────────────┘  └────────────┘  └────────────┘
     │          │                    │        ▲                 ▲
     ▼          │                    │        │                 │
┌────────────┐  │   ┌────────────┐  │        │                 │
│ #1 ────────┼──┼──►│ #4 管道     │──┘────────┘─────────────────┘
│            │  │   │ Pipeline   │
└────────────┘  │   └────────────┘
                │        ▲
┌────────────┐  │        │
│ #2 项目根   │──┘────────┘
│ Detector   │
└────────────┘
```

---

## 任务总览

| # | 任务 | 依赖 | 验证方式 | 状态 |
|---|------|------|----------|------|
| 1 | 创建基础模型类 + StarAgentPaths 测试 | — | `dotnet test --filter StarAgentPathsTests` | ⬜ |
| 2 | 实现 ProjectRootDetector + 测试 | — | `dotnet test --filter ProjectRootDetectorTests` | ⬜ |
| 3 | 实现 CredentialProvider + 测试 | #1 | `dotnet test --filter CredentialProviderTests` | ⬜ |
| 4 | 实现 ConfigSourceTracker + ConfigurationPipeline + 测试 | #1, #2 | `dotnet test --filter ConfigurationPipelineTests` | ⬜ |
| 5 | 实现 ConfigDiagnostics (--show-config) + 测试 | #3, #4 | `dotnet test --filter ConfigDiagnosticsTests` | ⬜ |
| 6 | 重构 Program.cs + 修改 Options 类 | #3, #4, #5 | `dotnet build` | ⬜ |
| 7 | 清理旧配置 + 更新 .csproj + .gitignore | #6 | `dotnet build` + 旧文件不存在 | ⬜ |
| 8 | 全量测试 + 端到端验证 | #7 | `dotnet test` + 手动场景 | ⬜ |

---

## Task #1：创建基础模型类 + StarAgentPaths 单元测试

**阶段**：1（无依赖，可与 #2 并行）

**范围**：创建 `src/StarAgent/Configuration/` 目录下的基础类型，均为无复杂逻辑的 POCO/record/enum/静态类。

**新建文件**：
- `src/StarAgent/Configuration/StarAgentPaths.cs` — 路径常量 + `~` 展开辅助方法（UserProfile），全局目录 `~/.staragent/`，日志目录 `~/.staragent/logs/`
- `src/StarAgent/Configuration/ConfigSource.cs` — `ConfigSource` 枚举（Default/GlobalSettings/ProjectSettings/LocalSettings/EnvironmentVariable/CommandLine/Credential）+ `ConfigSourceInfo` record
- `src/StarAgent/Configuration/CredentialEntry.cs` — `internal record CredentialEntry(string ProviderName, string EnvKey, string SourceFile)`
- `src/StarAgent/Configuration/CliOptions.cs` — ShowConfig/Verbose/NoMemory/NoAgentsMd 布尔开关
- `src/StarAgent/Configuration/ToolsOptions.cs` — 含 `PowerShellToolOptions` 内部类（ExecutablePath 属性）

**测试**：
- `tests/StarAgent.Tests/Configuration/StarAgentPathsTests.cs` — 路径拼接正确性、UserProfile 展开

**验证**：`dotnet test --filter StarAgentPathsTests` 全部通过

---

## Task #2：实现 ProjectRootDetector + 单元测试

**阶段**：1（无依赖，可与 #1 并行）

**范围**：实现项目根目录检测器，从指定目录向上遍历目录树。

**新建文件**：
- `src/StarAgent/Configuration/ProjectRootDetector.cs` — 静态类，`Detect(string startDirectory)` 方法
- `tests/StarAgent.Tests/Configuration/ProjectRootDetectorTests.cs`

**遍历逻辑**：
1. `Path.GetFullPath(startDir)` 规范化路径
2. 每层同时检查 `.git/` 和 `.staragent/` 子目录是否存在
3. 若检测到项目根 == UserProfile 目录本身 → 返回 null（避免 home 目录语义冲突）
4. 到达文件系统根仍未找到 → 返回 null

**关键测试用例**：
- 从 `project/src/deep/` 向上找到 `project/.git/` ✓
- `.staragent/` 作为备选标记 ✓
- 到根目录仍未找到 → null ✓
- 检测到 home 目录本身 → null ✓

**测试隔离**：使用临时目录 + IDisposable 清理

**验证**：`dotnet test --filter ProjectRootDetectorTests` 全部通过

---

## Task #3：实现 CredentialProvider + 单元测试

**阶段**：2（依赖 #1）

**范围**：实现密钥发现与解析，三步 fallback 机制。

**新建文件**：
- `src/StarAgent/Configuration/CredentialProvider.cs`
- `tests/StarAgent.Tests/Configuration/CredentialProviderTests.cs`

**CredentialProvider API**：
```csharp
public CredentialProvider(string? projectRoot, string globalConfigDir, ILogger? logger = null, Func<string, string?>? envVarResolver = null);
public string? ResolveApiKey(string providerName);  // 三步 fallback
public string? GetKeySource(string providerName);   // 来源描述
public bool IsProjectCredentialsGitignored(string projectRoot);
```

**密钥发现三步流程**：
1. credentials.json 的 `env_key` → 读对应环境变量（项目级优先于全局级）
2. 行业标准环境变量名（anthropic→ANTHROPIC_API_KEY, felo→FELO_API_KEY）
3. 返回 null

**credentials.json 解析**：`JsonDocument.Parse` 手动解析，允许 `//` 注释（`JsonCommentHandling.Skip`），解析失败记 warning 不阻塞。

**环境变量隔离**：通过 `Func<string, string?>` 构造参数注入，测试中无需设置真实环境变量。

**关键测试用例**：
- 项目级 credentials.json 解析成功 ✓
- 全局级 fallback ✓
- 行业标准环境变量名 fallback ✓
- 项目级覆盖全局级同名 provider ✓
- JSON 畸形 → 不崩溃 ✓
- env_key 指向不存在的变量 → 继续 fallback ✓
- gitignore 检查 ✓

**验证**：`dotnet test --filter CredentialProviderTests` 全部通过

---

## Task #4：实现 ConfigSourceTracker + ConfigurationPipeline + 测试

**阶段**：2-3（依赖 #1, #2）

**范围**：实现配置来源追踪和核心配置管道。

**新建文件**：
- `src/StarAgent/Configuration/ConfigSourceTracker.cs` — Track/GetSource/GetAll 方法
- `src/StarAgent/Configuration/ConfigurationPipeline.cs` — 核心管道，组装 ConfigurationBuilder、绑定 Options
- `tests/StarAgent.Tests/Configuration/ConfigurationPipelineTests.cs`

**NuGet 包新增**：
- `Microsoft.Extensions.Configuration.CommandLine` Version="10.0.*"（添加到 StarAgent.csproj）

**ConfigurationPipeline 分层注册（低→高优先级）**：
1. 全局 `~/.staragent/settings.json`
2. 项目 `.staragent/settings.json`（仅 ProjectRoot != null）
3. 项目 `.staragent/settings.local.json`（仅 ProjectRoot != null）
4. 环境变量 `STARAGENT_` 前缀
5. CLI 参数（通过 switch mappings: --model→llm:model, -m→llm:model, --max-tokens→llm:maxTokens 等）

**CLI 布尔开关预处理**：`ParseCliFlags(args, out remainingArgs)` 手动提取 --show-config/--verbose/-v/--no-memory/--no-agents-md。

**来源追踪实现**：Build 后逆序遍历 `IConfigurationRoot.Providers`，对每个已知键调用 `provider.TryGet()` 判断生效来源。已知键通过反射自 Options 类型自动生成。

**关键测试用例**：
- 只有全局配置时正确加载 ✓
- 全局 + 项目正确合并（项目覆盖同名键，保留全局独有键）✓
- settings.local.json 覆盖 settings.json ✓
- CLI `--model` 覆盖一切 ✓
- 所有文件缺失 → 使用默认值 ✓
- Resolve\<LlmOptions\> camelCase 绑定到 PascalCase 属性 ✓

**测试隔离**：通过 `workingDirectory` 和 `globalDirectoryOverride` 构造参数注入临时路径。

**验证**：`dotnet test --filter ConfigurationPipelineTests` 全部通过

---

## Task #5：实现 ConfigDiagnostics (--show-config) + 测试

**阶段**：3（依赖 #3, #4）

**范围**：实现 `--show-config` 诊断输出格式化。

**新建文件**：
- `src/StarAgent/Configuration/ConfigDiagnostics.cs`
- `tests/StarAgent.Tests/Configuration/ConfigDiagnosticsTests.cs`

**ConfigDiagnostics API**：
```csharp
public static void PrintConfig(ConfigSourceTracker tracker, CredentialProvider credentials, TextWriter output);
public static string MaskApiKey(string apiKey);  // 保留前 3 位和后 4 位
```

**输出格式**（纯文本，不依赖 Spectre.Console）：
```
StarAgent Configuration
========================
llm.provider        = Anthropic                [default]
llm.model           = claude-opus-4-6          [--model CLI]
llm.apiKey           = sk-****...5571           [env:ANTHROPIC_API_KEY]
...
```

**若 `~/.staragent/` 不存在**：附提示 "Create ~/.staragent/settings.json for persistent global configuration."

**测试用例**：
- MaskApiKey 正确掩码 ✓
- MaskApiKey 处理短 key / 空 key ✓
- PrintConfig 格式化输出符合预期 ✓
- 敏感值已掩码 ✓

**验证**：`dotnet test --filter ConfigDiagnosticsTests` 全部通过

---

## Task #6：重构 Program.cs 启动流程 + 修改 Options 类

**阶段**：4（依赖 #3, #4, #5）

**范围**：将 Program.cs 从旧的 appsettings.json 单文件配置切换到新的 ConfigurationPipeline，同时调整相关 Options 类。

**修改 LlmOptions.cs**：
- `Model` 默认值从 `"claude-sonnet-4-6-20250514"` 改为 `"claude-sonnet-4-6"`（去掉日期后缀）
- `ApiKey` 属性保留（由 CredentialProvider 注入值）

**重构 Program.cs — 新启动流程**：
```
Step 1  构建 ConfigurationPipeline（检测项目根 + 加载分层配置 + 解析 CLI）
Step 2  检查 --show-config → 打印诊断并退出
Step 3  绑定 Options（LlmOptions, AgentOptions, ToolsOptions, FeloOptions）
Step 4  创建 CredentialProvider → 注入 API Key 到 LlmOptions 和 FeloOptions
Step 5  验证必需密钥（Anthropic）→ 缺失则报错退出 + 安全警告检查
Step 6  PowerShell 发现（从 ToolsOptions.PowerShell.ExecutablePath 读取）
Step 7  创建 LoggerFactory（日志路径迁到 ~/.staragent/logs/）
Step 8  创建 LLM 客户端
Step 9  注册工具
Step 10 启动 AgentLoop
```

**需要移除的旧代码**：

| 旧代码 | 替代 |
|--------|------|
| `AddJsonFile("appsettings.json")` | `new ConfigurationPipeline(args)` |
| `config.GetSection("LLM").Get<LlmOptions>()` | `pipeline.Resolve<LlmOptions>("llm")` |
| `config.GetSection("Agent").Get<AgentOptions>()` | `pipeline.Resolve<AgentOptions>("agent")` |
| `config.GetSection("Felo").Get<FeloOptions>()` | `pipeline.Resolve<FeloOptions>("tools:felo")` |
| `config["PowerShell:ExecutablePath"]` | `pipeline.Resolve<ToolsOptions>("tools").PowerShell.ExecutablePath` |
| 手动 API Key if/else 逻辑（L24-L44）| `credentialProvider.ResolveApiKey("anthropic")` |
| 手动 Felo ApiKey fallback（L97-L100）| `credentialProvider.ResolveApiKey("felo")` |
| `GetFolderPath(ApplicationData)` 日志路径 | `StarAgentPaths.GetLogDirectory()` |

**验证**：`dotnet build` 成功编译，无错误

---

## Task #7：清理旧配置 + 更新 .csproj + 更新 .gitignore

**阶段**：5（依赖 #6）

**范围**：移除旧的 appsettings.json 配置方式，完成项目文件和 gitignore 更新。

**删除文件**：
- `src/StarAgent/appsettings.json`

**修改 StarAgent.csproj**：
- 移除 `<Content Include="appsettings.json"><CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory></Content>` 项
- 确认 `Microsoft.Extensions.Configuration.CommandLine` 包已在 Task #4 中添加

**修改 .gitignore**：
在文件末尾添加：
```gitignore
# StarAgent - local configuration (do not commit)
.staragent/settings.local.json
.staragent/credentials.json
```
注意：不 gitignore 整个 `.staragent/`，因为 `.staragent/settings.json` 需要版本控制。

**Logging 配置迁移**：原 appsettings.json 中的 Logging 配置迁到 settings.json 的 `logging` 节。

**验证**：`dotnet build` 成功 + `src/StarAgent/appsettings.json` 不存在

---

## Task #8：全量测试 + 端到端验证

**阶段**：6（依赖 #7）

**范围**：运行所有测试确保无回归，执行手动验证场景。

**自动化验证**：
1. `dotnet test tests/StarAgent.Tests` — 所有新增 Configuration 测试通过
2. `dotnet test` — 现有 AgentLoop/Tools 单元测试 + 集成测试不被破坏

**手动验证场景**：
1. **零配置启动**：仅设 `ANTHROPIC_API_KEY` 环境变量 → `dotnet run --project src/StarAgent` 正常启动
2. **--show-config**：`dotnet run --project src/StarAgent -- --show-config` → 输出配置诊断并退出
3. **CLI 覆盖**：`dotnet run --project src/StarAgent -- --model claude-opus-4-6` → 模型被 CLI 覆盖
4. **分层合并**：创建 `~/.staragent/settings.json` 和 `.staragent/settings.json`，验证合并行为
5. **credentials.json**：创建 `~/.staragent/credentials.json` 设置 env_key，验证密钥解析

**回归检查重点**：
- AgentLoop 单元/集成测试全部通过（它们通过 `new AgentOptions { ... }` 创建 Options，不依赖配置管道）
- LlmClientFactory 测试不受影响
- Tool 测试不受影响

**验证**：所有测试绿色 + 手动场景全部通过

---

## 涉及文件汇总

### 新建（10 个源文件 + 5 个测试文件）

| 文件 | 所属任务 |
|------|----------|
| `src/StarAgent/Configuration/StarAgentPaths.cs` | #1 |
| `src/StarAgent/Configuration/ConfigSource.cs` | #1 |
| `src/StarAgent/Configuration/CredentialEntry.cs` | #1 |
| `src/StarAgent/Configuration/CliOptions.cs` | #1 |
| `src/StarAgent/Configuration/ToolsOptions.cs` | #1 |
| `src/StarAgent/Configuration/ProjectRootDetector.cs` | #2 |
| `src/StarAgent/Configuration/CredentialProvider.cs` | #3 |
| `src/StarAgent/Configuration/ConfigSourceTracker.cs` | #4 |
| `src/StarAgent/Configuration/ConfigurationPipeline.cs` | #4 |
| `src/StarAgent/Configuration/ConfigDiagnostics.cs` | #5 |
| `tests/StarAgent.Tests/Configuration/StarAgentPathsTests.cs` | #1 |
| `tests/StarAgent.Tests/Configuration/ProjectRootDetectorTests.cs` | #2 |
| `tests/StarAgent.Tests/Configuration/CredentialProviderTests.cs` | #3 |
| `tests/StarAgent.Tests/Configuration/ConfigurationPipelineTests.cs` | #4 |
| `tests/StarAgent.Tests/Configuration/ConfigDiagnosticsTests.cs` | #5 |

### 修改（4 个文件）

| 文件 | 所属任务 | 改动 |
|------|----------|------|
| `src/StarAgent/Program.cs` | #6 | 完全重构启动流程 |
| `src/StarAgent/LLM/LlmOptions.cs` | #6 | Model 默认值去掉日期后缀 |
| `src/StarAgent/StarAgent.csproj` | #4, #7 | 添加 CommandLine 包 + 移除 appsettings CopyToOutput |
| `.gitignore` | #7 | 添加 .staragent/ 排除规则 |

### 删除（1 个文件）

| 文件 | 所属任务 |
|------|----------|
| `src/StarAgent/appsettings.json` | #7 |
