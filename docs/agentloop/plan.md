# StarAgent - Agent Loop 实现计划

## 项目概述

从零构建一个 Windows 原生 AI Agent 控制台应用，使用 C# / .NET 10.0 实现。
核心目标：实现一个可运行的 Agent Loop，配备 PowerShell 执行等基础工具。

---

## 技术选型

| 项目 | 选择 | 版本 | 说明 |
|------|------|------|------|
| 运行时 | .NET 10.0 | LTS 稳定版（2028.11 到期） | 所有依赖包完整支持 |
| LLM 抽象 | Microsoft.Extensions.AI | 10.3.0 | 统一的多提供方抽象层 |
| Anthropic SDK | Anthropic | 12.8.0 | 官方 C# SDK，实现 IChatClient |
| PowerShell | 进程调用 pwsh.exe / powershell.exe | - | 通过 Process.Start 执行，pwsh 不可用时 fallback 到 powershell.exe |
| JSON 处理 | System.Text.Json | 10.0.3+ | NuGet 显式引用，避免与运行时版本冲突 |
| 配置管理 | Microsoft.Extensions.Configuration | 10.0.* | appsettings.json + 环境变量 |

---

## 项目结构

```
StarAgent/
├── .gitignore                         # dotnet 模板生成
├── global.json                        # 锁定 SDK 版本
├── docs/
│   └── agentloop/
│       └── plan.md                    # 本文档
├── src/
│   └── StarAgent/
│       ├── StarAgent.csproj           # 项目文件
│       ├── Program.cs                 # 入口点
│       ├── appsettings.json           # 配置文件
│       │
│       ├── AgentLoop/
│       │   ├── AgentLoop.cs           # 核心 Agent 循环
│       │   ├── AgentOptions.cs        # Agent 配置选项
│       │   ├── ConversationHistory.cs # 对话历史管理
│       │   └── IUserInterface.cs      # 用户交互接口抽象
│       │
│       ├── Tools/
│       │   ├── ITool.cs               # 工具接口定义
│       │   ├── ToolRegistry.cs        # 工具注册中心
│       │   ├── ToolResult.cs          # 工具执行结果
│       │   ├── ToolAIFunction.cs      # AIFunction 适配器（ITool → AIFunction）
│       │   ├── ExecutePowerShellTool.cs  # PowerShell 执行工具
│       │   ├── ReadFileTool.cs        # 文件读取工具
│       │   ├── WriteFileTool.cs       # 文件写入工具
│       │   └── ListFilesTool.cs       # 目录列举工具
│       │
│       └── LLM/
│           ├── LlmClientFactory.cs    # LLM 客户端工厂
│           └── LlmOptions.cs          # LLM 配置选项
│
└── tests/
    └── StarAgent.Tests/
        ├── StarAgent.Tests.csproj
        ├── Tools/
        │   ├── ExecutePowerShellToolTests.cs
        │   ├── ReadFileToolTests.cs
        │   ├── WriteFileToolTests.cs
        │   ├── ListFilesToolTests.cs
        │   └── ToolRegistryTests.cs
        ├── AgentLoop/
        │   ├── AgentLoopTests.cs
        │   └── ConversationHistoryTests.cs
        └── LLM/
            └── LlmClientFactoryTests.cs
```

---

## 实现步骤

### Phase 1：项目骨架搭建

**目标**：创建可编译运行的控制台项目

#### Step 1.1 - 创建项目

- 创建 `.gitignore`（使用 `dotnet new gitignore`）和 `global.json`（锁定 SDK 版本）
- 使用 `dotnet new console --framework net10.0` 创建 .NET 10.0 控制台项目
- 配置 `StarAgent.csproj`，添加必要的 NuGet 包引用：
  ```xml
  <PackageReference Include="Anthropic" Version="12.8.0" />
  <PackageReference Include="Microsoft.Extensions.AI" Version="10.3.0" />
  <PackageReference Include="Microsoft.Extensions.Configuration" Version="10.0.*" />
  <PackageReference Include="Microsoft.Extensions.Configuration.Json" Version="10.0.*" />
  <PackageReference Include="Microsoft.Extensions.Configuration.EnvironmentVariables" Version="10.0.*" />
  <PackageReference Include="System.Text.Json" Version="10.0.3" />
  ```

