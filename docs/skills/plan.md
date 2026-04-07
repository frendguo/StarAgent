# StarAgent Skill 系统实现方案

> 版本：v1.1（评审修订版）
> 日期：2026-03-30
> 状态：设计阶段
> 变更：合并架构评审、代码质量评审、标准化评审的全部反馈

---

## 一、设计目标

为 StarAgent 引入 Skill（技能）系统，实现：

1. **遵循 Agent Skills 开放规范** — 使用标准 `SKILL.md` 格式，与 Claude Code / Codex CLI / Gemini CLI 生态兼容
2. **渐进式加载** — 元数据常驻、内容按需，控制 token 消耗
3. **双触发** — 用户 `/command` 显式调用 + Agent 基于 description 自动激活
4. **与现有架构松耦合** — 不侵入 `ITool` / `ToolRegistry`，作为独立子系统集成到 `AgentLoop`
5. **安全边界明确** — Shell 预处理有日志可审计，项目级 Skill 首次使用需信任确认

---

## 二、核心概念：Skill 与 Tool 的区别

| 维度 | Skill | Tool |
|------|-------|------|
| **本质** | Prompt 指令（文本注入） | 可执行函数 |
| **对 LLM 的作用** | 指导 LLM *如何工作* | 给 LLM *可调用的能力* |
| **生命周期** | 激活时注入上下文，随后释放 | 始终可用 |
| **触发方式** | 用户 `/cmd` 或 Agent 语义匹配 | LLM 自主决定调用 |
| **典型场景** | 多步骤工作流、代码审查流程 | 读文件、执行 PowerShell |
| **定义格式** | Markdown + YAML 元数据 | C# 类实现 `ITool` |

**关键理解**：当 Skill 被激活时，其 Markdown 内容作为指令注入到对话中，LLM 按照指令执行——可能在过程中调用 Tool。Skill 编排 *做什么*，Tool 提供 *怎么做*。

---

## 三、SKILL.md 文件格式

遵循 Agent Skills 开放规范：

```yaml
---
name: code-review                          # 必需，1-64字符，小写字母/数字/连字符
description: 审查代码变更，检查质量和安全问题    # 必需，用于自动发现匹配
disable-model-invocation: false            # 可选，true = 仅用户可调用
user-invocable: true                       # 可选，false = 仅 Agent 可调用
argument-hint: "[file-path]"               # 可选，参数提示
shell: powershell                          # 可选，Shell 类型（默认 powershell）
---

# Code Review

按以下步骤审查代码：

1. 运行 `git diff` 查看变更
2. 检查每个文件的变更...

当前变更：!`git diff --staged`
```

### 支持的元数据字段

| 字段 | 类型 | 必需 | 优先级 | 说明 |
|------|------|------|--------|------|
| `name` | string | 是 | P0 | Skill 标识符，也是 `/command` 名称 |
| `description` | string | 是 | P0 | 功能描述，Agent 自动匹配的依据 |
| `disable-model-invocation` | bool | 否 | P0 | `true` 禁止 Agent 自动触发（默认 `false`） |
| `user-invocable` | bool | 否 | P0 | `false` 禁止用户直接调用（默认 `true`） |
| `argument-hint` | string | 否 | P0 | 参数格式提示，用于帮助信息展示 |
| `shell` | string | 否 | P1 | Shell 类型：`powershell`（默认）/ `bash`。若为 `bash` 且环境不支持，渲染阶段给出明确警告 |

> **宽容解析原则**：解析器遇到未知字段不报错，只忽略。这保证了社区 Skill（可能包含 `license`、`compatibility`、`metadata` 等标准可选字段）能被正确加载。未识别的字段保存到 `ExtraFields` 字典，供未来扩展使用。

### YAML 子集限制

当前手工解析器仅支持以下 YAML 子集：

- 单行 `key: scalar-value` 格式
- 不支持多行值语法（`|` 或 `>`）
- 不支持嵌套对象（`metadata:` 下的子键）
- 布尔值仅识别 `true` / `false`（不支持 `yes` / `no` / `on` / `off`）

若未来需要支持复杂 YAML，引入 YamlDotNet。

### 参数占位符（P0）

| 占位符 | 说明 | 示例 |
|--------|------|------|
| `$ARGUMENTS` | 全部参数（原始字符串） | `/review src/` → `"src/"` |
| `$ARGUMENTS[0]`、`$ARGUMENTS[1]`... | 按空格分隔的第 N 个参数 | `/deploy staging v2` → `$ARGUMENTS[1]` = `"v2"` |

> **安全注意**：Skill 作者不应在 `` !`command` `` 中直接引用 `$ARGUMENTS`，因为用户参数可能包含 Shell 特殊字符。如需在命令中使用参数，应在 Skill 正文中给出指令，让 LLM 用工具执行。

### Shell 预处理（P1）

Skill 内容中的 `` !`command` `` 语法在注入 LLM 之前执行，命令输出替换占位符：

```markdown
当前 Git 状态：!`git status --short`
最近提交：!`git log --oneline -5`
```

执行环境为当前工作目录，超时可配置（默认 10 秒），失败时替换为错误提示文本。

---

## 四、目录发现与优先级

三层发现，高优先级覆盖低优先级的同名 Skill：

| 优先级 | 位置 | 作用域 | 说明 |
|--------|------|--------|------|
| 1（最高）| `{WorkingDir}/.starag/skills/` | 项目级 | 随项目提交，团队共享 |
| 2 | `%APPDATA%\StarAgent\skills\` | 用户级 | 个人工具箱 |
| 3（最低）| 程序内嵌 | 内置 | 默认附带的基础 Skill |

每个 Skill 一个目录：

```
skills/
├── code-review/
│   ├── SKILL.md           # 必需
│   ├── scripts/           # 可选：辅助脚本
│   └── references/        # 可选：参考文档
├── commit/
│   └── SKILL.md
└── explain/
    └── SKILL.md
