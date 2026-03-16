# StarAgent - 实现任务清单

> 基于 [plan.md](./plan.md) 拆分的可执行任务清单，每个任务对应一个可独立完成的实现单元。
>
> **状态图例**：`[ ]` 待开始 · `[~]` 进行中 · `[x]` 已完成 · `[-]` 跳过/取消

---

## 进度总览

| Phase | 描述 | 任务数 | 完成 | 状态 |
|-------|------|--------|------|------|
| 1 | 项目骨架搭建 | 8 | 8 | [x] |
| 2 | 工具系统 | 14 | 14 | [x] |
| 3 | LLM 客户端集成 | 4 | 4 | [x] |
| 4 | Agent Loop 核心 | 7 | 7 | [x] |
| 5 | 入口与整合 | 6 | 6 | [x] |
| 6 | 单元测试 | 12 | 12 | [x] |
| **合计** | | **51** | **51** | [x] |

---

## Phase 1：项目骨架搭建

### 1.1 创建解决方案与项目

- [x] **T-1.1.0** 创建 `.gitignore` 和 `global.json`
  - `.gitignore`: 使用 `dotnet new gitignore` 生成标准模板
  - `global.json`: 锁定 SDK 版本，如 `{ "sdk": { "version": "10.0.100", "rollForward": "latestFeature" } }`
  - 产出: `.gitignore`, `global.json`

- [x] **T-1.1.1** 创建解决方案文件 `StarAgent.sln`
  - 命令: `dotnet new sln -n StarAgent`
  - 产出: `StarAgent.sln`

- [x] **T-1.1.2** 创建控制台项目 `src/StarAgent`
  - 命令: `dotnet new console -n StarAgent -o src/StarAgent --framework net10.0`
  - 确认 `TargetFramework` 为 `net10.0`
  - 将项目添加到解决方案: `dotnet sln add src/StarAgent/StarAgent.csproj`
  - 产出: `src/StarAgent/StarAgent.csproj`, `src/StarAgent/Program.cs`

- [x] **T-1.1.3** 添加 NuGet 包引用
  - `Anthropic` 12.8.0
  - `Microsoft.Extensions.AI` 10.3.0
  - `Microsoft.Extensions.Configuration` 10.0.*
  - `Microsoft.Extensions.Configuration.Json` 10.0.*
  - `Microsoft.Extensions.Configuration.EnvironmentVariables` 10.0.*
  - `Microsoft.Extensions.Configuration.Binder` 10.0.*
  - `System.Text.Json` 10.0.3（显式引用，避免与运行时版本冲突）
  - 验证: `dotnet restore` 成功

- [x] **T-1.1.4** 验证项目编译
  - `dotnet build` 编译通过，无 error，无 warning
  - `dotnet run --project src/StarAgent` 能启动并退出

### 1.2 配置管理

- [x] **T-1.2.1** 创建 `appsettings.json`
  - 位置: `src/StarAgent/appsettings.json`
  - 内容: LLM 配置节 (`Provider`, `Model`: `claude-sonnet-4-6-20250514`, `ApiKey`, `MaxTokens`)
  - 内容: Agent 配置节 (`MaxIterations`, `SystemPrompt`)
  - 设置 `CopyToOutputDirectory: PreserveNewest`

- [x] **T-1.2.2** 创建配置 POCO 类
  - 文件: `src/StarAgent/LLM/LlmOptions.cs`
    - 属性: `Provider` (string), `Model` (string), `ApiKey` (string), `MaxTokens` (int)
  - 文件: `src/StarAgent/AgentLoop/AgentOptions.cs`
    - 属性: `MaxIterations` (int, 默认 50), `SystemPrompt` (string)

- [x] **T-1.2.3** 在 `Program.cs` 中接入配置加载
  - 使用 `ConfigurationBuilder` 加载 `appsettings.json` + 环境变量
  - API Key 优先级: 环境变量 `ANTHROPIC_API_KEY` > `appsettings.json` 中的值
  - 绑定 `LlmOptions` 和 `AgentOptions`
  - 验证: 启动时打印 `Provider` 和 `Model` 确认配置已加载