#### Step 1.2 - 配置管理

- 创建 `appsettings.json`，包含 LLM 配置：
  ```json
  {
    "LLM": {
      "Provider": "Anthropic",
      "Model": "claude-sonnet-4-6-20250514",
      "ApiKey": "",
      "MaxTokens": 8192
    },
    "Agent": {
      "MaxIterations": 50,
      "SystemPrompt": "You are a helpful Windows assistant..."
    }
  }
  ```
- API Key 优先从环境变量 `ANTHROPIC_API_KEY` 读取
- 创建 `LlmOptions` 和 `AgentOptions` 配置类

---

### Phase 2：工具系统

**目标**：构建可扩展的工具框架和 4 个基础工具

#### Step 2.1 - 工具接口与注册

**ITool 接口定义：**
```csharp
public interface ITool
{
    /// <summary>工具名称，用于 LLM 函数调用</summary>
    string Name { get; }

    /// <summary>工具描述，告诉 LLM 何时使用此工具</summary>
    string Description { get; }

    /// <summary>参数的 JSON Schema 定义</summary>
    JsonElement ParameterSchema { get; }

    /// <summary>执行工具</summary>
    /// <remarks>参数类型与 MEAI 的 FunctionCallContent.Arguments 一致</remarks>
    Task<ToolResult> ExecuteAsync(IDictionary<string, object?> parameters, CancellationToken ct = default);
}
```

**ToolResult：**
```csharp
public record ToolResult(string Content, bool IsError = false);
```

**ToolRegistry：**
- 维护一个 `Dictionary<string, ITool>` 的工具映射
- 提供 `Register(ITool tool)` 方法
- 提供 `GetToolDefinitions()` 方法，返回供 LLM 使用的工具定义列表
- 提供 `ExecuteAsync(string name, IDictionary<string, object?> parameters)` 方法
  > 参数类型与 `FunctionCallContent.Arguments` 一致，省去转换步骤

#### Step 2.2 - ExecutePowerShellTool

**核心工具**，通过 `Process.Start` 调用 PowerShell：

```csharp
参数 Schema:
{
  "type": "object",
  "properties": {
    "command": {
      "type": "string",
      "description": "要执行的 PowerShell 命令"
    },
    "workingDirectory": {
      "type": "string",
      "description": "工作目录（可选，默认为当前目录）"
    },
    "timeout": {
      "type": "integer",
      "description": "超时时间（毫秒），默认 120000"
    }
  },
  "required": ["command"]
}
```

**PowerShell 发现逻辑：**
- 优先查找 `pwsh.exe`（PowerShell 7+），找不到时 fallback 到 `powershell.exe`（Windows PowerShell 5.1）
- 可通过 `appsettings.json` 的 `PowerShell:ExecutablePath` 配置项覆盖

**实现要点：**
- 使用 `-EncodedCommand`（Base64 编码）代替 `-Command`，避免特殊字符转义问题：
  ```csharp
  var encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
  ```