```

---

## 五、数据模型

### 5.1 SkillMetadata — 元数据（常驻内存）

```csharp
/// <summary>
/// Skill 的元数据，启动时从 YAML frontmatter 解析。
/// 常驻内存，用于列表展示和 Agent 自动匹配。
/// </summary>
public record SkillMetadata
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool DisableModelInvocation { get; init; }
    public bool UserInvocable { get; init; } = true;
    public string? ArgumentHint { get; init; }
    public string? Shell { get; init; }           // "powershell"（默认）或 "bash"
    public string? Version { get; init; }          // 预留，供未来远程安装使用
    public required SkillSource Source { get; init; }

    /// <summary>
    /// SKILL.md 文件的完整路径。对于内嵌 Skill 为 null，内容由 RawContent 提供。
    /// </summary>
    public string? FilePath { get; init; }

    /// <summary>
    /// 内嵌 Skill 的原始内容（仅 BuiltIn 类型使用）。
    /// 文件系统 Skill 此字段为 null，按需从 FilePath 加载。
    /// </summary>
    public string? RawContent { get; init; }

    /// <summary>未识别的 frontmatter 字段，供未来扩展使用。</summary>
    public IReadOnlyDictionary<string, string>? ExtraFields { get; init; }
}

/// <summary>
/// Skill 来源层级。数值越大优先级越高，不依赖扫描顺序。
/// </summary>
public enum SkillSource
{
    BuiltIn = 0,   // 程序内嵌（最低优先级）
    User = 1,      // %APPDATA%\StarAgent\skills\
    Project = 2    // .starag/skills/（最高优先级）
}
```

### 5.2 ParsedSkillFile — 解析中间类型

```csharp
/// <summary>
/// ISkillParser 的返回类型，将 frontmatter 映射为强类型。
/// 不含 Source / FilePath 等运行时上下文字段。
/// </summary>
public record ParsedSkillFile
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool DisableModelInvocation { get; init; }
    public bool UserInvocable { get; init; } = true;
    public string? ArgumentHint { get; init; }
    public string? Shell { get; init; }
    public string? Version { get; init; }
    public IReadOnlyDictionary<string, string>? ExtraFields { get; init; }

    /// <summary>YAML frontmatter 之后的 Markdown 原始内容</summary>
    public required string Body { get; init; }
}
```

---

## 六、核心接口

### 6.1 ISkillRegistry — Skill 注册表

精简为注册、查询、加载三个核心职责。`RenderAsync` 移至 `ISkillRenderer`，Prompt 生成移至 `SkillPromptBuilder`。

```csharp
public interface ISkillRegistry
{
    /// <summary>扫描指定目录，加载所有 SKILL.md 的元数据</summary>
    void ScanDirectory(string directory, SkillSource source);

    /// <summary>注册内嵌 Skill</summary>
    void RegisterBuiltIn(string name, string description, string body);

    /// <summary>获取所有已注册 Skill 的元数据</summary>
    IReadOnlyList<SkillMetadata> GetAll();

    /// <summary>按名称查找</summary>
    SkillMetadata? FindByName(string name);

    /// <summary>
    /// 按需加载完整内容（Markdown body）。
    /// 文件系统 Skill 从 FilePath 读取，内嵌 Skill 从 RawContent 返回。
    /// 文件读取失败返回 null 并记录日志，不抛异常。
    /// </summary>
    string? LoadBody(string name);
}
```

### 6.2 ISkillParser — SKILL.md 解析器

直接返回强类型 `ParsedSkillFile`，将字段验证和映射内聚在解析器中。

```csharp
public interface ISkillParser
{
    /// <summary>
    /// 从 SKILL.md 内容中解析 YAML frontmatter 和 Markdown body。
    /// 返回强类型 ParsedSkillFile，未识别字段保存到 ExtraFields。
    /// </summary>
    ParsedSkillFile Parse(string content);

    /// <summary>
    /// 仅解析 frontmatter（用于启动阶段的元数据扫描，避免读取完整文件）。
    /// 接受 StreamReader 以支持提前终止读取。
    /// </summary>
    ParsedSkillFile ParseFrontmatterOnly(StreamReader reader);
}
```

### 6.3 ISkillRenderer — 内容渲染器

```csharp
public interface ISkillRenderer
{
    /// <summary>
    /// 渲染 Skill 内容：
    /// 1. 替换 $ARGUMENTS 系列占位符
    /// 2. 执行 !`command` Shell 预处理
    /// </summary>
    Task<string> RenderAsync(string body, string[] arguments, CancellationToken ct = default);
}
```

### 6.4 IShellExecutor — Shell 命令执行器（新增）

从 `ExecutePowerShellTool` 和 `SkillRenderer` 中提取的共享底层服务，统一 Shell 执行逻辑。

```csharp
public interface IShellExecutor
{
    /// <summary>
    /// 执行 Shell 命令，返回 stdout 输出。
    /// 使用 -EncodedCommand（Base64）传递命令，避免转义问题。
    /// 超时后终止进程树。
    /// </summary>
    Task<ShellResult> ExecuteAsync(string command, TimeSpan timeout, CancellationToken ct = default);
}