**Phase 1 验收检查点：**
- [x] `dotnet build` 零 error 零 warning
- [x] `dotnet run` 启动后能读取并打印配置信息
- [x] 设置环境变量 `ANTHROPIC_API_KEY=test` 后能被读取

---

## Phase 2：工具系统

### 2.1 工具框架

- [x] **T-2.1.1** 定义 `ITool` 接口
  - 文件: `src/StarAgent/Tools/ITool.cs`
  - 成员:
    - `string Name { get; }` — 工具名称（如 `execute_powershell`）
    - `string Description { get; }` — 工具描述（供 LLM 理解用途）
    - `JsonElement ParameterSchema { get; }` — 参数 JSON Schema
    - `Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct)` — 执行方法
  - 注意: 参数类型使用 `IDictionary<string, object?>` 而非 `JsonElement`，与 MEAI 的 `FunctionCallContent.Arguments` 类型一致

- [x] **T-2.1.2** 定义 `ToolResult` 记录
  - 文件: `src/StarAgent/Tools/ToolResult.cs`
  - 定义: `public record ToolResult(string Content, bool IsError = false)`

- [x] **T-2.1.3** 实现 `ToolRegistry`
  - 文件: `src/StarAgent/Tools/ToolRegistry.cs`
  - 方法:
    - `void Register(ITool tool)` — 注册工具，重名抛异常
    - `ITool? GetTool(string name)` — 按名称查找工具
    - `IReadOnlyList<ITool> GetAll()` — 获取所有已注册工具
    - `Task<ToolResult> ExecuteAsync(string name, IDictionary<string, object?> parameters, CancellationToken ct)` — 查找并执行工具，未找到返回 `IsError=true`
  - 注意: `ExecuteAsync` 参数类型与 `FunctionCallContent.Arguments` 一致

### 2.2 ExecutePowerShellTool

- [x] **T-2.2.0** 实现 PowerShell 可执行文件发现逻辑
  - 优先查找 `pwsh.exe`（PowerShell 7+），找不到时 fallback 到 `powershell.exe`（Windows PowerShell 5.1）
  - 支持通过 `appsettings.json` 的 `PowerShell:ExecutablePath` 配置项覆盖
  - 实现为独立的静态方法或小型 helper 类，供 `ExecutePowerShellTool` 调用

- [x] **T-2.2.1** 实现 `ExecutePowerShellTool`
  - 文件: `src/StarAgent/Tools/ExecutePowerShellTool.cs`
  - 参数: `command` (必填), `workingDirectory` (可选), `timeout` (可选, 默认 120000ms)
  - 实现要点:
    - 使用 `-EncodedCommand`（Base64 编码）代替 `-Command`，避免特殊字符转义问题：
      ```csharp
      var encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
      ```
    - 完整的 `ProcessStartInfo` 模板：
      ```csharp
      var psi = new ProcessStartInfo
      {
          FileName = resolvedPowerShellPath,
          Arguments = $"-NoProfile -NonInteractive -EncodedCommand {encodedCommand}",
          UseShellExecute = false,
          CreateNoWindow = true,
          RedirectStandardOutput = true,
          RedirectStandardError = true,
          StandardOutputEncoding = Encoding.UTF8,
          StandardErrorEncoding = Encoding.UTF8,
          WorkingDirectory = workingDirectory ?? Environment.CurrentDirectory
      };
      ```
    - 异步读取 stdout 和 stderr（使用 `ReadToEndAsync`，避免死锁）
    - 超时处理: 超时后使用 `process.Kill(entireProcessTree: true)` 终止整个进程树
    - 返回格式: 包含 stdout、stderr（如有）、退出码
    - `IsError`: 退出码非 0 时设为 `true`

### 2.3 ReadFileTool

