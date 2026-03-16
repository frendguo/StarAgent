# Terminal UI 研究报告

> 研究日期: 2026-03-16
> 修订日期: 2026-03-16（根据评审团反馈修订）
> 目标: 调研主流 AI CLI 工具的终端 UI 实现，为 StarAgent TUI 优化提供方案参考

---

## 一、StarAgent 当前 TUI 现状

### 1.1 现有实现

当前 UI 实现极为简洁，仅使用 `System.Console` 纯文本输出：

| 方面 | 现状 |
|------|------|
| 颜色支持 | 无（纯文本） |
| 格式化 | 方括号标签 + 纯文本 |
| 流式输出 | 支持（逐字符） |
| Markdown 渲染 | 无 |
| Spinner/进度 | 无 |
| Diff 视图 | 无 |
| 主题 | 无 |

### 1.2 当前输出示例

```
=== StarAgent ===
LLM Provider: Anthropic
Model: claude-sonnet-4-20250514
...
> 用户输入

[思考中]
思考内容逐字符流式输出...
[回答]
回答内容逐字符流式输出...

[read_file]({"path":"/path/to/file.txt"})
[read_file] Done.
```

### 1.3 关键代码路径

- `IUserInterface` — 仅 3 个方法: `ReadInput()`, `Write()`, `WriteLine()`
- `AgentLoop.cs:L71-106` — 流式事件处理，`[思考中]`/`[回答]` 标签
- `AgentLoop.cs:L160` — 工具调用显示: `[tool_name]({args_json})`
- `Program.cs:L98-104` — 启动信息输出（直接调用 `Console.WriteLine`，绕过了 `IUserInterface`）

### 1.4 现有问题

- UI 渲染逻辑（`[思考中]`/`[回答]` 标签、工具调用格式）直接硬编码在 `AgentLoop.cs` 中，与核心业务逻辑耦合严重
- `Program.cs` 启动信息直接调用 `Console.WriteLine`，未通过 `IUserInterface` 抽象
- `Program.cs:L67` 配置了 `builder.AddConsole()` 的日志输出，未来 Rich UI 输出会与 Console Logger 混在一起
- `InputJsonDeltaEvent` 工具参数是流式增量到达的，当前在 `MessageCompleteEvent` 后才组装完整

---

## 二、竞品 TUI 研究

### 2.1 Claude Code

**技术栈**: React + Ink（终端中的 React）+ Yoga（Flexbox 布局）

**UI 结构**:
```
┌─────────────────────────────────────────┐
│  StatusBar: 模型 | 上下文 | 成本 | 分支  │  ← 状态栏（实时数据）
├─────────────────────────────────────────┤
│                                         │
│  MessageHistory（可滚动）               │  ← 消息历史
│  ├─ User: ...                           │
│  ├─ Assistant: ...                      │
│  └─ Tool: [read_file] → 结果面板       │
│                                         │
├─────────────────────────────────────────┤
│  > 输入区域（支持多行、Vim 模式）       │  ← 输入框
└─────────────────────────────────────────┘
```

**核心特点**:
- **6 种主题**: 深色/浅色 × 标准/色盲友好/ANSI
- **Spinner 动画**: `⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏` + 184 个思考动词
- **状态栏**: 模型、上下文窗口使用率（▓ 进度条）、成本、Git 分支
- **思考块**: 灰色斜体，Ctrl+O 切换显示
- **工具调用**: 分面板显示，文件路径支持 OSC 8 超链接
- **输入增强**: Shift+Enter 多行、Tab 补全建议、Vim 模式

**设计哲学**:
- 灰色构建结构，颜色传达状态
- "你能感受到但看不见的微妙变化"
- 间距基数 4px，边框 flat approach

---

### 2.2 OpenAI Codex CLI

**技术栈**: React + Ink（与 Claude Code 类似）

**GitHub Stars**: ~65.4k

**核心特点**:
- **审批模式可视化**: suggest（只读）→ auto-edit（允许编辑）→ full-auto（完全自主）
- **沙箱指示器**: 颜色编码显示当前安全级别
- **文件变更**: 内联 Diff 视图，绿色(+)/红色(-) 标记
- **Spinner**: 简洁的旋转动画 + "Thinking..." 文本
- **网络沙箱**: 可视化显示网络隔离状态