public record ShellResult(string Output, string Error, int ExitCode, bool TimedOut);
```

### 6.5 SkillPromptBuilder — Prompt 生成（新增）

从 `ISkillRegistry` 中分离出的 Prompt 格式化职责。

```csharp
public static class SkillPromptBuilder
{
    /// <summary>
    /// 根据 Skill 元数据列表生成 System Prompt 追加段落。
    /// 仅包含 DisableModelInvocation == false 的 Skill。
    /// 当列表为空时返回空字符串。
    /// </summary>
    public static string Build(IReadOnlyList<SkillMetadata> skills, int maxCount = 20);
}
```

---

## 七、加载与激活流程

### 7.1 启动阶段：扫描元数据

```
Program.cs 启动
    │
    ├─ 创建 SkillRegistry
    │
    ├─ 扫描项目级 skills（任意顺序，优先级由 SkillSource 数值决定）
    │  registry.ScanDirectory("{WorkingDir}/.starag/skills/", SkillSource.Project)
    │
    ├─ 扫描用户级 skills
    │  registry.ScanDirectory("%APPDATA%/StarAgent/skills/", SkillSource.User)
    │
    ├─ 注册内嵌 skills（如果有）
    │  registry.RegisterBuiltIn("help", "显示帮助信息", helpBody)
    │
    └─ 将 registry 传入 AgentLoop 构造函数
```

扫描逻辑：遍历子目录，检查是否存在 `SKILL.md`，通过 `ISkillParser.ParseFrontmatterOnly` 仅读取 frontmatter 提取元数据，不读取 Markdown body。

**优先级覆盖**：不依赖扫描顺序，始终比较 `SkillSource` 数值（越大越优先）：

```csharp
if (_skills.TryGetValue(metadata.Name, out var existing)
    && existing.Source >= source)
{
    continue;  // 已有同等或更高优先级的同名 Skill
}
```

### 7.2 System Prompt 注入：告知 LLM 有哪些 Skill

AgentLoop 在每次构建 `LlmRequestOptions` 时动态生成 System Prompt（而非启动时一次性拼接），为未来热加载 Skill 预留空间：

```csharp
var requestOptions = new LlmRequestOptions
{
    SystemPrompt = _history.SystemPrompt
        + SkillPromptBuilder.Build(_skillRegistry.GetAll()),
    MaxTokens = _llmOptions.MaxTokens,
    Tools = _toolDefinitions
};
```

`SkillPromptBuilder.Build()` 生成类似：

```
## 可用 Skills

你可以通过 activate_skill 工具激活以下 Skill。
仅当用户请求明确且直接匹配某个 Skill 的核心功能时才调用 activate_skill。
activate_skill 返回的内容是你应该遵循的工作指令，请严格按照指令执行。

- code-review: 审查代码变更，检查质量和安全问题
- explain: 解释代码的工作原理和设计意图