- [x] **T-2.3.1** 实现 `ReadFileTool`
  - 文件: `src/StarAgent/Tools/ReadFileTool.cs`
  - 参数: `path` (必填), `offset` (可选, 从 1 开始), `limit` (可选)
  - 实现要点:
    - 使用 `FileStream` + `FileShare.ReadWrite` 读取，避免因文件被其他进程占用而失败：
      ```csharp
      await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
      using var reader = new StreamReader(fs, Encoding.UTF8);
      ```
    - 路径解析: 相对路径基于当前工作目录
    - 应用 offset/limit 截取行范围
    - 输出格式: 每行带行号前缀，如 `   1\tline content`
    - 错误处理: 文件不存在 → `IsError=true` + 友好消息
    - 错误处理: `IOException`（文件锁等）→ `IsError=true` + 友好消息（如"文件正在被其他进程使用"）
    - 错误处理: 路径为目录 → `IsError=true`

### 2.4 WriteFileTool

- [x] **T-2.4.1** 实现 `WriteFileTool`
  - 文件: `src/StarAgent/Tools/WriteFileTool.cs`
  - 参数: `path` (必填), `content` (必填)
  - 实现要点:
    - 路径解析: 相对路径基于当前工作目录
    - 父目录不存在时自动创建 (`Directory.CreateDirectory`)
    - 显式使用无 BOM 的 UTF-8 编码：
      ```csharp
      var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
      await File.WriteAllTextAsync(path, content, utf8NoBom);
      ```
    - 返回信息: 写入字节数、行数、绝对路径
    - 错误处理: `IOException`（文件锁等）→ `IsError=true` + 友好消息
    - 错误处理: 路径非法、权限不足 → `IsError=true`

### 2.5 ListFilesTool

- [x] **T-2.5.1** 实现 `ListFilesTool`
  - 文件: `src/StarAgent/Tools/ListFilesTool.cs`
  - 参数: `path` (必填), `pattern` (可选, 默认 `*`), `recursive` (可选, 默认 `false`)
  - 实现要点:
    - 使用 `Directory.EnumerateFileSystemEntries` + `SearchOption`
    - 应用 pattern 过滤
    - 输出格式: 每行一个条目，`[DIR]  dirname` 或 `[FILE] filename`
    - 上限保护: 最多返回 500 个条目，超出时提示截断
    - 错误处理: 目录不存在 → `IsError=true`

### 2.6 工具集成验证

- [x] **T-2.6.1** 编写手动验证代码
  - 在 `Program.cs` 中临时添加代码，依次调用 4 个工具验证执行结果
  - 验证每个工具的正常、异常路径
  - 验证完成后移除临时代码

**Phase 2 验收检查点：**
- [x] 4 个工具各自独立可执行，返回结果格式正确
- [x] ToolRegistry 注册/查找/执行流程完整
- [x] PowerShell 工具超时控制生效（Kill 整个进程树）
- [x] 文件工具对不存在的路径返回友好错误
- [x] PowerShell 发现逻辑正确（pwsh → powershell fallback）

---

## Phase 3：LLM 客户端集成

### 3.1 客户端工厂

- [x] **T-3.1.1** 实现 `LlmClientFactory`
  - 文件: `src/StarAgent/LLM/LlmClientFactory.cs`
  - 方法: `static IChatClient Create(LlmOptions options)`
  - Anthropic 分支: `new AnthropicClient(options.ApiKey).AsIChatClient(options.Model)`
  - 初始阶段仅支持 Anthropic，代码中注释说明未来扩展方式
  - 未知 Provider 抛出 `NotSupportedException`

### 3.2 工具定义转换

- [x] **T-3.2.1** 实现 `ToolAIFunction` 适配器 + `ToolRegistry.GetAITools()`
  - 文件: `src/StarAgent/Tools/ToolAIFunction.cs`
  - 继承 `AIFunction`，将 `ITool` 包装为 MEAI 的 `AIFunction`
  - 实现 `Metadata` 属性（从 `ITool` 构建 `AIFunctionMetadata`）
  - 实现 `InvokeCoreAsync`（将 MEAI 参数转为 `IDictionary` 后调用 `ITool.ExecuteAsync`）
  - 在 `ToolRegistry` 中添加 `GetAITools()` 方法，遍历所有工具创建 `ToolAIFunction` 实例
  - 注意: 不使用 `AIFunctionFactory.Create`，原因见 plan.md 设计决策第 5 点
  - 依赖: T-2.1.1（ITool 接口）、T-2.1.3（ToolRegistry）

