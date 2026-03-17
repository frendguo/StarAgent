# StarAgent TUI 改造方案

> 编写日期：2026-03-17
> 基于：[ui-arch-research.md](ui-arch-research.md)（行业调研）+ [research.md](research.md)（技术选型）
> 目标：将 StarAgent 从"增强控制台"升级为现代 Agent TUI

---

## 一、现状评估

### 1.1 已完成的工作

上一轮迭代已经完成了大量基础设施建设：

| 已完成 | 实现位置 |
|--------|----------|
| 渲染策略解耦 (IAgentOutputRenderer) | `AgentLoop/IAgentOutputRenderer.cs` |
| PlainTextRenderer + SpectreRenderer | `AgentLoop/PlainTextRenderer.cs`, `SpectreRenderer.cs` |
| 自定义 Braille Spinner（80ms 帧间隔） | `AgentLoop/ConsoleSpinner.cs` |
| 工具调用面板（Rounded Panel + 参数 JSON） | `SpectreRenderer.OnToolCallStart()` |
| 思考块灰色显示 + 计时 | `SpectreRenderer.OnThinkingStart/Delta()` |
| Token 用量累计统计 | `SpectreRenderer.OnTokenUsage()` |
| 启动信息面板（Table + Panel） | `SpectreRenderer.RenderStartupInfo()` |
| 彩色输出（角色区分） | SpectreRenderer 全局 |
| Spectre.Console 0.54.0 集成 | `StarAgent.csproj` |

### 1.2 尚未实现

| 缺失项 | 优先级 | 行业参考 |
|--------|--------|----------|
| **持久状态栏**（模型/token/成本/上下文%） | P0 | Claude Code, Codex, Crush |
| **上下文窗口进度条** | P0 | Claude Code 状态栏核心 |
| **会话成本跟踪**（$USD） | P1 | Claude Code, Aider |
| **Git 分支显示** | P1 | Claude Code, Codex |
| **Markdown 渲染**（标题/列表/代码块） | P1 | Aider (Rich), Crush |
| **代码块语法高亮** | P2 | Codex (Ratatui), Aider (Pygments) |
| **Diff 视图**（红绿着色） | P2 | Codex, Aider |
| **输入增强**（多行/历史/补全） | P2 | Claude Code, Crush |
| **主题系统**（暗色/亮色） | P3 | Codex (.tmTheme), Crush (Lipgloss) |
| **会话管理** | P3 | Crush (SQLite) |
| **可折叠思维块** | P2 | Codex (ReasoningSummaryCell) |
| **流式缓冲优化**（80ms 批量） | P1 | 行业最佳实践 |

### 1.3 当前架构限制

**Spectre.Console 不是全屏 TUI 框架**，无法像 Bubble Tea 或 Ratatui 那样独立管理屏幕区域：

| 能力 | Spectre.Console | Bubble Tea / Ratatui |
|------|----------------|---------------------|
| 独立区域更新 | ❌ 需要重绘全屏 | ✅ 每区域独立渲染 |
| Viewport 滚动 | ❌ 无内置组件 | ✅ viewport.Model |
| 焦点路由 | ❌ 无内置机制 | ✅ Focus()/Blur() |
| 持久状态栏 | ❌ 需手动 ANSI | ✅ 布局组件原生支持 |

**设计决策**：不引入 Terminal.Gui 等重框架，而是在 Spectre.Console 基础上用**轻量级 ANSI 控制**补齐缺失能力。理由：
- 当前 SpectreRenderer 已经工作良好，切换框架代价过大
- StarAgent 不需要完整的多窗口管理，只需要"底部固定状态栏"这一个全屏特性
- ANSI 控制序列 + Spectre 组件混合使用是可行的（Claude Code 本身也走这条路）

---

## 二、目标 UI 设计

### 2.1 目标布局