**工具调用显示**:
```
╭─ shell ──────────────────────╮
│ $ ls -la                     │
│ → total 24                   │
│   -rw-r--r-- 1 user ...     │
╰──────────────────────────────╯
```

---

### 2.3 Aider

**技术栈**: Python + Rich 库

**GitHub Stars**: ~40.7k | **下载量**: 520万+ PyPI

**核心特点**:
- **多 Diff 格式**: unified、whole-file、architect-mode、editor-diff
- **Git 深度集成**: 自动 commit + 可读的 commit message
- **语法高亮**: 通过 Rich/Pygments 实现代码着色
- **Token 使用率**: 实时显示消耗和成本
- **Markdown 渲染**: Rich 的 Markdown 组件渲染标题、列表、代码块
- **流式输出**: 通过 Rich 的 `Console.print()` + `end=""` 参数配合自定义 stream_output 方法实现（非 Live 组件）
- **交互模式**: `/add`, `/drop`, `/ask`, `/code` 等斜杠命令

**Aider 输出示例**:
```
Aider v0.82.0
Main model: claude-sonnet-4-20250514 with diff edit format
──────────────────────────────────────────
> /add src/main.py

Added src/main.py to the chat.

> Fix the bug in parse_config

─── Thinking ──────────────────────────
分析 parse_config 函数...

─── Edit: src/main.py ─────────────────
@@ -42,7 +42,7 @@
 def parse_config(path):
-    with open(path) as f:
+    with open(path, encoding='utf-8') as f:
         return json.load(f)

Applied edit to src/main.py
Commit: fix: add utf-8 encoding to parse_config
Tokens: 1,234 sent, 567 received. Cost: $0.02
```

---

### 2.4 Google Gemini CLI

**推出时间**: 2025 年 6 月

**核心特点**:
- **免费开源**: Google 官方 AI 终端代理
- **深度集成 Google Cloud**: 与 GCP 服务无缝对接
- **Agent 模式**: 支持多步骤任务自动执行
- **代表意义**: Google 对 AI CLI 赛道的正式入局，直接对标 Claude Code / Codex CLI

---

### 2.5 GitHub Copilot CLI

**核心特点**:
- **极简 UI**: 单一目的——将自然语言转为 shell 命令
- **三步交互**: 问题 → 建议命令 → 确认执行
- **颜色**: 绿色高亮建议的命令
- **解释模式**: 可选展示命令解释

---

### 2.6 Warp 2.0 (Agentic Development Environment)

**重大更新**: 2025 年 6 月完全重构

**核心特点**:
- **不仅是终端**: 集成代码编辑器 + AI Agent + 终端的一体化开发环境
- **Block 概念**: 每条命令 + 输出为一个可折叠的 Block
- **多模型混合策略**: 支持在不同任务阶段使用不同 AI 模型
- **团队协作**: 共享工作流和 Agent 配置
- **代表方向**: 终端 IDE 化的新趋势

---

### 2.7 shell-gpt (sgpt)

**核心特点**:
- **轻量级**: 纯 Python，依赖少
- **角色系统**: 预定义 Code/Shell/Default 角色
- **流式输出**: 通过 Rich `Console.print()` 配合流式回调实现
- **代码提取**: 从回复中自动提取代码块并着色

---

### 2.8 Amazon Q CLI

**核心特点**:
- **AWS 深度集成**: 针对 AWS 工作流优化的 AI 终端工具
- **自动补全**: 基于 AWS 上下文的智能命令补全
- **代表意义**: 云厂商 AI CLI 赛道的参与者

---

## 三、核心 UI 模式总结

### 3.1 流式文本渲染

**三种粒度**:

| 粒度 | 说明 | 适用场景 |
|------|------|---------|
| Token 级 | 每个 token 立即输出 | 对话文本 |
| 消息级 | 完整句子/段落后输出 | 代码块 |
| 工具级 | 工具执行前后各一次 | Agent Loop |

**最佳实践**: 混合使用 —— 文本用 token 级，代码块用消息级