### 3.3 连通性验证

- [x] **T-3.3.1** 编写 LLM 连通测试代码
  - 在 `Program.cs` 中临时添加: 创建 `IChatClient` 并发送 "hello" 消息
  - 验证能收到 Claude 的响应文本
  - 验证完成后移除临时代码

- [x] **T-3.3.2** 验证工具定义被 LLM 接受
  - 在 `ChatOptions.Tools` 中传入 `GetAITools()` 的结果
  - 发送 "列出当前目录的文件" 等消息
  - 验证 LLM 响应中包含工具调用请求（即使暂不执行）

**Phase 3 验收检查点：**
- [x] `LlmClientFactory.Create()` 返回可用的 `IChatClient`
- [x] 简单对话可收到 LLM 响应
- [x] 工具定义能被传入 `ChatOptions` 且 LLM 能识别

---

## Phase 4：Agent Loop 核心

### 4.0 用户界面抽象

- [x] **T-4.0.1** 定义 `IUserInterface` 接口 + `ConsoleUserInterface` 实现
  - 文件: `src/StarAgent/AgentLoop/IUserInterface.cs`
  - `IUserInterface` 接口:
    - `string? ReadInput(string prompt = "> ")` — 显示提示符并读取用户输入
    - `void WriteLine(string message)` — 输出一行文本
    - `void Write(string message)` — 输出文本（不换行）
  - `ConsoleUserInterface` 实现: 基于 `Console` 的默认实现
  - 目的: AgentLoop 通过接口接收 I/O，不直接使用 Console，便于测试

### 4.1 对话历史

- [x] **T-4.1.1** 实现 `ConversationHistory`
  - 文件: `src/StarAgent/AgentLoop/ConversationHistory.cs`
  - 构造函数: 接收 `systemPrompt` 字符串
  - 方法:
    - `void AddUserMessage(string content)` — 添加用户消息
    - `void AddResponse(ChatResponse response)` — 使用 `_messages.AddMessages(response)` 扩展方法添加助手响应
    - `void AddToolResults(IList<AIContent> resultContents)` — 添加工具结果，构建 `new ChatMessage(ChatRole.Tool, resultContents)`
    - `IList<ChatMessage> GetMessages()` — 返回完整消息列表（system + 历史）
    - `void Clear()` — 清空历史（保留 system prompt）
  - 注意:
    - 使用 MEAI 的 `AddMessages` 扩展方法处理助手响应
    - 工具结果使用 `FunctionResultContent(callId, result)` 构建
    - 工具结果消息的 Role 为 `ChatRole.Tool`

### 4.2 Agent Loop 主循环

- [x] **T-4.2.1** 实现 `AgentLoop` 类骨架
  - 文件: `src/StarAgent/AgentLoop/AgentLoop.cs`
  - 构造函数: 接收 `IChatClient`, `ToolRegistry`, `AgentOptions`, `IUserInterface`
  - 内部持有 `ConversationHistory` 实例
  - 公开方法: `async Task RunAsync(CancellationToken ct)`

- [x] **T-4.2.2** 实现 `RunAsync` 完整循环
  - 外层循环 — 用户输入读取:
    - `while (!ct.IsCancellationRequested)` 循环
    - 通过 `IUserInterface.ReadInput()` 读取用户输入（不直接使用 Console）
    - 处理退出: `null`（Ctrl+C/EOF）, `"exit"`, `"quit"` → 退出循环
    - 空输入 → 跳过，继续等待
  - 内层循环 — LLM 交互与工具调用:
    - 调用 `IChatClient.GetResponseAsync(_history.GetMessages(), chatOptions, ct)`
    - `ChatOptions` 传递 `Tools` 和 `MaxOutputTokens`
    - 将助手响应添加到历史: `_history.AddResponse(response)`
    - 提取工具调用: `response.Messages[^1].Contents.OfType<FunctionCallContent>().ToList()`
    - 无工具调用 → 输出文本，退出内循环
    - 有工具调用 → 逐个执行:
      - 使用 `toolCall.Arguments`（`IDictionary<string, object?>`）传递参数
      - 使用 `new FunctionResultContent(toolCall.CallId, result.Content)` 构建结果
      - 将结果通过 `_history.AddToolResults()` 添加到历史
    - 迭代计数器 + `MaxIterations` 防护
    - MaxIterations 耗尽时通过 `IUserInterface.WriteLine` 通知用户