- 完整的 `ProcessStartInfo` 模板：
  ```csharp
  var psi = new ProcessStartInfo
  {
      FileName = resolvedPowerShellPath, // pwsh.exe 或 powershell.exe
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
- 异步读取 stdout 和 stderr（避免死锁，使用 `ReadToEndAsync`）
- 超时处理：超时后使用 `process.Kill(entireProcessTree: true)` 终止整个进程树
- 返回格式化的输出（包含退出码）
- `IsError`: 退出码非 0 时设为 `true`

#### Step 2.3 - ReadFileTool

```csharp
参数 Schema:
{
  "type": "object",
  "properties": {
    "path": {
      "type": "string",
      "description": "要读取的文件的绝对或相对路径"
    },
    "offset": {
      "type": "integer",
      "description": "起始行号（从 1 开始，可选）"
    },
    "limit": {
      "type": "integer",
      "description": "读取的最大行数（可选，默认全部）"
    }
  },
  "required": ["path"]
}
```

**实现要点：**
- 使用 `FileStream` + `FileShare.ReadWrite` 读取，避免因文件被其他进程占用而失败：
  ```csharp
  await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
  using var reader = new StreamReader(fs, Encoding.UTF8);
  ```
- 支持行号偏移和限制（处理大文件）
- 输出带行号的内容（类似 `cat -n`）
- 文件不存在时返回友好的错误信息
- `IOException`（文件锁等）时返回友好错误信息而非抛异常

#### Step 2.4 - WriteFileTool

```csharp
参数 Schema:
{
  "type": "object",
  "properties": {
    "path": {
      "type": "string",
      "description": "要写入的文件路径"
    },
    "content": {
      "type": "string",
      "description": "要写入的文件内容"
    }
  },
  "required": ["path", "content"]
}
```

**实现要点：**
- 自动创建不存在的父目录
- 显式使用无 BOM 的 UTF-8 编码：
  ```csharp
  var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
  await File.WriteAllTextAsync(path, content, utf8NoBom);
  ```
- 返回写入的字节数和行数
- `IOException`（文件锁等）时返回友好错误信息而非抛异常

#### Step 2.5 - ListFilesTool

```csharp
参数 Schema:
{
  "type": "object",
  "properties": {
    "path": {
      "type": "string",
      "description": "要列举的目录路径"
    },
    "pattern": {
      "type": "string",
      "description": "glob 过滤模式（可选，如 *.cs）"
    },
    "recursive": {
      "type": "boolean",
      "description": "是否递归列举子目录（默认 false）"
    }
  },
  "required": ["path"]
}
```

**实现要点：**
- 使用 `Directory.EnumerateFileSystemEntries`
- 区分文件和目录（标记 `[DIR]` / `[FILE]`）
- 支持 glob 模式过滤
- 限制最大返回条目数（防止输出过大）

---

### Phase 3：LLM 客户端集成

**目标**：通过 Microsoft.Extensions.AI 抽象层对接 LLM

#### Step 3.1 - LlmClientFactory

```csharp
public static class LlmClientFactory
{
    public static IChatClient Create(LlmOptions options)
    {
        return options.Provider switch
        {
            "Anthropic" => CreateAnthropicClient(options),
            // 未来扩展：在此添加新的 Provider 分支
            // "OpenAI" => CreateOpenAIClient(options),
            _ => throw new NotSupportedException($"不支持的 Provider: {options.Provider}")
        };
    }
}
```

**实现要点：**
- 使用 `Anthropic` SDK 的 `AnthropicClient.AsIChatClient()` 获取 `IChatClient`
- 初始阶段仅支持 Anthropic，未来可通过添加新分支扩展其他提供方
- 通过配置文件切换提供方，无需改代码

#### Step 3.2 - 工具定义转换（ToolAIFunction 适配器）

> **为什么不用 `AIFunctionFactory.Create`？**
> `AIFunctionFactory.Create` 是为静态 C# 方法设计的，它通过反射推导参数 Schema。
> 我们的 `ITool` 使用动态 JSON Schema 定义参数，无法通过反射获取，因此需要手动继承 `AIFunction`。

**ToolAIFunction 适配器：** 继承 `AIFunction`，将 `ITool` 包装为 MEAI 的 `AIFunction`：

```csharp
public class ToolAIFunction : AIFunction
{
    private readonly ITool _tool;
    private readonly AIFunctionMetadata _metadata;

    public ToolAIFunction(ITool tool)
    {
        _tool = tool;
        _metadata = new AIFunctionMetadata(tool.Name)
        {
            Description = tool.Description,
            Parameters = BuildParameterList(tool.ParameterSchema),
            ReturnParameter = new AIFunctionReturnParameterMetadata
            {
                Description = "工具执行结果"
            }
        };
    }

    public override AIFunctionMetadata Metadata => _metadata;

    protected override async Task<object?> InvokeCoreAsync(
        IEnumerable<KeyValuePair<string, object?>> arguments,
        CancellationToken cancellationToken)
    {
        var dict = arguments.ToDictionary(kv => kv.Key, kv => kv.Value);
        var result = await _tool.ExecuteAsync(dict, cancellationToken);
        return result.Content;
    }