**缓冲策略**:
```
接收 token → 写入缓冲区 → 遇到断句符号(。！？\n) 或超过时间窗口(50ms) → 刷新到屏幕
```
基于时间窗口的缓冲（如 50ms 刷新间隔）比基于断句符号更可靠，特别是对高速 token 输出场景（50+ tokens/s，如 Haiku 模型）可以有效减少终端刷新开销。

---

### 3.2 工具调用可视化

**标准流程**: 工具名 → 参数（可流式） → 执行状态 → 结果

**参数流式到达问题**: LLM 的工具参数通过 `InputJsonDeltaEvent` 增量到达，在 `MessageCompleteEvent` 后才组装完整。面板渲染有两种策略：
- **策略 A — 延迟绘制**: 等待参数完整后一次性绘制面板。实现简单，但增加延迟感
- **策略 B — 增量更新**: 收到 `ToolUseStartEvent` 时绘制面板框架 + 工具名，后续通过 `InputJsonDeltaEvent` 增量更新参数区域。体验更好，但实现复杂

建议 Phase 1 采用策略 A，Phase 2+ 再升级为策略 B。

**三种展示模式**:

**模式 A: 内联** (适合简单工具)
```
→ read_file("src/main.cs") ... ✓ (1.2s, 45 lines)
```

**模式 B: 面板** (适合复杂工具, Claude Code/Codex 风格)
```
╭─ bash ────────────────────────────╮
│ $ dotnet test --filter "Unit"     │
│                                   │
│ Passed: 23  Failed: 0  Total: 23  │
│ ✓ Completed in 4.2s              │
╰───────────────────────────────────╯
```

**模式 C: 折叠** (适合长结果)
```
▶ read_file("src/main.cs") ─── 45 lines (点击展开)
```

---

### 3.3 思考块 (Extended Thinking)

**标准做法**:
- 默认折叠，显示摘要 + 耗时
- 可展开查看完整内容
- 灰色/斜体区分普通输出
- 显示思考时长

```
💭 思考中 (2.3s) ──────────────────
  分析代码结构...确认 bug 在第42行...
  ─────────────────────────────────
```

---

### 3.4 Spinner/加载指示器

**Claude Code 风格**:
```
⠋ Thinking...
⠙ Analyzing code...
⠹ Planning changes...
```
使用 Braille 字符 `⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏` 制作旋转动画

**Codex 风格**: 简洁的 `Thinking...` + 旋转字符

**最佳实践**: 动画 + 动态文本（告诉用户正在做什么）

**Spinner 生命周期状态机**（关键设计点）:

```
用户输入 → [显示 Spinner: "思考中..."]
         → 收到首个 TextDelta/ThinkingDelta → [停止 Spinner, 开始流式文本]
         → 流式文本结束
         → 遇到 ToolUseStart → [显示 Spinner: "执行 tool_name..."]
         → 工具执行完成 → [停止 Spinner]
         → 下一轮 LLM 调用 → [显示 Spinner: "思考中..."]
         → ...循环直到纯文本响应
```

Spinner 和流式文本**不能同时存在**——Spinner 在等待 LLM 首个 token 时显示，收到首个 token 后必须立即停止，再开始流式文本追加。

---

### 3.5 Diff 渲染

**标准着色**:
- 删除行: 红色背景 `-`
- 新增行: 绿色背景 `+`
- 上下文行: 默认色
- 文件名: 粗体

```diff
─── src/main.cs ───────────────────
@@ -42,3 +42,3 @@
   var config = new Config();
-  config.Load(path);
+  config.Load(path, Encoding.UTF8);
   return config;
```

---

### 3.6 状态栏

**Claude Code 风格**:
```
claude-sonnet-4-20250514 │ ▓▓▓▓▓▓░░░░ 58% context │ $0.42 │ main │ 3 tools
```

**关键信息**: 模型名、上下文窗口使用率、累计成本、Git 分支、可用工具数

**实现注意**: 状态栏需要 token 计数数据，当前 `LlmResponse` 的 `InputTokens/OutputTokens` 仅在日志中使用，需要传递到 UI 层。

---

### 3.7 颜色系统

**语义化颜色方案**:

| 语义 | 颜色 | 用途 |
|------|------|------|
| 用户输入 | 白色/默认 | 用户消息 |
| AI 回复 | 青色/蓝色 | LLM 输出 |
| 思考 | 灰色/暗色 | 思考过程 |
| 成功 | 绿色 | 工具完成、测试通过 |
| 错误 | 红色 | 错误信息、测试失败 |
| 警告 | 黄色 | 警告、注意 |
| 工具名 | 品红/紫色 | 工具标识 |
| 代码 | 带背景 | 代码块 |

**深色/浅色自适应**:
```
亮度 = 0.299×R + 0.587×G + 0.114×B
阈值 128: >128 浅色终端, ≤128 深色终端
```

---

## 四、.NET 技术选型

### 4.1 推荐: Spectre.Console

**为什么选 Spectre.Console**:

| 对比维度 | Spectre.Console | System.Console + ANSI |
|----------|----------------|----------------------|
| 颜色支持 | 开箱即用，自动降级 | 手动写 ANSI 转义码 |
| 面板/表格 | 内置 Panel, Table, Tree | 全部手写 |
| 进度条/Spinner | 内置 Progress, Status | 手写动画循环 |
| Markdown 渲染 | 部分支持（Markup 语法） | 无 |
| 跨平台 | 自动适配 | 需处理平台差异 |
| 测试支持 | 提供 `TestConsole`（`Spectre.Console.Testing`） | 无 |
| 维护成本 | 低 | 高 |

**NuGet**: `Spectre.Console` (~11.2k GitHub stars, .NET 终端 UI 领域最活跃的库)

**关键 API 示例**:

```csharp
// 彩色输出
AnsiConsole.MarkupLine("[bold blue]StarAgent[/] [grey]v1.0[/]");

// 面板
var panel = new Panel("工具执行结果...")
    .Header("[yellow]bash[/]")
    .Border(BoxBorder.Rounded)
    .BorderColor(Color.Grey);
AnsiConsole.Write(panel);

// 状态栏进度条（用 Markup 手动拼接 █░ 字符）
var used = 58;
var bar = new string('█', used / 5) + new string('░', (100 - used) / 5);
AnsiConsole.MarkupLine($"[green]{bar}[/] {used}% context");
```

### 4.2 Spectre.Console 关键限制

在 StarAgent 的流式输出场景中，Spectre.Console 有以下需要注意的限制：

**Status/Live 与流式写入不兼容**:
- `AnsiConsole.Status()` 和 `AnsiConsole.Live()` 运行期间会**接管终端光标控制**，使用 ANSI 清除行序列重绘
- 在其回调 lambda 内部直接调用 `Console.Write()` / `AnsiConsole.Write()` 会与光标管理冲突，产生输出错乱
- **不能**将流式文本写入嵌套在 Status/Live lambda 内

**正确的 Spinner + 流式输出模式**:
```csharp
// ✗ 错误：流式写入嵌套在 Status 内
await AnsiConsole.Status().StartAsync("思考中...", async ctx => {
    await foreach (var evt in llmStream) {
        AnsiConsole.Write(evt.Text);  // 会输出错乱！
    }
});

// ✓ 正确：Spinner 和流式写入交替使用，不同时存在
using var cts = new CancellationTokenSource();
var spinnerTask = ShowSpinnerAsync("思考中...", cts.Token);  // 自定义轻量 spinner

await foreach (var evt in llmStream) {
    if (firstToken) {
        cts.Cancel();           // 停止 spinner
        await spinnerTask;      // 等待 spinner 清理
        ClearSpinnerLine();     // 清除 spinner 行
        firstToken = false;
    }
    AnsiConsole.Write(evt.Text);  // 安全的流式写入
}
```

**线程安全**:
- `AnsiConsole` 的默认实例是线程安全的
- 但 `Live`/`Status` 不支持并发使用
- 自定义 Spinner 需要通过 `lock` 或 `SemaphoreSlim` 保护终端写入

**CJK 双宽字符问题**:
- Spectre.Console 的 Panel 边框、Table 列宽计算依赖字符宽度统计
- CJK 字符（中文、日文等）是双宽字符（占 2 列），历史上某些版本宽度计算有 bug（issue #1353），导致 Panel 边框错位
- StarAgent 的中文 AI 对话场景需要关注此问题，建议在实施时验证当前版本（0.49.x+）的 CJK 表现

