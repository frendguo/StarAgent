# StarAgent 斜杠命令系统设计方案

> 设计日期：2026-03-17
> 参考文档：[Claude Code 斜杠命令研究报告](research.md)

---

## 1. 设计背景

StarAgent 当前的 `AgentLoop.RunLoopAsync()` 没有任何命令解析机制。用户输入在检查 `exit`/`quit` 和空白后，直接通过 `_history.AddUserMessage()` 发送给 LLM。模型名在启动时固定（`AnthropicLlmClient._model` 为 `private readonly string`），无法运行时切换。

**目标**：引入最小化的斜杠命令框架，首先实现 `/model` 命令。

---

## 2. 核心设计决策

### 2.1 模型切换方案：共享可变 `LlmOptions`

```
┌──────────┐     共享引用      ┌────────────────────┐
│ AgentLoop │ ←─── LlmOptions ───→ │ AnthropicLlmClient │
│           │    (可变 POCO)    │                    │
│ /model 修改│                  │ BuildParams() 读取  │
│ .Model    │                  │ _options.Model     │
└──────────┘                  └────────────────────┘
```

- `LlmOptions` 是可变 POCO，`AgentLoop` 和 `AnthropicLlmClient` 共享同一实例
- 斜杠命令修改 `LlmOptions.Model` → 后续 LLM 调用自动使用新模型
- **不需要修改 `ILlmClient` 接口**
- `AnthropicLlmClient` 只需将 `readonly string _model` 改为引用 `LlmOptions _options`

### 2.2 命令系统架构：简单接口 + 字典注册

```
┌──────────────────────────────────────────────┐
│                 AgentLoop                     │
│                                              │
│  RunLoopAsync:                               │
│    input = ReadInput()                       │
│    if "exit"/"quit" → break                  │
│    if empty → continue                       │
│    if starts with "/" → HandleSlashCommand()  │  ← 新增拦截点
│    else → AddUserMessage → call LLM          │
└──────────────────────────────────────────────┘
         │
         ▼
┌──────────────────────────────┐
│    SlashCommandRegistry      │
│    Dict<string, ISlashCommand> │
│    (OrdinalIgnoreCase)       │
├──────────────────────────────┤
│  /model → ModelCommand       │
│  /help  → HelpCommand        │
└──────────────────────────────┘
```

### 2.3 设计原则

| 决策 | 理由 |
|------|------|
| `Execute` 为同步方法 | 斜杠命令不涉及异步 I/O（不调用 LLM/工具） |
| `SlashCommandContext` 封装依赖 | 避免命令直接引用 AgentLoop 内部字段 |
| `OrdinalIgnoreCase` 匹配 | `/Model` 和 `/model` 等效 |
| 不验证模型名有效性 | API 代理可能有自定义模型名，无效名会在 LLM 调用时报错 |

---

## 3. 新增文件

### 3.1 `src/StarAgent/AgentLoop/ISlashCommand.cs`

```csharp
namespace StarAgent.AgentLoop;

/// <summary>
/// 斜杠命令接口。
/// </summary>
public interface ISlashCommand
{
    /// <summary>命令名称（不含 "/"）。</summary>
    string Name { get; }

    /// <summary>简短描述。</summary>
    string Description { get; }

    /// <summary>执行命令。</summary>
    void Execute(string? args, SlashCommandContext context);
}

/// <summary>
/// 斜杠命令执行上下文。
/// </summary>
public class SlashCommandContext
{
    public required LlmOptions LlmOptions { get; init; }
    public required IUserInterface Ui { get; init; }
    public required IAgentOutputRenderer Renderer { get; init; }
}
```

### 3.2 `src/StarAgent/AgentLoop/SlashCommandRegistry.cs`

```csharp
namespace StarAgent.AgentLoop;

public class SlashCommandRegistry
{
    private readonly Dictionary<string, ISlashCommand> _commands = new(StringComparer.OrdinalIgnoreCase);

    public void Register(ISlashCommand command) => _commands[command.Name] = command;

    public ISlashCommand? GetCommand(string name)
    {
        _commands.TryGetValue(name, out var command);
        return command;
    }

    public IReadOnlyList<ISlashCommand> GetAll() => _commands.Values.ToList();
}
```