    private static IReadOnlyList<AIFunctionParameterMetadata> BuildParameterList(
        JsonElement schema)
    {
        // 从 JSON Schema 的 properties 构建参数元数据列表
        // ...
    }
}
```

**ToolRegistry.GetAITools() 方法：**
```csharp
public IList<AITool> GetAITools()
{
    return _tools.Values
        .Select(tool => (AITool)new ToolAIFunction(tool))
        .ToList();
}
```

---

### Phase 4：Agent Loop 核心

**目标**：实现完整的 Agent 循环

#### IUserInterface 抽象

AgentLoop 通过 `IUserInterface` 接口接收用户输入和输出，不直接使用 `Console`，便于测试和未来替换 UI 层：

```csharp
public interface IUserInterface
{
    /// <summary>显示提示符并读取用户输入，返回 null 表示 EOF</summary>
    string? ReadInput(string prompt = "> ");

    /// <summary>输出一行文本</summary>
    void WriteLine(string message);

    /// <summary>输出文本（不换行）</summary>
    void Write(string message);
}

/// <summary>基于 Console 的默认实现</summary>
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
```

#### Step 4.1 - AgentLoop 核心流程

```
┌─────────────────────────────────────────────────┐
│                  Agent Loop                      │
│                                                  │
│  1. 读取用户输入                                  │
│  2. 构建消息列表 (system + history + user)         │
│  3. 调用 LLM (IChatClient.GetResponseAsync)       │
│  4. 解析响应                                      │
│     ├─ 纯文本 → 输出给用户，等待下一次输入          │
│     └─ 包含工具调用 → 执行工具                      │
│        5. 执行所有工具调用                          │
│        6. 将工具结果添加到历史                       │
│        7. 回到步骤 3（继续循环）                     │
│                                                  │
│  防护：迭代次数 < MaxIterations                    │
│  退出：用户输入 exit/quit 或 Ctrl+C                │
└─────────────────────────────────────────────────┘
```

**AgentLoop 类核心设计：**

```csharp
public class AgentLoop
{
    private readonly IChatClient _chatClient;
    private readonly ToolRegistry _toolRegistry;
    private readonly AgentOptions _options;
    private readonly ConversationHistory _history;
    private readonly IUserInterface _ui;

    public async Task RunAsync(CancellationToken ct)
    {
        _ui.WriteLine("StarAgent 已启动，输入 exit 退出。");

        while (!ct.IsCancellationRequested)
        {
            // 1. 读取用户输入
            var userInput = _ui.ReadInput();
            if (userInput is null or "exit" or "quit") break;

            _history.AddUserMessage(userInput);

            // 2. Agent 内循环（处理工具调用）
            var iterations = 0;
            while (iterations < _options.MaxIterations)
            {
                iterations++;

                // 3. 调用 LLM
                var response = await _chatClient.GetResponseAsync(
                    _history.GetMessages(),
                    new ChatOptions
                    {
                        Tools = _toolRegistry.GetAITools(),
                        MaxOutputTokens = _options.MaxTokens
                    },
                    ct
                );

                // 添加助手响应到历史（使用扩展方法）
                _history.AddResponse(response);

                // 4. 检查是否有工具调用
                var toolCalls = response.Messages[^1].Contents
                    .OfType<FunctionCallContent>()
                    .ToList();

                if (toolCalls.Count == 0)
                {
                    // 纯文本响应，输出并退出内循环
                    PrintResponse(response);
                    break;
                }

                // 5. 执行工具调用
                var resultContents = new List<AIContent>();
                foreach (var toolCall in toolCalls)
                {
                    _ui.WriteLine($"[{toolCall.Name}] 执行中...");
                    var result = await _toolRegistry.ExecuteAsync(
                        toolCall.Name, toolCall.Arguments, ct
                    );
                    resultContents.Add(
                        new FunctionResultContent(toolCall.CallId, result.Content)
                    );
                    _ui.WriteLine($"[{toolCall.Name}] 完成");
                }

                // 6. 将工具结果添加到历史
                _history.AddToolResults(resultContents);

                // 继续内循环，让 LLM 处理工具结果
            }

            // MaxIterations 耗尽时通知用户
            if (iterations >= _options.MaxIterations)
            {
                _ui.WriteLine($"⚠ 已达到最大迭代次数 ({_options.MaxIterations})，停止本轮处理。");
            }
        }
    }
}
```

#### Step 4.2 - ConversationHistory 管理

```csharp
public class ConversationHistory
{
    private readonly List<ChatMessage> _messages = new();
    private readonly string _systemPrompt;