```
╭─ StarAgent ─── claude-sonnet-4 ──────────────────────────────────╮
│                                                                   │
│  You > 帮我分析 src/Program.cs                                    │
│                                                                   │
│  ─── 思考 1.2s ──────────────────────────────────────────────     │
│  用户需要分析文件，我先读取内容...                                │
│                                                                   │
│  ╭─ read_file ──────────────────────────────────────────────╮     │
│  │ {"path": "src/Program.cs"}                               │     │
│  ╰──────────────────────────────────────────────────────────╯     │
│  ✓ read_file done.                                                │
│                                                                   │
│  这是一个 .NET 10 控制台应用的入口文件。主要功能包括：            │
│                                                                   │
│  1. **配置加载** — 从 appsettings.json 读取 LLM 和 Agent 配置    │
│  2. **工具注册** — PowerShell、文件读写、Web 搜索等               │
│  3. **Agent 循环** — Read-Eval-Tool-Loop 模式                     │
│                                                                   │
│  ```csharp                                                        │
│  var agent = new AgentLoop(llmClient, toolRegistry, ...);         │
│  await agent.RunAsync(cts.Token);                                 │
│  ```                                                              │
│                                                                   │
│  > █                                                              │
│                                                                   │
├───────────────────────────────────────────────────────────────────┤
│  claude-sonnet-4 │ ██████░░░░ 32% │ 1.2K in + 856 out │ $0.03   │
╰───────────────────────────────────────────────────────────────────╯
```

### 2.2 核心 UI 元素

| 元素 | 说明 |
|------|------|
| **状态栏（底部）** | 固定在终端底部，不随内容滚动，显示模型/上下文/token/成本 |
| **对话流** | 顺序输出，支持流式追加，包含用户消息、思维块、工具卡片、AI 回复 |
| **输入提示符** | `> ` 前缀，单行默认 |
| **工具面板** | Rounded Panel 显示工具名+参数，完成后显示状态标记 |
| **思维块** | 灰色分隔线 + 计时，思维内容灰色文本 |

---

## 三、分阶段实施计划

### Phase 1：状态栏系统

**目标**：在终端底部显示固定的状态栏，实时更新 token/成本/上下文信息。

#### 1.1 StatusBar 组件

新建 `AgentLoop/StatusBar.cs`，基于 ANSI 转义码实现底部固定渲染：

```
设计思路：
- 使用 ANSI 光标保存/恢复 + 绝对定位将状态栏锚定在终端最后一行
- 主内容区域设置 scrolling region（ANSI CSI r），排除底部状态栏行
- 状态栏更新独立于主内容输出，通过定时器或事件触发

核心 ANSI 序列：
- ESC[s / ESC[u — 保存/恢复光标位置
- ESC[{row};{col}H — 绝对光标定位
- ESC[{top};{bottom}r — 设置滚动区域
```

**状态栏内容**：

```
模型名 │ ██████░░░░ 32% │ 1.2K in + 856 out │ $0.03 │ main │ 2m30s
```

| 字段 | 数据源 | 更新时机 |
|------|--------|----------|
| 模型名 | `LlmOptions.Model` | 启动时 |
| 上下文进度条 | 累计 token / MaxContextWindow | 每次 LLM 响应后 |
| Token 计数 | `LlmResponse.InputTokens/OutputTokens` | 每次 LLM 响应后 |
| 会话成本 | 基于 token 数和模型定价计算 | 每次 LLM 响应后 |
| Git 分支 | `git rev-parse --abbrev-ref HEAD` | 启动时 + 可选定时刷新 |
| 运行时长 | `Stopwatch` 从启动开始计时 | 定时刷新（每 30s） |

#### 1.2 修改文件清单

| 文件 | 修改内容 |
|------|----------|
| **新建** `AgentLoop/StatusBar.cs` | 状态栏组件（ANSI 固定定位 + 格式化渲染） |
| **新建** `AgentLoop/StatusBarData.cs` | 状态栏数据模型（ModelName, UsedTokens, TotalTokens, Cost 等） |
| `IAgentOutputRenderer.cs` | 添加 `void UpdateStatusBar(StatusBarData data)` 方法（默认空实现） |
| `SpectreRenderer.cs` | 持有 StatusBar 实例，在 `OnTokenUsage` 时更新状态栏 |
| `AgentLoop.cs` | 在 MessageCompleteEvent 后调用 `UpdateStatusBar` |
| `Program.cs` | 初始化 StatusBar，传入模型名等静态信息 |

#### 1.3 上下文进度条

```
计算公式：
  usedPercent = (totalInputTokens + totalOutputTokens) / maxContextWindow × 100

显示格式：
  < 70%  →  绿色  ██████░░░░ 58%
  70-90% →  黄色  ████████░░ 82%
  > 90%  →  红色  █████████░ 95%

maxContextWindow 来源：
  - claude-sonnet-4: 200K (appsettings.json 配置 or 根据模型名推断)
```

#### 1.4 成本计算