标记为仅用户触发的 Skill 不可通过 activate_skill 调用。
```

- 仅包含 `DisableModelInvocation == false` 的 Skill
- 上限 20 个（可通过 `Skills:MaxSystemPromptSkills` 配置），超出的仅在 `/skills` 命令中展示
- Description 截断至 256 字符（可通过 `Skills:MaxDescriptionLength` 配置）

### 7.3 用户触发：统一输入处理

使用 `ProcessUserInput` 方法统一处理所有用户输入，消除 `goto` 控制流：

```csharp
// AgentLoop.RunAsync() 主循环
while (!ct.IsCancellationRequested)
{
    var userInput = _ui.ReadInput();
    if (userInput is null or "exit" or "quit") break;
    if (string.IsNullOrWhiteSpace(userInput)) continue;

    // 统一输入处理：返回应加入 history 的消息，或 null 表示已处理完毕
    var message = await ProcessUserInput(userInput, ct);
    if (message is null) continue;  // 内置命令（/help, /skills）已处理

    _history.AddUserMessage(message);

    // Agent 内循环...
}
```

```csharp
/// <summary>
/// 处理用户输入，返回应加入 history 的消息。
/// - 普通输入：返回原文
/// - /command 触发 Skill：返回渲染后的 Skill 内容（带 [Skill: name] 前缀）
/// - /help, /skills：在方法内完成处理，返回 null
/// - 未知 /command：在方法内报错，返回 null
/// </summary>
private async Task<string?> ProcessUserInput(string input, CancellationToken ct)
{
    if (!input.StartsWith('/'))
        return input;  // 普通输入，原样返回

    var parts = input[1..].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
    if (parts.Length == 0) return input;

    var commandName = parts[0];
    var rawArgs = parts.Length > 1 ? parts[1] : "";
    var arguments = string.IsNullOrWhiteSpace(rawArgs)
        ? Array.Empty<string>()
        : rawArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // 内置命令
    switch (commandName)
    {
        case "help":
            ShowSkillHelp();
            return null;
        case "skills":
            ListSkills();
            return null;
    }

    // 查找 Skill
    var skill = _skillRegistry.FindByName(commandName);
    if (skill is null)
    {
        _renderer.OnWarning($"未知命令: /{commandName}。输入 /skills 查看可用 Skill。");
        return null;
    }
    if (!skill.UserInvocable)
    {
        _renderer.OnWarning($"Skill '{commandName}' 不支持用户直接调用。");
        return null;
    }

    // 渲染并返回
    _renderer.OnSkillActivated(commandName, SkillTrigger.User);
    _logger.LogInformation("Skill '{Name}' activated by user", commandName);

    var body = _skillRegistry.LoadBody(commandName);
    if (body is null)
    {
        _renderer.OnWarning($"无法加载 Skill '{commandName}' 的内容。");
        return null;
    }

    var rendered = await _skillRenderer.RenderAsync(body, arguments, ct);
    return $"[Skill: {commandName}]\n\n{rendered}";
}
```

### 7.4 Agent 自动触发

通过 System Prompt 中注入的 Skill 列表 + `activate_skill` 工具，LLM 自行判断何时激活。

```csharp
public class ActivateSkillTool : ITool
{
    public string Name => "activate_skill";
    public string Description => "激活一个 Skill，加载其完整指令到当前对话中。"
        + "仅当用户请求明确匹配某个 Skill 的描述时使用。"
        + "返回的内容是工作指令，请严格按照指令执行。";
}
```

Agent 触发返回的 Skill 内容作为 `ToolResultBlock` 注入。System Prompt 中已明确告知 LLM：activate_skill 返回的是"应遵循的工作指令"，以提高指令遵循度。

> **注意**：用户触发（UserMessage）和 Agent 触发（ToolResultBlock）的消息角色不同，可能导致 LLM 行为差异。测试阶段应重点验证 Agent 触发路径的指令执行质量。

**优点**：
- 无需自建语义匹配引擎，复用 LLM 的理解能力
- 通过 `ITool` 接口实现，无需修改 AgentLoop 内循环
- `disable-model-invocation` 可在工具层拦截

---

## 八、与现有架构的集成

### 8.1 改动范围总览

```
src/StarAgent/
├── Skills/                          # 新增目录
│   ├── ISkillRegistry.cs            # 注册表接口（注册、查询、加载）
│   ├── SkillRegistry.cs             # 注册表实现
│   ├── SkillMetadata.cs             # 元数据模型 + SkillSource 枚举
│   ├── ParsedSkillFile.cs           # 解析中间类型
│   ├── ISkillParser.cs              # 解析器接口
│   ├── SkillParser.cs               # SKILL.md 解析（frontmatter → 强类型）
│   ├── ISkillRenderer.cs            # 渲染器接口
│   ├── SkillRenderer.cs             # 内容渲染（参数替换 + Shell 调用）
│   ├── SkillPromptBuilder.cs        # System Prompt 生成（静态类）
│   └── ActivateSkillTool.cs         # 内部工具：LLM 自动激活 Skill
│
├── Tools/
│   ├── IShellExecutor.cs            # 新增：Shell 执行器接口
│   ├── PowerShellExecutor.cs        # 新增：共享 Shell 执行实现
│   └── ExecutePowerShellTool.cs     # 修改：改用 IShellExecutor
│
├── AgentLoop/
│   ├── AgentLoop.cs                 # 修改：ProcessUserInput + 动态 System Prompt
│   └── IAgentOutputRenderer.cs      # 修改：增加 OnSkillActivated 回调
│
└── Program.cs                       # 修改：初始化 SkillRegistry + 注册 ActivateSkillTool
```

### 8.2 IShellExecutor 共享实现

从 `ExecutePowerShellTool` 和 `SkillRenderer` 中提取 Shell 执行逻辑，统一为 `PowerShellExecutor`：

```csharp
public class PowerShellExecutor : IShellExecutor
{
    private readonly string _shellPath;
    private readonly string _workingDirectory;
    private readonly ILogger<PowerShellExecutor> _logger;

    public async Task<ShellResult> ExecuteAsync(
        string command, TimeSpan timeout, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        // 使用 -EncodedCommand 避免转义问题（与 ExecutePowerShellTool 一致）
        var encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));

        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = _shellPath,
                Arguments = $"-NoProfile -NonInteractive -EncodedCommand {encodedCommand}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = _workingDirectory
            }
        };

        try
        {
            process.Start();

            // 并发读取 stdout/stderr，避免 pipe buffer 死锁
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(cts.Token);
            await process.WaitForExitAsync(cts.Token);

            var stdout = await stdoutTask;
            var stderr = await stderrTask;

            return new ShellResult(stdout.Trim(), stderr.Trim(), process.ExitCode, false);
        }
        catch (OperationCanceledException)
        {
            // 超时：终止进程树
            try { process.Kill(entireProcessTree: true); } catch { }
            return new ShellResult("", "Command timed out", -1, true);
        }
        finally
        {
            process.Dispose();
        }
    }
}
```

`ExecutePowerShellTool` 和 `SkillRenderer` 都通过构造函数注入 `IShellExecutor`，消除重复实现。

### 8.3 IAgentOutputRenderer 扩展

```csharp
// 新增回调
public enum SkillTrigger { User, Agent }

/// <summary>Skill 被激活时调用。</summary>
void OnSkillActivated(string skillName, SkillTrigger trigger) { }

/// <summary>Shell 预处理执行命令时调用（用于审计展示）。</summary>
void OnShellPreprocess(string command) { }
```

### 8.4 ActivateSkillTool 设计

```csharp
public class ActivateSkillTool : ITool
{
    private readonly ISkillRegistry _registry;
    private readonly ISkillRenderer _renderer;
    private readonly IAgentOutputRenderer _outputRenderer;
    private readonly ILogger<ActivateSkillTool> _logger;

    public string Name => "activate_skill";

    public string Description => "激活一个 Skill，加载其完整指令到当前对话中。"
        + "仅当用户请求明确匹配某个 Skill 的描述时使用。"
        + "返回的内容是工作指令，请严格按照指令执行。";