    public void AddUserMessage(string content);

    /// <summary>添加 LLM 响应（使用 MEAI 扩展方法）</summary>
    public void AddResponse(ChatResponse response)
    {
        // 使用 MEAI 提供的扩展方法，自动处理多消息响应
        _messages.AddMessages(response);
    }

    /// <summary>添加工具执行结果</summary>
    public void AddToolResults(IList<AIContent> resultContents)
    {
        // 构建 Tool 角色的消息，包含所有工具结果
        _messages.Add(new ChatMessage(ChatRole.Tool, resultContents));
    }

    public IList<ChatMessage> GetMessages();  // 返回 system + history
    public void Clear();
}
```

**初期方案**：简单的消息列表，不做截断。后续可扩展：
- 令牌计数与截断
- 对话摘要压缩
- 持久化存储

---

### Phase 5：入口与整合

**目标**：将所有模块连接起来，实现可运行的程序

#### Step 5.1 - Program.cs

```csharp
// 0. 设置控制台编码
Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

// 1. 加载配置
var config = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

// 2. 创建 LLM 客户端
var llmOptions = config.GetSection("LLM").Get<LlmOptions>();
var chatClient = LlmClientFactory.Create(llmOptions);

// 3. 注册工具
var toolRegistry = new ToolRegistry();
toolRegistry.Register(new ExecutePowerShellTool());
toolRegistry.Register(new ReadFileTool());
toolRegistry.Register(new WriteFileTool());
toolRegistry.Register(new ListFilesTool());

// 4. 创建用户界面
var ui = new ConsoleUserInterface();

// 5. 创建并运行 Agent Loop
var agentOptions = config.GetSection("Agent").Get<AgentOptions>();
var agent = new AgentLoop(chatClient, toolRegistry, agentOptions, ui);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