新建 `LLM/TokenPricing.cs`：

```
定价表（可配置，内置默认值）：
  claude-sonnet-4:     $3/M input,  $15/M output
  claude-haiku-4.5:    $0.8/M input, $4/M output
  claude-opus-4:       $15/M input, $75/M output

计算：
  cost = (inputTokens × inputPrice + outputTokens × outputPrice) / 1_000_000
```

#### 1.5 验收标准

- [ ] 终端底部始终显示一行状态栏，不随内容滚动
- [ ] 每次 LLM 响应后状态栏 token/成本实时更新
- [ ] 上下文进度条颜色随使用率变化（绿→黄→红）
- [ ] 终端窗口大小变化时状态栏自适应
- [ ] PlainTextRenderer 不受影响（StatusBar 仅在 SpectreRenderer 中启用）

---

### Phase 2：Markdown 渲染 + 代码高亮

**目标**：将 LLM 回复中的 Markdown 格式化渲染到终端。

#### 2.1 技术方案

使用 **Markdig**（.NET 最流行的 Markdown 解析库）解析 + **Spectre.Console Markup** 渲染：

```
流程：
  LLM 文本流 → 累积缓冲 → 段落完整后解析 → Markdig AST → Spectre Markup 输出
```

**关键挑战：流式 Markdown 渲染**

LLM 文本是逐 token 流式到达的，但 Markdown 语法需要完整结构才能解析（如 ``` 代码块需要开始和结束标记）。

```
解决策略：双模式渲染
  - 默认模式：直接流式输出原始文本（当前行为）
  - 段落完成后：回溯渲染 Markdown 格式

实现方式：
  1. 流式文本直接输出（无延迟，用户立即看到内容）
  2. 检测到完整段落（连续两个 \n）时，触发 Markdown 格式化
  3. 代码块特殊处理：检测到 ``` 开始标记后进入"代码模式"，
     累积直到闭合 ```，一次性渲染高亮代码块
```

#### 2.2 新建文件

| 文件 | 职责 |
|------|------|
| **新建** `Rendering/MarkdownRenderer.cs` | Markdig 解析 + Spectre Markup 转换 |
| **新建** `Rendering/CodeHighlighter.cs` | 代码块语法高亮（基于关键字着色，轻量实现） |
| **新建** `Rendering/StreamBuffer.cs` | 流式文本缓冲管理（段落检测 + 代码块检测） |

#### 2.3 代码高亮方案

不引入外部语法高亮引擎（如 TextMateSharp），而是实现**轻量级关键字着色**：

```
支持语言（优先级）：
  1. C#     — 关键字（var, class, async, await 等）+ 字符串 + 注释
  2. JSON   — key/value 着色
  3. Shell  — 命令 + 参数 + 管道
  4. 通用   — 字符串（绿色）、数字（青色）、注释（灰色）

渲染方式：
  代码块 → 识别语言标记 → 分词 → 关键字着色 → 输出到 Spectre Panel

示例输出：
  ╭─ csharp ─────────────────────────────╮
  │ var config = new Config();           │  // "var" 蓝色, "Config" 青色
  │ config.Load(path, Encoding.UTF8);    │  // 字符串 绿色
  │ return config;                       │  // "return" 蓝色
  ╰──────────────────────────────────────╯
```

#### 2.4 Markdown 渲染映射

| Markdown 元素 | Spectre 渲染 |
|---------------|-------------|
| `# 标题` | `[bold underline]标题[/]` |
| `## 二级标题` | `[bold]二级标题[/]` |
| `**粗体**` | `[bold]粗体[/]` |
| `*斜体*` | `[italic]斜体[/]` |
| `` `内联代码` `` | `[yellow on grey23]内联代码[/]` |
| ```` ``` 代码块 ``` ```` | `Panel` + 语法高亮 |
| `- 列表项` | `  • 列表项` |
| `1. 有序列表` | `  1. 列表项` |
| `> 引用` | `[dim]│ 引用内容[/]` |
| `---` | `Rule()` 组件 |

#### 2.5 流式缓冲优化

修改 `SpectreRenderer.OnTextDelta()`，引入时间窗口批量刷新：

```
策略：
  - 每次 OnTextDelta 将文本追加到 StringBuilder
  - 80ms 定时器触发刷新：将缓冲区内容一次性输出
  - 遇到代码块开始标记（```）时切换到"代码累积模式"
  - 代码块闭合后一次性渲染高亮面板