- [x] **T-4.2.5** 实现响应输出格式化
  - 提取 LLM 响应中的文本内容
  - 通过 `IUserInterface.WriteLine` 输出
  - 如果响应同时包含文本和工具调用，先输出文本再执行工具

**Phase 4 验收检查点：**
- [x] 输入文本问题，LLM 回复纯文本
- [x] 输入需要工具的请求，LLM 调用工具并基于结果回答
- [x] 单次请求可触发多轮工具调用
- [x] `MaxIterations` 防护有效
- [x] 多轮对话上下文保持

---

## Phase 5：入口与整合

### 5.1 Program.cs 整合

- [x] **T-5.1.1** 编写最终版 `Program.cs`
  - 设置 `Console.OutputEncoding = Encoding.UTF8` 和 `Console.InputEncoding = Encoding.UTF8`
  - 加载配置（`ConfigurationBuilder`）
  - 创建 `IChatClient`（`LlmClientFactory`）
  - 创建并注册 4 个工具到 `ToolRegistry`
  - 创建 `ConsoleUserInterface` 实例
  - 创建 `AgentLoop` 实例（传入 `IUserInterface`）
  - 设置 `Ctrl+C` 处理（`CancellationTokenSource`）
  - 调用 `agent.RunAsync(cts.Token)`

- [x] **T-5.1.2** 添加启动时欢迎信息
  - 打印应用名称、版本
  - 打印当前 LLM Provider 和 Model
  - 显示当前 PowerShell 版本和路径（通过发现逻辑获取）
  - 打印可用工具列表
  - 打印退出提示（exit/quit/Ctrl+C）

### 5.2 错误处理

- [x] **T-5.2.1** 添加顶层异常处理
  - `try/catch` 包裹 `RunAsync`
  - API Key 未配置时的友好提示
  - 网络错误（`HttpRequestException`）的友好提示
  - API 错误（401/403/429 等）的友好提示
  - 未知异常打印堆栈信息

- [x] **T-5.2.2** 添加 `Ctrl+C` 优雅退出
  - `Console.CancelKeyPress` 事件处理
  - 设置 `e.Cancel = true` 防止进程立即终止
  - 触发 `CancellationToken` 取消
  - Ctrl+C 时先终止正在运行的 PowerShell 子进程，再退出 Agent Loop
  - 打印 "正在退出..." 提示

### 5.3 端到端验证

- [x] **T-5.3.1** 端到端测试场景 1 — 纯对话
  - 输入: "你好，你是谁？"
  - 预期: LLM 返回自我介绍，不调用任何工具

- [x] **T-5.3.2** 端到端测试场景 2 — PowerShell 工具
  - 输入: "用 PowerShell 查看当前系统的 CPU 信息"
  - 预期: Agent 调用 `execute_powershell`，执行相关命令，基于结果回答

**Phase 5 验收检查点：**
- [x] `dotnet run` 完整启动流程无错误
- [x] 欢迎信息显示正确（含 PowerShell 版本和路径）
- [x] 纯对话和工具调用场景均正常
- [x] Ctrl+C 优雅退出（先终止子进程）
- [x] API Key 缺失时有友好提示

---

## Phase 6：单元测试

### 6.1 测试项目搭建