### 4.3 Windows 终端兼容性矩阵

StarAgent 定位为 Windows 原生工具，必须考虑不同终端环境：

| 终端环境 | ANSI/VT 支持 | Unicode/Braille | 备注 |
|---------|-------------|-----------------|------|
| Windows Terminal (wt.exe) | 完整 | 完整 | 推荐环境 |
| VS Code 集成终端 | 完整 | 基本正常 | 主要开发环境 |
| cmd.exe (Win10 1607+) | 需启用 VirtualTerminalProcessing | 依赖字体 | Spectre 自动处理 |
| cmd.exe (旧版) | 不支持 | 不支持 | 需降级为纯文本 |
| PowerShell 7 (pwsh) | 完整 | 完整 | |
| SSH 远程连接 | 取决于客户端 | 取决于客户端 | |
| 管道重定向 (`stdout \| less`) | N/A | N/A | 需降级为纯文本 |

Spectre.Console 内置了终端能力自动检测和降级机制，管道重定向场景会自动去除 ANSI 转义码。但需确认终端字体支持 Braille 和 CJK 字符（推荐 Cascadia Code、Noto Sans Mono CJK）。

### 4.4 备选方案

| 库 | 适用场景 | 缺点 |
|----|---------|------|
| Terminal.Gui | 全 TUI 框架（ncurses 风格） | 过重，不适合流式对话 |
| Crayon | 仅颜色 | 功能太少 |
| ShellProgressBar | 仅进度条 | 功能单一 |

---

## 五、StarAgent 优化建议

### 5.1 优先级分层

**P0 - 基础体验提升**:
1. **渲染层解耦** — 从 AgentLoop 提取渲染逻辑（所有后续工作的前置条件）
2. **彩色输出** — 用颜色区分角色（用户/AI/工具/错误）
3. **Spinner 动画** — LLM 思考时显示旋转动画
4. **工具调用美化** — 面板化显示工具名、参数、结果
5. **启动信息美化** — 替换纯文本为格式化表格/面板

**P1 - 中等优先级**:
6. **思考块折叠** — 默认收起，显示摘要 + 耗时
7. **状态栏** — 底部/顶部显示模型、token 用量、成本
8. **流式缓冲优化** — 基于时间窗口（50ms）刷新，减少闪烁
9. **错误/警告着色** — 红色错误、黄色警告

**P2 - 进阶优化**:
10. **Diff 视图** — 文件编辑工具的彩色 Diff 输出
11. **代码块语法高亮** — Markdown 代码块着色
12. **主题系统** — 深色/浅色自适应
13. **Markdown 渲染** — 标题、列表、粗体等格式化

### 5.2 预期效果对比

**Before（当前）**:
```
> 读取 src/main.cs 的内容

[思考中]
用户想读取文件，我来调用 read_file 工具...
[回答]
好的，我来读取文件。
[read_file]({"path":"src/main.cs"})
[read_file] Done.
文件内容如下：
...
```

**After（优化后）**:
```
╭─ StarAgent ─────────────────── claude-sonnet │ ███░░ 32% │ $0.05 ─╮

 You > 读取 src/main.cs 的内容

 💭 思考 (0.8s) ─── 用户想读取文件...

 ╭─ read_file ────────────────────────╮
 │ path: src/main.cs                  │
 │ ✓ 完成 (0.1s, 128 行)             │
 ╰────────────────────────────────────╯

 Assistant > 文件内容如下：

 ┌─ src/main.cs ───────────────────────┐
 │ using System;                        │
 │ namespace StarAgent {                │
 │   class Program {                    │
 │     ...                              │
 │   }                                  │
 │ }                                    │
 └─────────────────────────────────────┘
```

### 5.3 架构设计

#### 核心原则：渲染策略模式

不采用继承式 `IRichUserInterface`（会导致 ISP 违规和运行时类型检查反模式），而是引入独立的 **`IAgentOutputRenderer`** 策略接口，将渲染逻辑完全从 AgentLoop 中解耦：