好处：
  - 减少终端刷新次数（从每 token 一次 → 每 80ms 一次）
  - 避免高速流式输出时的闪烁和性能问题
  - 代码块整体渲染而非逐字符拼凑
```

#### 2.6 验收标准

- [ ] Markdown 标题、粗体、列表等在终端中格式化显示
- [ ] 代码块以 Panel + 语法着色形式渲染
- [ ] 流式输出延迟感不超过 100ms（用户几乎感觉不到缓冲）
- [ ] 纯文本模式（PlainTextRenderer）不受影响
- [ ] CJK 字符不导致面板边框错位

---

### Phase 3：Diff 视图

**目标**：WriteFile 等工具的文件修改以彩色 Diff 形式展示。

#### 3.1 技术方案

```
触发条件：
  WriteFileTool 执行时，如果目标文件已存在，生成 diff

数据流：
  1. WriteFileTool.ExecuteAsync() 执行前读取原文件内容
  2. 写入新内容后，计算 unified diff
  3. 将 diff 数据附加到 ToolResult 中
  4. SpectreRenderer 识别 diff 数据并渲染彩色视图
```

#### 3.2 修改文件

| 文件 | 修改内容 |
|------|----------|
| **新建** `Rendering/DiffRenderer.cs` | Unified diff 着色渲染 |
| **新建** `Rendering/DiffGenerator.cs` | 简单的行级 diff 算法（LCS） |
| `Tools/WriteFileTool.cs` | 执行前保存旧内容，结果中附加 diff |
| `IAgentOutputRenderer.cs` | 添加 `void OnDiff(string filePath, string diff)` 方法 |
| `SpectreRenderer.cs` | 实现 diff 渲染（红删除/绿添加） |

#### 3.3 Diff 渲染格式

```
╭─ src/Program.cs (modified) ───────────────────────╮
│ @@ -42,3 +42,3 @@                                 │
│   var config = new Config();                       │
│ - config.Load(path);                               │  ← 红色
│ + config.Load(path, Encoding.UTF8);                │  ← 绿色
│   return config;                                   │
╰───────────────────────────────────────────────────╯
  +1 -1 lines changed
```

#### 3.4 验收标准

- [ ] WriteFileTool 修改已有文件时显示彩色 diff
- [ ] 新建文件时不显示 diff（无旧内容）
- [ ] 删除行红色、添加行绿色、上下文行默认色
- [ ] 大文件 diff 折叠（超过 50 行变更仅显示摘要）

---

### Phase 4：输入增强

**目标**：提升用户输入体验，支持多行编辑和命令历史。

#### 4.1 输入历史

```
功能：
  - ↑/↓ 方向键循环浏览历史输入
  - 历史存储在内存中（当前会话）
  - 可选：持久化到 %appdata%\StarAgent\history.txt

实现：
  修改 ConsoleUserInterface.ReadInput()
  - 拦截 ConsoleKey.UpArrow / DownArrow
  - 维护 List<string> _history + int _historyIndex
```

#### 4.2 多行输入

```
功能：
  - Shift+Enter 或 \ + Enter 创建新行
  - Enter 提交

实现难度：
  标准 Console.ReadLine() 不支持多行和按键拦截
  需要切换到逐字符读取模式 (Console.ReadKey)
```

#### 4.3 斜杠命令

```
支持命令：
  /help     — 显示帮助信息
  /clear    — 清屏 + 重置对话历史
  /model    — 显示/切换当前模型
  /tools    — 列出已注册工具
  /exit     — 退出

实现：
  AgentLoop.RunAsync() 中 ReadInput 后检查 "/" 前缀
  分发到对应处理方法
```

#### 4.4 修改文件

| 文件 | 修改内容 |
|------|----------|
| `IUserInterface.cs` | 扩展 ReadInput 返回结构（含是否斜杠命令标记） |
| `AgentLoop/ConsoleUserInterface.cs` | 重写为逐字符输入 + 历史导航 + 多行支持 |
| **新建** `AgentLoop/InputHistory.cs` | 输入历史管理器 |
| **新建** `AgentLoop/SlashCommandHandler.cs` | 斜杠命令分发 |
| `AgentLoop.cs` | 主循环中添加斜杠命令拦截 |

#### 4.5 验收标准

- [ ] ↑/↓ 可浏览历史输入
- [ ] 斜杠命令 `/help`, `/clear`, `/exit` 正常工作
- [ ] 多行输入通过 `\` + Enter 实现
- [ ] TestUserInterface 不受影响

---

### Phase 5：高级特性（按需）

#### 5.1 主题系统

```
appsettings.json:
  "UI": {
    "Theme": "Auto"  // "Auto" | "Dark" | "Light"
  }