- [x] **T-6.1.1** 创建测试项目
  - 命令: `dotnet new xunit3 -n StarAgent.Tests -o tests/StarAgent.Tests --framework net10.0`
  - 项目 `OutputType` 设为 `Exe`（xUnit v3 要求）
  - 添加到解决方案: `dotnet sln add tests/StarAgent.Tests/StarAgent.Tests.csproj`
  - 添加项目引用: `dotnet add tests/StarAgent.Tests reference src/StarAgent/StarAgent.csproj`
  - 添加 NuGet 包:
    ```xml
    <PackageReference Include="xunit.v3" Version="3.2.2" />
    <PackageReference Include="NSubstitute" Version="5.*" />
    ```
  - 验证: `dotnet test` 能运行（默认示例测试通过）

### 6.2 工具测试

- [x] **T-6.2.1** `ExecutePowerShellToolTests`
  - 文件: `tests/StarAgent.Tests/Tools/ExecutePowerShellToolTests.cs`
  - 测试用例:
    - `Should_Execute_Simple_Command` — `Write-Output "hello"` → 输出含 "hello"
    - `Should_Return_NonZero_ExitCode_On_Error` — 错误命令 → `IsError=true`
    - `Should_Timeout_LongRunning_Command` — `Start-Sleep 30` + 5 秒超时 → 超时错误
    - `Should_Capture_Stderr` — `Write-Error "oops"` → 输出含 stderr
    - `Should_Use_WorkingDirectory` — 指定临时目录 → `Get-Location` 返回该目录
    - `Should_Output_Chinese_Characters` — 执行含中文输出命令 → 验证 UTF-8 编码正确
    - `Should_Kill_Entire_Process_Tree` — 验证超时时整个进程树被终止
    - `Should_Fallback_To_PowerShell_When_Pwsh_Unavailable` — fallback 逻辑验证
  - 注意: 添加 pwsh 可用性跳过条件（如 `pwsh` 不存在时跳过需要 pwsh 的特定测试）

- [x] **T-6.2.2** `ReadFileToolTests`
  - 文件: `tests/StarAgent.Tests/Tools/ReadFileToolTests.cs`
  - 使用临时文件夹（`Path.GetTempPath()`）
  - 测试用例:
    - `Should_Read_Existing_File` — 写入已知内容 → 读取验证
    - `Should_Return_Error_For_Missing_File` — 不存在路径 → `IsError=true`
    - `Should_Support_Offset_And_Limit` — 10 行文件，offset=3 limit=2 → 返回第 3-4 行
    - `Should_Show_Line_Numbers` — 输出包含行号格式

- [x] **T-6.2.3** `WriteFileToolTests`
  - 文件: `tests/StarAgent.Tests/Tools/WriteFileToolTests.cs`
  - 测试用例:
    - `Should_Write_New_File` — 写入后读取验证内容一致
    - `Should_Overwrite_Existing_File` — 先写 A 再写 B → 内容为 B
    - `Should_Create_Parent_Directories` — 嵌套路径 → 目录自动创建
    - `Should_Report_Write_Info` — 返回的 Content 包含字节数/行数信息

- [x] **T-6.2.4** `ListFilesToolTests`
  - 文件: `tests/StarAgent.Tests/Tools/ListFilesToolTests.cs`
  - 测试用例:
    - `Should_List_Directory_Contents` — 含文件和子目录的临时目录 → 列举正确
    - `Should_Distinguish_Files_And_Dirs` — 输出中文件带 `[FILE]`，目录带 `[DIR]`
    - `Should_Support_Pattern_Filter` — 只匹配 `*.txt` → 只返回 txt 文件
    - `Should_Return_Error_For_Missing_Dir` — 不存在目录 → `IsError=true`

### 6.3 ToolRegistry 测试

- [x] **T-6.3.1** `ToolRegistryTests`
  - 文件: `tests/StarAgent.Tests/Tools/ToolRegistryTests.cs`
  - 使用 `NSubstitute` Mock `ITool`
  - 测试用例:
    - `Should_Register_And_Retrieve_Tool` — 注册后 `GetTool` 返回正确实例
    - `Should_Return_Error_For_Unknown_Tool` — 执行未注册工具 → `IsError=true`
    - `Should_Generate_AITool_Definitions` — `GetAITools()` 返回正确数量和名称
    - `Should_Throw_On_Duplicate_Registration` — 重复注册同名工具 → 抛出异常