```csharp
/// <summary>
/// Agent Loop 的输出渲染策略接口。
/// AgentLoop 仅依赖此接口，不关心具体渲染实现。
/// </summary>
public interface IAgentOutputRenderer
{
    // LLM 调用生命周期
    IAsyncDisposable OnLlmCallStart();      // 返回 Disposable，自动管理 Spinner 生命周期

    // 思考块
    void OnThinkingStart();
    void OnThinkingDelta(string text);

    // 文本响应
    void OnTextStart();
    void OnTextDelta(string text);

    // 工具调用
    void OnToolCallStart(string toolName, string argsJson);
    void OnToolCallComplete(string toolName, bool isError, string summary);

    // 响应结束
    void OnResponseEnd();

    // 错误/警告
    void OnError(string message);
    void OnWarning(string message);
}
```

**两种实现**:

```
IAgentOutputRenderer
    ├─ PlainTextRenderer        ← 封装现有行为（[思考中]/[回答] 标签），零 breaking change
    └─ SpectreRenderer          ← Rich UI 实现（面板、颜色、Spinner 等）
```

**IUserInterface 保持不变**（仅负责输入 + 基础输出）:

```
IUserInterface（保持现有 3 个方法不变）
    ├─ ConsoleUserInterface     ← 现有实现
    └─ TestUserInterface        ← 测试实现
```

**Spinner 生命周期管理**: 通过 `IAsyncDisposable` 模式自动管理，避免泄漏：

```csharp
// AgentLoop 中的使用
await using var spinner = _renderer.OnLlmCallStart();  // 开始 Spinner
await foreach (var evt in llmStream) {
    // 首个 token 到达时，OnThinkingStart/OnTextStart 内部自动停止 Spinner
    switch (evt) {
        case ThinkingDeltaEvent t: _renderer.OnThinkingDelta(t.Thinking); break;
        case TextDeltaEvent t:     _renderer.OnTextDelta(t.Text); break;
        ...
    }
}
// spinner 自动 Dispose（如果还在运行则停止）
```

#### IUserInterface 保持不变的原因

`IUserInterface` 继续负责：
- `ReadInput()` — 用户输入
- `Write()` / `WriteLine()` — 基础输出（启动信息等非 AgentLoop 场景）

`IAgentOutputRenderer` 专责 AgentLoop 内的结构化渲染。两者职责正交，不需要继承关系。

### 5.4 配置化方案

在 `appsettings.json` 中增加 UI 渲染器选择：

```json
{
  "UI": {
    "Renderer": "Spectre",   // "Spectre" | "Plain"
    "Theme": "Auto"          // "Auto" | "Dark" | "Light"
  }
}
```

`Program.cs` 根据配置实例化对应 Renderer，通过 DI 注入 AgentLoop。

Rich 模式下需要禁用或重定向 Console Logger（`builder.AddConsole()`），避免日志输出与 Spectre 渲染混在一起。

### 5.5 测试策略

**单元测试**（mock Renderer）:
- 现有 `AgentLoopTests` 通过 NSubstitute mock `IUserInterface`
- 新增 mock `IAgentOutputRenderer`，断言事件调用序列：
  ```csharp
  _mockRenderer.Received(1).OnThinkingStart();
  _mockRenderer.Received().OnThinkingDelta(Arg.Any<string>());
  _mockRenderer.Received(1).OnTextStart();
  ```
- `PlainTextRenderer` 单独测试，验证输出格式正确

**集成测试**（FakeRenderer）:
- 实现 `FakeOutputRenderer`（内存记录所有事件调用），用于集成测试断言事件序列
- 现有 `FakeLlmClient` + `TestUserInterface` 保持不变

**Spectre 渲染测试**:
- 使用 `Spectre.Console.Testing` NuGet 包提供的 `TestConsole`
- 可验证 Panel、Markup 等输出的正确性，无需真实终端
  ```csharp
  var console = new TestConsole();
  var renderer = new SpectreRenderer(console);
  renderer.OnToolCallStart("read_file", "{\"path\":\"test.cs\"}");
  var output = console.Output;
  Assert.Contains("read_file", output);
  ```

### 5.6 实施路线