    // 注意：使用 .RootElement.Clone() 避免 JsonDocument 内存泄漏
    public JsonElement ParameterSchema { get; } = JsonDocument.Parse("""
    {
        "type": "object",
        "properties": {
            "name": {
                "type": "string",
                "description": "要激活的 Skill 名称"
            },
            "arguments": {
                "type": "string",
                "description": "传递给 Skill 的参数（可选，空格分隔）"
            }
        },
        "required": ["name"]
    }
    """).RootElement.Clone();

    public async Task<ToolResult> ExecuteAsync(
        IDictionary<string, object?> parameters, CancellationToken ct)
    {
        var name = parameters["name"]?.ToString();
        if (string.IsNullOrEmpty(name))
            return new ToolResult("Skill name is required.", IsError: true);

        var skill = _registry.FindByName(name);
        if (skill is null)
            return new ToolResult($"Skill '{name}' not found.", IsError: true);

        if (skill.DisableModelInvocation)
            return new ToolResult(
                $"Skill '{name}' is user-only. Ask the user to run /{name}.",
                IsError: true);

        _outputRenderer.OnSkillActivated(name, SkillTrigger.Agent);
        _logger.LogInformation("Skill '{Name}' activated by agent", name);

        var body = _registry.LoadBody(name);
        if (body is null)
            return new ToolResult($"Failed to load Skill '{name}'.", IsError: true);

        var args = parameters.GetValueOrDefault("arguments")?.ToString() ?? "";
        var argArray = string.IsNullOrWhiteSpace(args)
            ? Array.Empty<string>()
            : args.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var rendered = await _renderer.RenderAsync(body, argArray, ct);
        return new ToolResult(
            $"以下是 Skill '{name}' 的执行指令，请严格按照步骤执行：\n\n{rendered}");
    }
}
```

---

## 九、SKILL.md 解析实现

### 9.1 Frontmatter 解析

YAML frontmatter 位于文件开头的 `---` 分隔符之间。StarAgent 仅需解析少量已知字段，**不引入 YamlDotNet 依赖**，采用轻量手工解析：

```csharp
public class SkillParser : ISkillParser
{
    // 使用 \r?\n 兼容 Windows CRLF 和 Unix LF
    private static readonly Regex FrontmatterRegex = new(
        @"^---\s*\r?\n(.*?)\r?\n---\s*\r?\n(.*)",
        RegexOptions.Singleline | RegexOptions.Compiled);

    public ParsedSkillFile Parse(string content)
    {
        var match = FrontmatterRegex.Match(content);
        if (!match.Success)
            throw new FormatException("Invalid SKILL.md: missing YAML frontmatter.");

        var yamlSection = match.Groups[1].Value;
        var body = match.Groups[2].Value;

        var fields = ParseYamlLines(yamlSection);
        return MapToParsedFile(fields, body);
    }

    public ParsedSkillFile ParseFrontmatterOnly(StreamReader reader)
    {
        var firstLine = reader.ReadLine();
        if (firstLine?.Trim() != "---")
            throw new FormatException("Missing opening ---");

        var yamlLines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Trim() == "---") break;
            yamlLines.Add(line);
        }

        var fields = ParseYamlLines(string.Join("\n", yamlLines));
        return MapToParsedFile(fields, body: "");  // body 留空，按需加载
    }

    private static Dictionary<string, string> ParseYamlLines(string yamlSection)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // 按 \r?\n 分割，兼容两种换行
        foreach (var line in yamlSection.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            // 使用 ": "（冒号+空格）作为分隔符，避免 URL 中冒号的误切割
            var separatorIndex = line.IndexOf(": ", StringComparison.Ordinal);
            if (separatorIndex <= 0) continue;
            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 2)..].Trim().Trim('"', '\'');
            fields[key] = value;
        }
        return fields;
    }

    private static ParsedSkillFile MapToParsedFile(
        Dictionary<string, string> fields, string body)
    {
        if (!fields.TryGetValue("name", out var name) || string.IsNullOrWhiteSpace(name))
            throw new FormatException("SKILL.md missing required 'name' field.");
        if (!fields.TryGetValue("description", out var desc) || string.IsNullOrWhiteSpace(desc))
            throw new FormatException("SKILL.md missing required 'description' field.");

        // 收集未识别的字段
        var knownKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "name", "description", "disable-model-invocation",
            "user-invocable", "argument-hint", "shell", "version"
        };
        var extras = fields
            .Where(kv => !knownKeys.Contains(kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value);

        return new ParsedSkillFile
        {
            Name = name,
            Description = desc,
            DisableModelInvocation = fields.GetValueOrDefault("disable-model-invocation") is "true",
            UserInvocable = fields.GetValueOrDefault("user-invocable") is not "false",
            ArgumentHint = fields.GetValueOrDefault("argument-hint"),
            Shell = fields.GetValueOrDefault("shell"),
            Version = fields.GetValueOrDefault("version"),
            ExtraFields = extras.Count > 0 ? extras : null,
            Body = body
        };
    }
}
```

**为什么不用 YamlDotNet**：当前 frontmatter 仅有扁平字段（无嵌套、无数组），手工解析代码量少于引入依赖的配置量，且避免了依赖膨胀。若未来需要支持复杂 YAML（如 metadata 嵌套对象），再引入 YamlDotNet。

---

## 十、内容渲染实现

### 10.1 参数替换（P0）

```csharp
private string ReplaceArguments(string body, string[] arguments)
{
    var fullArgs = string.Join(" ", arguments);

    // 先替换带索引的 $ARGUMENTS[N]（避免被 $ARGUMENTS 整体替换覆盖）
    var result = Regex.Replace(body, @"\$ARGUMENTS\[(\d+)\]", match =>
    {
        var index = int.Parse(match.Groups[1].Value);
        return index < arguments.Length ? arguments[index] : "";
    });

    // 再替换 $ARGUMENTS 整体
    result = result.Replace("$ARGUMENTS", fullArgs);

    return result;
}
```

### 10.2 Shell 预处理（P1）

```csharp
private async Task<string> ExecuteShellCommands(string body, CancellationToken ct)
{
    var pattern = @"!`([^`]+)`";
    var matches = Regex.Matches(body, pattern);

    // 从后向前替换，保持索引正确
    foreach (var match in matches.Cast<Match>().Reverse())
    {
        var command = match.Groups[1].Value;

        _outputRenderer.OnShellPreprocess(command);
        _logger.LogInformation("Skill shell preprocess: {Command}", command);

        var shellResult = await _shellExecutor.ExecuteAsync(
            command,
            TimeSpan.FromSeconds(_skillsOptions.ShellTimeout),
            ct);

        var replacement = shellResult.TimedOut
            ? $"[Shell timeout: {command}]"
            : shellResult.ExitCode != 0
                ? $"[Shell error (exit {shellResult.ExitCode}): {shellResult.Error}]"
                : shellResult.Output;

        body = body[..match.Index] + replacement + body[(match.Index + match.Length)..];
    }

    return body;
}
```

### 10.3 渲染管线

```
RenderAsync(body, arguments)
    │
    ├─ 1. ReplaceArguments(body, arguments) → 参数替换（P0）
    │
    └─ 2. ExecuteShellCommands(body) → Shell 预处理（P1，可跳过）
         │
         └─ 返回最终渲染文本