await agent.RunAsync(cts.Token);
```

#### Step 5.2 - 控制台 UI

初始阶段保持简单：
- `> ` 提示符等待用户输入
- 工具调用时显示 `[工具名] 执行中...` 状态
- LLM 响应直接输出到控制台
- 支持 Ctrl+C 优雅退出
- Ctrl+C 时先终止正在运行的 PowerShell 子进程，再退出 Agent Loop

---

### Phase 6：单元测试

**目标**：为核心模块建立测试覆盖

#### Step 6.1 - 测试项目搭建

- 使用 `dotnet new xunit3` 创建测试项目 `StarAgent.Tests`
- 项目 `OutputType` 设为 `Exe`（xUnit v3 要求）
- 目标框架 `net10.0`
- 添加依赖：
  ```xml
  <PackageReference Include="xunit.v3" Version="3.2.2" />
  <PackageReference Include="NSubstitute" Version="5.*" />
  ```
- 项目引用主项目 `StarAgent`

#### Step 6.2 - 工具单元测试

每个工具独立测试，不依赖 LLM：

**ExecutePowerShellToolTests：**
- `Should_Execute_Simple_Command` — 执行 `Write-Output "hello"` 验证输出
- `Should_Return_ExitCode` — 执行失败命令验证非零退出码
- `Should_Timeout_LongRunning_Command` — 设置 5 秒超时验证超时处理
- `Should_Capture_Stderr` — 执行 `Write-Error` 验证 stderr 捕获
- `Should_Use_WorkingDirectory` — 指定工作目录验证执行路径
- `Should_Output_Chinese_Characters` — 执行包含中文输出的命令，验证 UTF-8 编码正确
- `Should_Kill_Entire_Process_Tree` — 验证超时 Kill 时整个进程树被终止
- `Should_Fallback_To_PowerShell_When_Pwsh_Unavailable` — pwsh 不可用时 fallback 到 powershell.exe
- 注意：添加 pwsh 可用性跳过条件（`[SkipWhen]` 或前置检查）

**ReadFileToolTests：**
- `Should_Read_Existing_File` — 读取已知文件验证内容
- `Should_Return_Error_For_Missing_File` — 读取不存在文件验证错误
- `Should_Support_Offset_And_Limit` — 验证行号偏移和限制
- `Should_Show_Line_Numbers` — 验证输出包含行号

**WriteFileToolTests：**
- `Should_Write_New_File` — 写入新文件验证内容
- `Should_Overwrite_Existing_File` — 覆盖已有文件
- `Should_Create_Parent_Directories` — 自动创建父目录
- `Should_Report_Bytes_Written` — 验证返回的写入信息

**ListFilesToolTests：**
- `Should_List_Directory_Contents` — 列举目录基本功能
- `Should_Distinguish_Files_And_Dirs` — 区分文件和目录标记
- `Should_Support_Pattern_Filter` — glob 模式过滤
- `Should_Return_Error_For_Missing_Dir` — 不存在的目录返回错误

#### Step 6.3 - ToolRegistry 测试

- `Should_Register_And_Retrieve_Tool` — 注册后能按名称查找
- `Should_Return_Error_For_Unknown_Tool` — 调用未注册工具返回错误
- `Should_Generate_AITool_Definitions` — 验证生成的工具定义格式
- `Should_Throw_On_Duplicate_Registration` — 重复注册同名工具抛出异常

#### Step 6.4 - AgentLoop 测试

通过 Mock `IChatClient` 和 `IUserInterface` 测试循环逻辑，不依赖真实 LLM：

- `Should_Stop_On_TextOnly_Response` — Mock 返回纯文本 → 内循环退出
- `Should_Execute_Tool_And_Continue` — Mock 第 1 次返回工具调用，第 2 次纯文本 → 工具被执行
- `Should_Handle_Multiple_ToolCalls` — Mock 返回 2 个工具调用 → 两个都被执行
- `Should_Respect_MaxIterations` — Mock 始终返回工具调用 → 达到上限后停止
- `Should_Pass_ToolResult_Back_To_LLM` — 验证第 2 次调用 LLM 时消息包含工具结果
- `Should_Skip_Empty_Input` — 空字符串输入不应触发 LLM 调用
- `Should_Exit_On_Exit_Command` — 输入 "exit" 后循环结束

#### Step 6.5 - ConversationHistory 测试

- `Should_Include_SystemPrompt_First` — 消息列表首条是 system 角色
- `Should_Maintain_Message_Order` — 消息按添加顺序排列
- `Should_Clear_History` — 清除后仅保留 system prompt

#### Step 6.6 - LlmClientFactory 测试

- `Should_Throw_For_Unsupported_Provider` — 不支持的 Provider 抛出 `NotSupportedException`

---

## 验收标准

### Phase 1 验收 — 项目骨架

- [ ] `dotnet new` 创建的项目结构正确
- [ ] `dotnet build` 编译通过，无 warning
- [ ] `dotnet run` 能启动并正常退出
- [ ] `appsettings.json` 配置文件可被加载
- [ ] 环境变量 `ANTHROPIC_API_KEY` 可被读取
- [ ] `LlmOptions` 和 `AgentOptions` 能正确绑定配置

### Phase 2 验收 — 工具系统

- [ ] `ITool` 接口定义完整，包含 Name/Description/ParameterSchema/ExecuteAsync
- [ ] `ToolRegistry` 能注册、查找、执行工具
- [ ] `ExecutePowerShellTool` 能执行 `Write-Output "hello"` 并返回 "hello"
- [ ] `ExecutePowerShellTool` 超时控制生效
- [ ] `ReadFileTool` 能读取文件内容并带行号输出
- [ ] `ReadFileTool` 对不存在的文件返回 `IsError = true`
- [ ] `WriteFileTool` 能创建新文件，自动创建父目录
- [ ] `ListFilesTool` 能列举目录，区分文件和目录
- [ ] 每个工具的单元测试全部通过

### Phase 3 验收 — LLM 客户端

- [ ] `LlmClientFactory.Create()` 能创建 Anthropic 的 `IChatClient`
- [ ] 向 Claude 发送简单消息（"hello"）能收到响应
- [ ] `ToolRegistry.GetAITools()` 返回的工具定义格式正确
- [ ] 工具定义能被 `IChatClient` 的 `ChatOptions.Tools` 接受

### Phase 4 验收 — Agent Loop

- [ ] Agent Loop 能接收用户输入并转发给 LLM
- [ ] LLM 纯文本响应能正确输出到控制台
- [ ] LLM 发起工具调用时，工具能被正确执行
- [ ] 工具执行结果能反馈给 LLM 并继续对话
- [ ] 单次用户输入可触发多轮工具调用循环
- [ ] `MaxIterations` 防护生效，防止无限循环
- [ ] 多轮对话上下文正确保持
- [ ] AgentLoop 单元测试（Mock IChatClient）全部通过

### Phase 5 验收 — 入口与整合

- [ ] `dotnet run` 启动后显示欢迎信息和提示符
- [ ] 输入自然语言问题 LLM 能正确回答
- [ ] 输入要求执行 PowerShell 命令的请求，Agent 能自主调用工具
- [ ] 工具调用时控制台显示执行状态
- [ ] `exit` / `quit` 能正常退出
- [ ] `Ctrl+C` 能优雅退出（不崩溃）
- [ ] 端到端测试：让 Agent 用 PowerShell 获取系统信息并回答

### Phase 6 验收 — 单元测试

- [ ] `dotnet test` 全部通过
- [ ] 工具测试覆盖正常、异常、边界场景
- [ ] AgentLoop 测试通过 Mock 验证循环逻辑
- [ ] 测试无外部依赖（不需要真实 LLM API Key）

---

## 关键设计决策

### 1. 为什么选择 Microsoft.Extensions.AI 而不是直接用 Anthropic SDK？

- **解耦**：Agent Loop 核心代码不直接依赖任何特定 LLM 提供方
- **可切换**：通过配置文件即可切换 Anthropic/OpenAI，无需改代码
- **生态兼容**：IChatClient 是 .NET AI 生态的标准接口

### 2. 为什么选择进程调用 pwsh.exe 而不是 in-process 托管？

- **隔离性**：PowerShell 在独立进程运行，崩溃不影响主程序
- **简单可靠**：无需处理 PowerShell SDK 的复杂依赖和版本兼容
- **与 Claude Code 一致**：Claude Code 也是通过进程调用 bash
- **低依赖**：不引入 System.Management.Automation 的大量依赖包

### 3. 为什么初始阶段不使用流式输出？

- **简化实现**：非流式更容易调试，快速跑通 Agent Loop
- **后续扩展**：Phase 2 计划中会添加流式输出支持

### 4. 为什么手动实现 Agent Loop 而不使用 UseFunctionInvocation()？

- **透明控制**：手动循环让我们完全掌控工具调用的执行流程、重试策略和错误处理
- **可观测性**：可以在每一步插入日志、状态显示和用户通知
- **灵活扩展**：未来可轻松添加用户确认、工具调用过滤、并行执行等逻辑
- **学习目的**：理解 Agent Loop 的完整运作机制，而非依赖黑盒

### 5. 为什么使用 AIFunction 继承而不用 AIFunctionFactory？

- **动态 Schema**：`AIFunctionFactory.Create` 通过反射从 C# 方法签名推导参数 Schema，无法处理我们 `ITool` 的动态 JSON Schema
- **完全控制**：继承 `AIFunction` 让我们完全控制元数据（名称、描述、参数列表）和调用逻辑
- **类型一致**：`InvokeCoreAsync` 的参数直接是 `IEnumerable<KeyValuePair<string, object?>>`，与 `ITool.ExecuteAsync` 的 `IDictionary<string, object?>` 天然匹配

---

## 后续扩展方向（不在本次计划范围内）

- 流式输出（SSE streaming）
- 更多工具：SearchContent（grep）、EditFile（部分编辑）、WebFetch
- 工具执行权限确认机制
- 对话历史截断与摘要压缩
- Token 用量统计与显示
- 日志记录系统
- MCP 协议支持
- 多 Agent 协作