### 3.3 `src/StarAgent/AgentLoop/Commands/ModelCommand.cs`

```csharp
namespace StarAgent.AgentLoop.Commands;

public class ModelCommand : ISlashCommand
{
    private static readonly string[] s_knownModels =
    [
        "claude-sonnet-4-6-20250514",
        "claude-sonnet-4-20250514",
        "claude-haiku-4-20250414",
        "claude-opus-4-20250414",
    ];

    public string Name => "model";
    public string Description => "Switch or list available models";

    public void Execute(string? args, SlashCommandContext context)
    {
        if (string.IsNullOrWhiteSpace(args))
        {
            // 列出可用模型
            var current = context.LlmOptions.Model;
            context.Ui.WriteLine("Available models:");
            foreach (var model in s_knownModels)
            {
                var marker = string.Equals(model, current, StringComparison.OrdinalIgnoreCase)
                    ? " (current)" : "";
                context.Ui.WriteLine($"  {model}{marker}");
            }
            context.Ui.WriteLine($"\nCurrent: {current}");
            context.Ui.WriteLine("Usage: /model <name>");
        }
        else
        {
            // 切换模型
            var previous = context.LlmOptions.Model;
            var modelName = args.Trim();
            context.LlmOptions.Model = modelName;

            if (context.Renderer is IStatusBarRenderer statusBar)
                statusBar.UpdateStatusBarModel(modelName);

            context.Ui.WriteLine($"Model switched: {previous} → {modelName}");
        }
    }
}
```

### 3.4 `src/StarAgent/AgentLoop/Commands/HelpCommand.cs`

```csharp
namespace StarAgent.AgentLoop.Commands;

public class HelpCommand : ISlashCommand
{
    private readonly SlashCommandRegistry _registry;

    public HelpCommand(SlashCommandRegistry registry) => _registry = registry;

    public string Name => "help";
    public string Description => "List available slash commands";

    public void Execute(string? args, SlashCommandContext context)
    {
        context.Ui.WriteLine("Available commands:");
        foreach (var cmd in _registry.GetAll())
            context.Ui.WriteLine($"  /{cmd.Name} — {cmd.Description}");
    }
}
```

---

## 4. 现有文件修改

### 4.1 `AnthropicLlmClient.cs` — 3 行改动

| 行号 | 原代码 | 新代码 |
|------|--------|--------|
| 16 | `private readonly string _model;` | `private readonly LlmOptions _options;` |
| 26 | `_model = options.Model;` | `_options = options;` |
| 198 | `Model = _model,` | `Model = _options.Model,` |

### 4.2 `StatusBar.cs` — 去掉 readonly + 新增方法

```diff
- private readonly string _modelName;
+ private string _modelName;
```

新增方法：
```csharp
public void UpdateModel(string modelName)
{
    lock (_lock)
    {
        _modelName = modelName;
        if (_isSupported) Render();
    }
}
```

### 4.3 `IStatusBarRenderer.cs` — 新增默认方法

```csharp
public interface IStatusBarRenderer
{
    void InitializeStatusBar(string modelName, string version);
    void CleanupStatusBar();
    void UpdateStatusBarModel(string modelName) { }  // 新增，默认空实现
}
```

### 4.4 `SpectreRenderer.cs` — 实现模型更新

在 IStatusBarRenderer 区域（约第 185 行后）添加：
```csharp
public void UpdateStatusBarModel(string modelName)
{
    _statusBar?.UpdateModel(modelName);
}
```

### 4.5 `AgentLoop.cs` — 核心集成

**构造函数**：增加 `SlashCommandRegistry slashCommands` 参数

**RunLoopAsync**：在空白检查之后、`AddUserMessage` 之前插入拦截逻辑：
```csharp
if (string.IsNullOrWhiteSpace(userInput)) continue;

// 斜杠命令拦截
if (userInput.StartsWith('/'))
{
    HandleSlashCommand(userInput);
    continue;
}

_history.AddUserMessage(userInput);
```

**新增私有方法** `HandleSlashCommand(string input)`：解析 `/name args` 格式，分派到注册表。

### 4.6 `Program.cs` — 注册命令并传入