```

---

## 十一、SkillRegistry 实现

```csharp
public class SkillRegistry : ISkillRegistry
{
    private readonly Dictionary<string, SkillMetadata> _skills = new(StringComparer.OrdinalIgnoreCase);
    private readonly ISkillParser _parser;
    private readonly ILogger<SkillRegistry> _logger;

    public void ScanDirectory(string directory, SkillSource source)
    {
        if (!Directory.Exists(directory)) return;

        foreach (var skillDir in Directory.GetDirectories(directory))
        {
            var skillMdPath = Path.Combine(skillDir, "SKILL.md");
            if (!File.Exists(skillMdPath)) continue;

            try
            {
                // 通过 Parser 统一解析，不绕过接口
                using var reader = new StreamReader(skillMdPath, Encoding.UTF8);
                var parsed = _parser.ParseFrontmatterOnly(reader);

                var metadata = new SkillMetadata
                {
                    Name = parsed.Name,
                    Description = parsed.Description,
                    DisableModelInvocation = parsed.DisableModelInvocation,
                    UserInvocable = parsed.UserInvocable,
                    ArgumentHint = parsed.ArgumentHint,
                    Shell = parsed.Shell,
                    Version = parsed.Version,
                    ExtraFields = parsed.ExtraFields,
                    Source = source,
                    FilePath = skillMdPath
                };

                // 优先级比较不依赖扫描顺序：数值越大越优先
                if (_skills.TryGetValue(metadata.Name, out var existing)
                    && existing.Source >= source)
                {
                    _logger.LogDebug(
                        "Skipping {Name} from {Source} (existing {ExistingSource} has higher priority)",
                        metadata.Name, source, existing.Source);
                    continue;
                }

                _skills[metadata.Name] = metadata;
                _logger.LogDebug("Registered skill {Name} from {Source}: {Path}",
                    metadata.Name, source, skillMdPath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to parse SKILL.md: {Path}", skillMdPath);
            }
        }
    }

    public void RegisterBuiltIn(string name, string description, string body)
    {
        var metadata = new SkillMetadata
        {
            Name = name,
            Description = description,
            Source = SkillSource.BuiltIn,
            RawContent = body  // 内嵌 Skill 直接存储内容，无 FilePath
        };

        if (_skills.TryGetValue(name, out var existing) && existing.Source >= SkillSource.BuiltIn)
        {
            return;  // 已有更高优先级的同名 Skill
        }

        _skills[name] = metadata;
    }

    public string? LoadBody(string name)
    {
        if (!_skills.TryGetValue(name, out var metadata)) return null;

        // 内嵌 Skill：从 RawContent 返回
        if (metadata.RawContent is not null)
            return metadata.RawContent;

        // 文件系统 Skill：从文件加载
        if (metadata.FilePath is null) return null;

        try
        {
            var content = File.ReadAllText(metadata.FilePath, Encoding.UTF8);
            var parsed = _parser.Parse(content);
            return parsed.Body;
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Failed to load Skill content: {Path}", metadata.FilePath);
            return null;
        }
    }

    public IReadOnlyList<SkillMetadata> GetAll() => _skills.Values.ToList();
    public SkillMetadata? FindByName(string name) =>
        _skills.TryGetValue(name, out var skill) ? skill : null;
}
```

> **并发模型**：`SkillRegistry` 遵循"启动时写、运行时只读"模式，与 `ToolRegistry` 一致。v1 不支持运行时安装/卸载 Skill。若 P2+ 引入运行时变更，需改用 `ConcurrentDictionary`。

---

## 十二、配置系统

在 `appsettings.json` 中增加 Skills 配置节：

```json
{
  "Skills": {
    "Enabled": true,
    "ProjectSkillsPath": ".starag/skills",
    "ShellTimeout": 10,
    "MaxSystemPromptSkills": 20,
    "MaxDescriptionLength": 256
  }
}
```

```csharp
public class SkillsOptions
{
    public bool Enabled { get; set; } = true;
    public string ProjectSkillsPath { get; set; } = ".starag/skills";
    public int ShellTimeout { get; set; } = 10;
    public int MaxSystemPromptSkills { get; set; } = 20;
    public int MaxDescriptionLength { get; set; } = 256;
}
```

---

## 十三、Program.cs 集成

```csharp
// === Skill 系统初始化 ===
var skillsOptions = config.GetSection("Skills").Get<SkillsOptions>() ?? new SkillsOptions();

if (skillsOptions.Enabled)
{
    var shellExecutor = new PowerShellExecutor(
        psPath, workingDirectory,
        loggerFactory.CreateLogger<PowerShellExecutor>());
    var skillParser = new SkillParser();
    var skillRenderer = new SkillRenderer(
        shellExecutor, skillsOptions,
        loggerFactory.CreateLogger<SkillRenderer>());
    var skillRegistry = new SkillRegistry(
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

    // 创建 AgentLoop（增加 skillRegistry + skillRenderer 参数）
    var agent = new AgentLoop(
        llmClient, toolRegistry,
        skillRegistry, skillRenderer,  // 新增
        agentOptions, llmOptions, ui, renderer,
        loggerFactory.CreateLogger<AgentLoop>());

    startupLogger.LogInformation("Skill system enabled, {Count} skills loaded",
        skillRegistry.GetAll().Count);
}
```

> **向后兼容**：`AgentLoop` 构造函数的 `ISkillRegistry?` 和 `ISkillRenderer?` 参数设为可空并给默认值 `null`。当 `skillRegistry` 为 null 时，`ProcessUserInput` 中的 `/command` 检测分支被跳过，行为与修改前完全一致。这样不需要修改现有测试代码。

---

## 十四、安全模型

### 14.1 威胁分析

| 威胁 | 入口 | 风险 | 缓解措施 |
|------|------|------|----------|
| 恶意 SKILL.md 中的 Shell 命令 | 项目级 `.starag/skills/` | 高：clone 恶意仓库即可执行任意命令 | Shell 命令执行日志 + 首次信任提示 |
| Agent 过度激活 Skill | `activate_skill` 工具 | 中：不必要的 token 消耗和 Shell 执行 | System Prompt 明确限制激活条件 |
| `$ARGUMENTS` 注入到 Shell 上下文 | 用户输入的参数 | 中：精心构造的参数可能执行恶意命令 | 渲染管线顺序保证 + Skill 作者安全指导 |

### 14.2 缓解措施

**Shell 命令可审计**：所有 Shell 预处理命令通过 `OnShellPreprocess` 回调通知 UI 层展示，并写入 Information 级日志。用户可以看到 Skill 执行了哪些命令。

**渲染管线安全**：参数替换在 Shell 执行之前完成。Skill 作者不应在 `` !`command` `` 中引用 `$ARGUMENTS`。文档中明确此安全约束。

**`DisableModelInvocation` 拦截**：标记为仅用户触发的 Skill（如 deploy、commit）不会被 LLM 自动激活。

### 14.3 未来增强（P2+）

- 项目级 Skill 首次使用时的信任确认弹窗
- Shell 命令白名单机制
- `allowed-tools` 字段限制 Skill 可用的工具集

---

## 十五、内置命令

| 命令 | 说明 |
|------|------|
| `/skills` | 列出所有已注册的 Skill（名称、描述、来源） |
| `/help` | 显示帮助信息（含内置命令和 Skill 列表） |

这些命令在 `ProcessUserInput` 中处理，不走 Skill 流程。

---

## 十六、依赖与新增 NuGet 包

**无新增依赖**。

| 功能 | 方案 | 理由 |
|------|------|------|
| YAML 解析 | 手工解析（支持的 YAML 子集已明确文档化） | 字段少且扁平，避免引入 YamlDotNet |
| Shell 执行 | `System.Diagnostics.Process`（通过 `IShellExecutor`） | .NET 内置 |
| 正则匹配 | `System.Text.RegularExpressions` | .NET 内置 |

---

## 十七、测试策略

### 17.1 单元测试

| 测试目标 | 关键用例 |
|----------|---------|
| `SkillParser` | 正常解析（LF 和 CRLF）、缺少 frontmatter、缺少必需字段、空 body、未知字段保留到 ExtraFields、包含冒号的 description |
| `SkillRenderer` | 参数替换（0个/1个/多个参数）、`$ARGUMENTS[N]` 索引越界、mock `IShellExecutor` 测试 Shell 超时和错误 |
| `SkillRegistry` | 目录扫描、优先级覆盖（不依赖扫描顺序）、FindByName、内嵌 Skill 注册和加载、文件读取失败返回 null |
| `ActivateSkillTool` | 正常激活、Skill 不存在、`DisableModelInvocation` 拦截、`.RootElement.Clone()` 验证 |
| `SkillPromptBuilder` | 空列表、超过 maxCount 截断、description 截断 |
| `ProcessUserInput` | `/skills` 和 `/help`、有效 Skill、未知命令、`UserInvocable=false`、普通文本 pass-through |

### 17.2 集成测试

使用 `FakeLlmClient` + mock `IShellExecutor` 模拟以下场景：

1. **用户 `/command` 调用**：验证 Skill 内容被正确注入为 UserMessage
2. **Agent 自动触发**：LLM 返回 `activate_skill` 工具调用 → 验证内容作为 ToolResult 返回
3. **参数传递**：`/review src/` → 验证 `$ARGUMENTS` 被替换
4. **优先级覆盖**：创建临时目录，项目级 Skill 覆盖用户级同名 Skill
5. **标准兼容性**：用 Claude Code 官方 Skill 仓库中的 SKILL.md 作为测试数据

### 17.3 AgentLoop 测试兼容性

`AgentLoop` 构造函数新增的 `ISkillRegistry?` 和 `ISkillRenderer?` 参数默认为 `null`，现有测试代码无需修改。

---

## 十八、实现优先级

| 优先级 | 功能 | 说明 |
|--------|------|------|
| **P0** | SKILL.md 解析 | `SkillParser`（frontmatter → `ParsedSkillFile`） |
| **P0** | Skill 发现与注册 | `SkillRegistry`（目录扫描、优先级覆盖） |
| **P0** | `/command` 调用 | `ProcessUserInput` + 参数替换（`$ARGUMENTS`） |
| **P0** | 配置系统 | `SkillsOptions` + appsettings.json |
| **P1** | Agent 自动发现 | `ActivateSkillTool` + `SkillPromptBuilder` |
| **P1** | Shell 预处理 | `IShellExecutor` + `` !`command` `` 渲染 |
| **P1** | `shell` 字段识别 | 识别 `shell: bash` 并给出不兼容警告 |
| **P2** | 执行隔离 | 子代理 fork 模式 |
| **P2** | 工具权限控制 | `allowed-tools` 限制 |
| **P2** | 安全增强 | 首次信任确认、Shell 白名单 |
| **P3** | 插件/分发系统 | 远程安装、市场浏览 |

---

## 十九、未来扩展（P2+，本期不实现）

| 功能 | 扩展点 | 说明 |
|------|--------|------|
| 子代理隔离 | `SkillMetadata` 增加 `Context` 字段 | `fork` 模式在独立上下文执行 |
| 工具权限 | `SkillMetadata` 增加 `AllowedTools` | 限制 Skill 可用的工具集 |
| 文件注入 `@{path}` | `SkillRenderer` 增加处理阶段 | Gemini 风格的文件内容嵌入 |
| 远程安装 | `ISkillRegistry` 增加 `InstallAsync` | 从 Git 仓库下载 Skill（依赖 `Version` 字段） |
| Skill 内嵌 scripts | 按需加载 `scripts/` 目录 | 执行 Skill 目录下的脚本 |
| Skill 启用/禁用 | 配置文件中标记 `enabled: false` | 无需删除文件即可禁用 |
| `/skill-create` 脚手架 | 内置命令 | 模板生成，降低 Skill 创建门槛 |
| Token 预算控制 | `SkillPromptBuilder` 增加 budget 参数 | 参考 Claude Code 的 context window 1% 策略 |
| Skill 上下文释放 | `ConversationHistory` 增加标记清理 | 长对话中释放已完成 Skill 的注入内容 |

---

## 二十、设计决策记录

### D1: Skill 激活通过 `activate_skill` 工具而非硬编码匹配

**选项 A**：在 AgentLoop 中实现关键词 / embedding 匹配引擎
**选项 B**：通过 System Prompt + `activate_skill` 工具让 LLM 自行判断
**选择 B**。理由：
- 避免自建匹配引擎的复杂度和准确性问题
- LLM 的语义理解远优于关键词匹配
- 符合现有 Tool 调用模式，零额外学习成本
- `DisableModelInvocation` 在工具层即可拦截

**注意事项**：需在 System Prompt 中明确限制激活条件（"仅在高度匹配时"），并在 ActivateSkillTool 返回内容开头添加指令性 meta-prompt 以提高 LLM 的指令遵循度。

### D2: 不引入 YamlDotNet 依赖

当前 frontmatter 仅扁平 key-value 字段，手工解析可覆盖。已明确文档化支持的 YAML 子集和限制。当需要支持嵌套结构时再引入。

### D3: `/command` 拦截在 AgentLoop 而非 IUserInterface

`IUserInterface` 职责是 I/O 抽象，命令解析属于业务逻辑。放在 AgentLoop 中更内聚，也便于测试（mock `ISkillRegistry` 即可）。

### D4: Skill 内容注入为用户消息而非 System Prompt 追加

System Prompt 在整个会话中持久存在，而 Skill 是一次性指令。注入为用户消息更符合语义，也避免 System Prompt 无限膨胀。

### D5: Shell 执行通过共享 IShellExecutor 而非独立实现

~~v1.0: SkillRenderer 直接创建 Process~~
**v1.1**: 提取 `IShellExecutor` 接口 + `PowerShellExecutor` 实现，`ExecutePowerShellTool` 和 `SkillRenderer` 共用。统一使用 `-EncodedCommand`、并发读取 stdout/stderr、超时后 kill 进程树。消除重复实现，保证行为一致。

### D6: SkillSource 枚举数值对齐优先级语义

~~v1.0: Project=0, User=1, BuiltIn=2（数值与优先级反向）~~
**v1.1**: `BuiltIn=0, User=1, Project=2`（数值越大优先级越高），覆盖逻辑使用 `>=` 比较，不依赖扫描顺序。

### D7: ISkillParser 直接返回强类型

~~v1.0: 返回 Dictionary<string, string>，MapToMetadata 散落在 SkillRegistry 中~~
**v1.1**: 返回 `ParsedSkillFile` 强类型，字段验证和映射内聚在 Parser 中。Registry 只需补充 `Source` / `FilePath` 等运行时上下文。

### D8: 内嵌 Skill 使用内存内容而非虚拟 FilePath

~~v1.0: RegisterBuiltIn(string skillMdContent) + required FilePath 存在矛盾~~
**v1.1**: `SkillMetadata.FilePath` 改为可空。内嵌 Skill 通过 `RawContent` 字段存储内容。`LoadBody` 方法区分两种加载路径。