### 6.4 AgentLoop 测试

- [x] **T-6.4.1** `AgentLoopTests`
  - 文件: `tests/StarAgent.Tests/AgentLoop/AgentLoopTests.cs`
  - 使用 `NSubstitute` Mock `IChatClient` 和 `IUserInterface`（不使用 `Console.SetIn`）
  - 测试用例:
    - `Should_Stop_On_TextOnly_Response` — Mock 返回纯文本 → 内循环退出
    - `Should_Execute_Tool_And_Continue` — Mock 第 1 次返回工具调用，第 2 次纯文本 → 工具被执行
    - `Should_Handle_Multiple_ToolCalls` — Mock 返回 2 个工具调用 → 两个都被执行
    - `Should_Respect_MaxIterations` — Mock 始终返回工具调用 → 达到上限后停止
    - `Should_Pass_ToolResult_Back_To_LLM` — 验证第 2 次调用 LLM 时消息包含工具结果
    - `Should_Skip_Empty_Input` — 空字符串输入 → 不触发 LLM 调用，继续等待下一个输入
    - `Should_Exit_On_Exit_Command` — 输入 "exit" → 循环正常结束

### 6.5 ConversationHistory 测试

- [x] **T-6.5.1** `ConversationHistoryTests`
  - 文件: `tests/StarAgent.Tests/AgentLoop/ConversationHistoryTests.cs`
  - 测试用例:
    - `Should_Include_SystemPrompt_First` — `GetMessages()[0]` 为 system 角色
    - `Should_Maintain_Message_Order` — 添加 user → assistant → user → 顺序正确
    - `Should_Clear_History` — `Clear()` 后 `GetMessages()` 仅含 system prompt

### 6.6 LlmClientFactory 测试

- [x] **T-6.6.1** `LlmClientFactoryTests`
  - 文件: `tests/StarAgent.Tests/LLM/LlmClientFactoryTests.cs`
  - 测试用例:
    - `Should_Throw_For_Unsupported_Provider` — 传入不支持的 Provider（如 "Unknown"）→ 抛出 `NotSupportedException`

**Phase 6 验收检查点：**
- [x] `dotnet test` 全部通过
- [x] 无测试依赖真实 LLM API（全部通过 Mock）
- [x] 工具测试使用临时文件/目录，测试后自动清理

---

## 依赖关系

```
Phase 1 ──→ Phase 2 ──┐
    │                  ├──→ Phase 4 ──→ Phase 5
    └──→ Phase 3 ──────┘        │
              │                  │
              └─ T-3.2.1 依赖 T-2.1.x  │
                                 │
              Phase 6 ←──────────┘
              （可与 Phase 2~4 并行推进）
```

- Phase 2（工具系统）依赖 Phase 1（项目骨架）
- Phase 3（LLM 客户端）依赖 Phase 1（项目骨架 + NuGet 包）
- **Phase 2 和 Phase 3 可并行开发**（不再串行），但 T-3.2.1（ToolAIFunction）依赖 T-2.1.x（ITool 接口和 ToolRegistry）
- Phase 4（Agent Loop）依赖 Phase 2 + Phase 3
- Phase 5（整合）依赖 Phase 4
- Phase 6（测试）可与 Phase 2~4 并行推进，每完成一个模块即可编写对应测试

---

## 变更记录

| 日期 | 变更内容 |
|------|---------|
| 2026-03-16 | 初始版本，基于 plan.md 拆分 47 个实现任务 |
| 2026-03-16 | 审核修订：整合 4 位审核员（架构、Windows 平台、Agent Loop、测试策略）的 10 个严重问题和 18 个建议改进。主要变更：.NET 10.0 升级、移除 OpenAI、ITool 参数改为 IDictionary、ToolAIFunction 适配器、IUserInterface 抽象、PowerShell 发现逻辑与 EncodedCommand、FileStream+FileShare.ReadWrite、xUnit v3、补充遗漏测试、依赖关系并行化。任务数 47→51。 |