Auto 模式检测：
  - Windows: 读取注册表 AppsUseLightTheme
  - 终端: 检测 COLORFGBG 环境变量

实现：
  新建 Rendering/Theme.cs 定义颜色映射表
  SpectreRenderer 从 Theme 获取颜色而非硬编码
```

#### 5.2 会话管理

```
功能：
  - 对话历史持久化到 JSON 文件
  - 会话恢复（--resume 参数）
  - 自动标题生成

存储位置：%appdata%\StarAgent\sessions\{id}.json
```

#### 5.3 可折叠思维块

```
当前：思维内容始终完整显示
目标：默认折叠，显示摘要行 + 耗时，按键展开

实现挑战：
  终端没有"折叠"原语，需要用 ANSI 序列模拟
  或简化为：仅显示 "─── 思考 1.2s ───" 摘要行（不显示思维内容）
  通过 /verbose 命令切换是否显示思维细节
```

---

## 四、技术方案详解

### 4.1 状态栏 ANSI 实现

这是整个改造的核心技术难点。Spectre.Console 无内置持久状态栏，需要手动控制：

```
方案 A：Scrolling Region（推荐）
  1. 启动时设置滚动区域 ESC[1;{rows-1}r，排除最后一行
  2. 主内容在滚动区域内正常输出
  3. 状态栏通过 ESC[{rows};1H 定位到最后一行渲染
  4. 终端大小变化时（SIGWINCH / Console.WindowHeight）重新设置

方案 B：每次输出后重绘
  1. 不设置滚动区域
  2. 每次 Write/MarkupLine 后，在最后一行重绘状态栏
  3. 简单但状态栏会被内容覆盖后闪烁

方案 C：标准输出后光标定位
  1. 每次输出后保存光标位置
  2. 跳转到底部渲染状态栏
  3. 恢复光标位置继续输出

推荐方案 A，因为它最接近 Claude Code / Codex 的实现方式。
```

### 4.2 StatusBar 类设计

```csharp
public class StatusBar : IDisposable
{
    // 状态数据
    public string ModelName { get; set; }
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }
    public int MaxContextTokens { get; set; }
    public decimal CostUsd { get; set; }
    public string? GitBranch { get; set; }
    public Stopwatch SessionTimer { get; }

    // 渲染方法
    public void Render();         // 渲染到底部固定行
    public void SetupScrollRegion();  // 初始化滚动区域
    public void OnResize();       // 终端大小变化时重新设置

    // 格式化
    private string FormatContextBar();  // ██████░░░░ 32%
    private string FormatTokens();      // 1.2K in + 856 out
    private string FormatCost();        // $0.03
    private string FormatDuration();    // 2m30s
}
```

### 4.3 IAgentOutputRenderer 扩展

```csharp
// 新增方法（默认空实现，不影响 PlainTextRenderer）
public interface IAgentOutputRenderer
{
    // ... 现有方法 ...

    /// <summary>更新状态栏数据</summary>
    void UpdateStatusBar(StatusBarData data) { }

    /// <summary>渲染文件 diff</summary>
    void OnDiff(string filePath, string unifiedDiff) { }

    /// <summary>初始化状态栏（设置滚动区域等）</summary>
    void InitializeStatusBar(string modelName, int maxContextTokens) { }

    /// <summary>清理状态栏（恢复滚动区域）</summary>
    void CleanupStatusBar() { }
}
```

### 4.4 SpectreRenderer 改造

```
当前 OnTokenUsage 实现：
  每次调用时输出一行 "tokens: X in + Y out = Z total"
  这行文本混在对话流中，不够优雅

改造后：
  OnTokenUsage 不再输出文本行
  改为更新 StatusBar 数据并触发状态栏重绘
  Token 信息持续显示在底部状态栏
```

### 4.5 NuGet 依赖规划

| 包 | 用途 | Phase |
|------|------|-------|
| Spectre.Console 0.54.0 | 已有，继续使用 | — |
| Markdig | Markdown 解析 | Phase 2 |
| *(无额外依赖)* | ANSI 状态栏 / Diff / 输入历史 | Phase 1/3/4 |

设计原则：**最小依赖**。ANSI 控制、Diff 算法、输入历史、代码高亮均自行实现，避免引入过多外部库。

---

## 五、实施路线图

```
Phase 1: 状态栏系统                    预计工作量：中
  ├─ StatusBar ANSI 固定定位
  ├─ 上下文进度条（绿→黄→红）
  ├─ Token 计数移入状态栏
  ├─ 成本计算（TokenPricing）
  ├─ Git 分支检测
  ├─ 会话运行时长
  └─ 终端 resize 自适应

Phase 2: Markdown + 代码高亮           预计工作量：大
  ├─ Markdig 集成 + AST→Markup 转换
  ├─ 流式缓冲管理（80ms 批量）
  ├─ 代码块检测 + Panel 渲染
  ├─ 轻量级语法高亮（C#/JSON/Shell）
  └─ CJK 宽度兼容验证

Phase 3: Diff 视图                     预计工作量：小
  ├─ 行级 Diff 算法
  ├─ WriteFileTool diff 集成
  ├─ 彩色 Diff Panel 渲染
  └─ 大 diff 折叠策略

Phase 4: 输入增强                      预计工作量：中
  ├─ 逐字符输入引擎
  ├─ 历史导航（↑/↓）
  ├─ 斜杠命令系统
  └─ 多行输入（\ + Enter）

Phase 5: 高级特性（按需）              预计工作量：按需
  ├─ 主题系统
  ├─ 会话持久化
  └─ 思维块折叠
```

---

## 六、风险与缓解

| 风险 | 影响 | 缓解 |
|------|------|------|
| ANSI Scrolling Region 在 Windows 旧终端不支持 | 状态栏失效 | 检测终端能力，不支持时降级为"每轮结束后打印状态行" |
| 流式 Markdown 渲染中断（如 ``` 未闭合） | 显示异常 | 超时机制：未闭合代码块 3s 后强制输出原始文本 |
| CJK 字符宽度导致状态栏错位 | 状态栏显示错乱 | 使用 `StringInfo.GetTextElementEnumerator` 计算实际显示宽度 |
| Console.ReadKey 在管道模式不可用 | 输入增强失效 | 检测 `Console.IsInputRedirected`，管道模式退回 ReadLine |
| 高频状态栏刷新导致闪烁 | 视觉干扰 | 防抖：300ms 内多次更新合并为一次渲染（与 Claude Code 一致） |

---

## 七、测试策略

### 7.1 单元测试

```
StatusBar 测试：
  - FormatContextBar 在不同百分比下的颜色和字符正确
  - FormatCost 金额格式化（$0.00 ~ $99.99）
  - TokenPricing 各模型计价正确

MarkdownRenderer 测试：
  - 标题/粗体/列表/代码块的 Markup 输出正确
  - CJK 内容的 Panel 宽度正确

DiffGenerator 测试：
  - 插入/删除/修改行的 unified diff 输出正确
  - 空文件/相同文件的边界情况
```

### 7.2 集成测试

```
现有测试适配：
  - FakeLlmClient + TestUserInterface 继续使用
  - 新增 FakeStatusBar 或 mock IAgentOutputRenderer 新方法
  - 验证 AgentLoop 在各 Phase 后的事件调用序列不变
```

### 7.3 视觉验证

```
由于终端 UI 难以自动化测试，关键视觉效果需手动验证：
  - Windows Terminal + PowerShell 7
  - VS Code 集成终端
  - cmd.exe（降级测试）
  - 管道重定向（ANSI 码不泄漏测试）
```

---

## 八、参考资源

| 资源 | 用途 |
|------|------|
| [ui-arch-research.md](ui-arch-research.md) | 行业 TUI 架构调研 |
| [research.md](research.md) | 技术选型和详细设计 |
| [Spectre.Console 文档](https://spectreconsole.net/) | Markup/Panel/Table API |
| [ANSI Escape Codes 参考](https://en.wikipedia.org/wiki/ANSI_escape_code) | Scrolling Region, 光标控制 |
| [Markdig GitHub](https://github.com/xoofx/markdig) | .NET Markdown 解析库 |
| [Claude Code StatusLine 文档](https://code.claude.com/docs/en/statusline) | 状态栏设计参考 |
| [Codex CLI TUI 架构](https://deepwiki.com/openai/codex/3.2-tui-implementation) | HistoryCell/ChatWidget 参考 |