```
Phase 0: 渲染层解耦（前置，必须先完成）
  ├─ 提取 IAgentOutputRenderer 接口
  ├─ 实现 PlainTextRenderer（封装 AgentLoop 现有渲染行为）
  ├─ 改造 AgentLoop 依赖 Renderer 替代直接 UI 调用
  ├─ 修正 Program.cs 启动信息通过 IUserInterface 输出
  ├─ 适配现有单元测试和集成测试到新 Renderer
  └─ 验证：所有现有测试通过，输出行为不变

Phase 1: 引入 Spectre.Console + 基础着色
  ├─ 添加 Spectre.Console NuGet 包
  ├─ 实现 SpectreRenderer : IAgentOutputRenderer
  ├─ Program.cs 通过 appsettings.json 配置选择 Renderer
  ├─ 启动信息改为 Panel/Table
  ├─ 角色颜色区分（用户/AI/工具/错误）
  └─ Rich 模式下重定向 Console Logger

Phase 2: Spinner + 工具面板
  ├─ 实现轻量级自定义 Spinner（不用 Status/Live，避免冲突）
  ├─ Spinner 状态机：等待首 token → 停止 spinner → 流式文本
  ├─ 工具调用面板化（Phase 1 用策略 A: 参数完整后绘制）
  └─ 工具结果格式化

Phase 3: 思考块 + 状态栏
  ├─ 思考块折叠/展开
  ├─ 将 token/cost 信息从 LlmResponse 传递到 Renderer
  ├─ 状态栏（模型、token、成本）
  └─ 流式缓冲优化（50ms 时间窗口）

Phase 4: 高级特性（按需）
  ├─ Diff 视图
  ├─ 代码高亮
  ├─ 主题系统（深色/浅色自适应）
  └─ Markdown 渲染
```

---

## 六、已知风险与缓解

| 风险 | 影响 | 缓解措施 |
|------|------|---------|
| Spectre.Console CJK 字符宽度 bug | Panel 边框错位 | 实施时优先验证，必要时手动补偿宽度 |
| 旧版 cmd.exe 不支持 ANSI | 乱码 | Spectre 自动降级 + 配置 Plain 模式 fallback |
| Spinner 与流式输出冲突 | 输出错乱 | 不使用 Status/Live，自定义轻量 Spinner |
| 高速 token 流式输出性能 | 终端刷新开销 | 50ms 时间窗口缓冲策略 |
| Console Logger 干扰 Rich UI | 输出混乱 | Rich 模式下禁用 Console Logger |
| 管道重定向场景 | ANSI 码泄漏到文件 | Spectre 自动检测 + Plain 模式 fallback |

---

## 七、参考资料

### 产品与源码
- [Claude Code Internals: Terminal UI](https://kotrotsos.medium.com/claude-code-internals-part-11-terminal-ui-542fe17db016)
- [OpenAI Codex CLI](https://github.com/openai/codex) (~65.4k stars)
- [Aider](https://github.com/Aider-AI/aider) (~40.7k stars)
- [Claude Code 文档](https://docs.anthropic.com/en/docs/claude-code)
- [Google Gemini CLI](https://github.com/google-gemini/gemini-cli)

### UI 库
- [Spectre.Console](https://spectreconsole.net/) — .NET 终端 UI 库 (~11.2k stars)
- [Spectre.Console.Testing](https://www.nuget.org/packages/Spectre.Console.Testing) — 测试支持包
- [Ink](https://github.com/vadimdemedes/ink) — React for CLI (JS)
- [Rich](https://rich.readthedocs.io/) — Python 终端 UI (Python)
- [Bubble Tea](https://github.com/charmbracelet/bubbletea) — TUI 框架 (Go)
- [Ratatui](https://ratatui.rs/) — TUI 框架 (Rust)

### 技术参考
- [ANSI Escape Codes](https://en.wikipedia.org/wiki/ANSI_escape_code)
- [Braille Pattern Spinner Animation](https://medium.com/@kyletmartinez/reverse-engineering-claudes-ascii-spinner-animation-eec2804626e0)
- [OSC 8 Hyperlinks](https://gist.github.com/egmontkob/eb114294efbcd5adb1944c9f3cb5feda)