```csharp
var slashCommands = new SlashCommandRegistry();
slashCommands.Register(new ModelCommand());
slashCommands.Register(new HelpCommand(slashCommands));

var agent = new AgentLoop(llmClient, toolRegistry, agentOptions, llmOptions,
    ui, renderer, slashCommands, logger);
```

---

## 5. 执行流程

```
用户输入: /model claude-opus-4-20250414

AgentLoop.RunLoopAsync:
  ① ReadInput() → "/model claude-opus-4-20250414"
  ② 不是 exit/quit，不是空白
  ③ StartsWith('/') → HandleSlashCommand()
  ④ 解析: name="model", args="claude-opus-4-20250414"
  ⑤ registry.GetCommand("model") → ModelCommand
  ⑥ ModelCommand.Execute():
     a. LlmOptions.Model = "claude-opus-4-20250414"
     b. StatusBar.UpdateModel() → 重新渲染底部状态栏
     c. Ui.WriteLine("Model switched: ... → ...")
  ⑦ continue → 等待下一次输入

下次正常输入 → LLM 调用:
  AnthropicLlmClient.BuildParams():
    Model = _options.Model → "claude-opus-4-20250414" ✓
```

---

## 6. 测试策略

### 6.1 单元测试

| 测试文件 | 测试内容 |
|---------|---------|
| `SlashCommandRegistryTests.cs` | 注册、查找（含大小写不敏感）、GetAll |
| `Commands/ModelCommandTests.cs` | 无参列出模型、有参切换模型、StatusBar 更新 |
| `AgentLoopTests.cs`（扩展） | 斜杠命令不发给 LLM、未知命令提示 |

### 6.2 现有测试适配

`AgentLoopTests.CreateAgent()` 增加 `new SlashCommandRegistry()` 参数（空注册表，不影响原有逻辑）。

### 6.3 验证步骤

```bash
dotnet build                                    # 编译通过
dotnet test                                     # 所有测试通过
dotnet run --project src/StarAgent              # 运行
# /help                                         → 显示命令列表
# /model                                        → 显示可用模型 + 当前模型
# /model claude-opus-4-20250414                  → 切换成功，状态栏更新
# 输入正常问题                                    → LLM 用新模型响应
# /unknown                                      → "Unknown command" 提示
```

---

## 7. 文件变更汇总

| 操作 | 文件 | 改动量 |
|------|------|--------|
| 新建 | `src/StarAgent/AgentLoop/ISlashCommand.cs` | ~20 行 |
| 新建 | `src/StarAgent/AgentLoop/SlashCommandRegistry.cs` | ~15 行 |
| 新建 | `src/StarAgent/AgentLoop/Commands/ModelCommand.cs` | ~40 行 |
| 新建 | `src/StarAgent/AgentLoop/Commands/HelpCommand.cs` | ~15 行 |
| 修改 | `src/StarAgent/LLM/AnthropicLlmClient.cs` | 3 行 |
| 修改 | `src/StarAgent/AgentLoop/StatusBar.cs` | ~10 行 |
| 修改 | `src/StarAgent/AgentLoop/IStatusBarRenderer.cs` | 1 行 |
| 修改 | `src/StarAgent/AgentLoop/SpectreRenderer.cs` | ~5 行 |
| 修改 | `src/StarAgent/AgentLoop/AgentLoop.cs` | ~25 行 |
| 修改 | `src/StarAgent/Program.cs` | ~5 行 |
| 新建 | `tests/.../SlashCommandRegistryTests.cs` | ~30 行 |
| 新建 | `tests/.../Commands/ModelCommandTests.cs` | ~50 行 |
| 修改 | `tests/.../AgentLoopTests.cs` | ~15 行 |

---

## 8. 未来扩展方向

基于此框架可轻松添加更多命令：

| 命令 | 功能 | 复杂度 |
|------|------|--------|
| `/clear` | 清除对话历史 | 低（调用 ConversationHistory.Clear()） |
| `/config` | 显示/修改配置 | 中 |
| `/cost` | 显示 token 使用统计 | 低 |
| `/exit` | 退出程序 | 低 |
| `/system` | 修改 system prompt | 中 |
