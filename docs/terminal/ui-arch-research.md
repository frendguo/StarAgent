# 现代 AI Agent Terminal UI 架构研究报告

> 调研日期：2026-03-17
> 调研对象：Claude Code、Codex CLI、OpenCode/Crush、Aider 及主流 TUI 框架

---

## 目录

1. [行业概览](#1-行业概览)
2. [Claude Code UI 架构](#2-claude-code-ui-架构)
3. [Codex CLI UI 架构](#3-codex-cli-ui-架构)
4. [OpenCode/Crush UI 架构](#4-opencodecrush-ui-架构)
5. [Aider UI 架构](#5-aider-ui-架构)
6. [通用布局模式](#6-通用布局模式)
7. [TUI 框架对比](#7-tui-框架对比)
8. [核心设计模式](#8-核心设计模式)
9. [对 StarAgent 的建议](#9-对-staragent-的建议)

---

## 1. 行业概览

现代 AI Agent Terminal 应用普遍采用**三区域布局**架构：

```
┌─────────────────────────────────────────────────┐
│  [Header / 状态栏]  模型 | 上下文 | Git 分支     │
├─────────────────────────────────────────────────┤
│                                                  │
│  [对话区域]                                      │
│  流式输出、工具调用卡片、思维块、代码差异         │
│                                                  │
├─────────────────────────────────────────────────┤
│  [输入区域]  用户提示输入框                       │
├─────────────────────────────────────────────────┤
│  [Footer / 状态栏]  Token | 成本 | 快捷键提示    │
└─────────────────────────────────────────────────┘
```

各产品在此基础上衍生出不同的实现风格，但核心结构高度一致。

---

## 2. Claude Code UI 架构

### 2.1 技术栈

| 维度 | 技术选择 |
|------|----------|
| 语言 | TypeScript |
| UI 框架 | React + Ink（自定义渲染器） |
| 布局引擎 | Yoga（Meta 的 Flexbox 约束布局） |
| 构建工具 | Bun |

Claude Code 最初使用 Ink 作为终端渲染器，后因增量更新需求自行重写了渲染器，但保留了 React 组件模型。

### 2.2 布局结构

```
┌─────────────────────────────────────────────────┐
│  [可选状态栏]                                    │
│  Model | Context% | Cost | Git Branch            │
├─────────────────────────────────────────────────┤
│                                                  │
│  [对话显示区]                                    │
│  - 文本响应：逐 Token 流式输出                   │
│  - 思维块：灰色斜体，Ctrl+O 切换显示            │
│  - 工具调用：内联显示名称、参数、结果            │
│  - 权限审批：交互式确认对话框                    │
│                                                  │
├─────────────────────────────────────────────────┤
│  [输入区]                                        │
│  > 单行默认 | 多行模式(Shift+Enter)              │
│    灰色建议文本                                  │
└─────────────────────────────────────────────────┘
```

### 2.3 状态栏系统

Claude Code 的状态栏高度可定制，通过 shell 脚本实现：

- **数据流**：Claude Code → JSON stdin → 用户脚本 → stdout 渲染
- **更新时机**：每次 assistant 消息后、权限模式变更、vim 模式切换
- **更新防抖**：300ms

**可用数据字段**：

| 字段 | 说明 |
|------|------|
| `model.display_name` | 当前模型名 |
| `context_window.used_percentage` | 上下文使用百分比 |
| `cost.total_cost_usd` | 累计会话成本 |
| `cost.total_duration_ms` | 墙钟时间 |
| `context_window.current_usage` | Token 统计（输入/输出/缓存） |
| `vim.mode` | VIM 模式（NORMAL/INSERT） |
| `agent.name` | 子代理名称 |

**高级特性**：
- 支持多行输出（每个 echo 一行）
- ANSI 转义码着色
- OSC 8 可点击超链接
- 进度条字符渲染（▓ 已用 / ░ 空闲）
- PR 状态集成（颜色编码：绿=已批准，黄=待审，红=需修改）

### 2.4 输入系统

| 功能 | 快捷键 |
|------|--------|
| 多行输入 | `Shift+Enter`、`Option+Enter`、`\+Enter`、`Ctrl+J` |
| 历史搜索 | `Ctrl+R` |
| Vim 模式 | `/vim` 命令 |
| 文件补全 | `@` 前缀 |
| Bash 直接执行 | `!` 前缀 |
| 切换思维显示 | `Ctrl+O` |
| 切换扩展思维 | `Alt+T` |

### 2.5 工具调用显示

- **内联文本格式**：工具名 + 参数 + 结果
- 操作类型颜色编码（第三方工具如 Cogpit 提供）：
  - 读操作：蓝色
  - 写操作：绿色
  - 编辑操作：琥珀色
  - Bash 操作：红色

### 2.6 设计哲学

Claude Code 遵循**"最小脚手架"原则**：
- 厚模型、薄客户端逻辑
- 随模型改进主动删减特性（Claude 4.0 上线时删除 50% 系统提示）
- UI 尽量不碍事，突出模型能力

---

## 3. Codex CLI UI 架构

### 3.1 技术演进

Codex CLI 经历了从 TypeScript 到 Rust 的完整重写：

| 维度 | TypeScript 版本（已弃用） | Rust 版本（当前） |
|------|---------------------------|-------------------|
| UI 框架 | Ink (React for CLI) | Ratatui |
| 终端控制 | Ink 内置 | Crossterm |
| 布局引擎 | Yoga Flexbox | Ratatui 约束布局 |
| 安装 | 需要 Node.js | 零依赖二进制 |
| 性能 | GC 暂停风险 | 原生性能，无 GC |

### 3.2 Rust 版布局（当前）

采用三层组件架构：

```
┌─────────────────────────────────────┐
│   ConversationHistoryWidget         │  ← HistoryCell 数组
│   (ReasoningSummaryCell 等)         │  ← 可折叠推理内容
├─────────────────────────────────────┤
│   ChatWidget (Streaming Content)    │  ← active_cell 流式内容
│   滚动位置管理                       │
├─────────────────────────────────────┤
│   BottomPane                        │  ← ChatComposer + Overlays
│   [状态指示器]                       │  ← "任务运行中" 提示
└─────────────────────────────────────┘
```

**核心组件**：

- **App**：顶层，协调生命周期和配置
- **ChatWidget**：每会话一个实例，管理对话状态，处理协议事件
- **ConversationHistoryWidget**：`Vec<HistoryCell>` 对话历史 + 滚动管理
- **BottomPane**：ChatComposer（文本编辑器）+ 覆盖视图（审批弹窗）+ 状态指示器

### 3.3 HistoryCell 类型体系

| Cell 类型 | 用途 |
|-----------|------|
| ReasoningSummaryCell | 展开/折叠的推理内容 |
| AgentMessageCell | Agent 响应消息 |
| ExecutionCommandCell | Shell 命令执行记录 |
| OutputCell | 命令输出结果 |
| FileEditCell | 代码修改预览（带 diff） |

### 3.4 可配置状态栏

通过 `/statusline` 命令可选择显示以下项目：

- model — 当前模型名称
- model+reasoning — 模型 + 推理模式
- context stats — 上下文统计
- rate limits — 速率限制
- git branch — Git 分支
- token counters — Token 计数
- session id — 会话 ID
- current directory — 当前目录
- codex version — CLI 版本

**Token 计数实现**：
```
Event: payload.type === "token_count"
  → cumulative: { input, cached_input, output, reasoning, total }
  → CLI 减去前值 → 得出 per-turn 使用量
```

### 3.5 审批流程 UI

```
┌──────────────────────────────────────┐
│  Codex: I'll run: npm install        │  ← 命令预览
├──────────────────────────────────────┤
│  [A]pprove  [R]eject  [A]ll  [N]ever│  ← 交互式按钮
└──────────────────────────────────────┘
```

三种模式：
- **Auto**：默认，读写文件 + 本地命令自动批准，超范围时询问
- **Read-Only**：只读浏览，修改操作需审批
- **Full Access**：机器范围内无需询问（高风险）

### 3.6 主题系统

- 内置暗色/亮色主题
- 自定义 `.tmTheme` 文件放入 `$CODEX_HOME/themes`
- `/theme` 命令打开选择器，实时预览
- 配置持久化到 `~/.codex/config.toml`

### 3.7 Diff 显示

```diff
--- src/main.rs
+++ src/main.rs
@@ -10,6 +10,8 @@
 let x = 5;
+let y = 10;
+let z = x + y;
 println!("{}", x);
```

- 删除行（`-`）：红色背景
- 添加行（`+`）：绿色背景
- 代码块支持语法高亮

---

## 4. OpenCode/Crush UI 架构

> OpenCode 于 2025 年 7 月被 Charm 团队收购，迁移为 **Crush** 项目。

### 4.1 技术栈

| 维度 | 技术选择 |
|------|----------|
| 语言 | Go |
| UI 框架 | Bubble Tea (Elm Architecture) |
| 样式库 | Lipgloss |
| 组件库 | Bubbles |
| 数据存储 | SQLite + SQLC |

### 4.2 架构模式："智能主模型，哑组件"

核心设计规则：**只有 `UI.Update()` 处理 `tea.Msg`**

组件不实现 `Update(tea.Msg)`，而是公开方法返回 `tea.Cmd`：
- `SetSize()` — 调整尺寸
- `Focus()` / `Blur()` — 焦点管理
- 方法返回 `tea.Cmd` 用于副作用

### 4.3 布局结构

```
┌──────────────────────────────┬──────────┐
│                              │          │
│  消息显示面板                │  侧边栏  │
│  (对话历史, 1px 边距)        │ (可选)   │
│                              │  - 会话  │
│                              │  - 工具  │
│                              │  - LSP   │
├──────────────────────────────┴──────────┤
│  文本编辑器/输入框 (顶部边框)            │
├─────────────────────────────────────────┤
│  状态栏                                  │
└─────────────────────────────────────────┘
```

**响应式断点**：
- 宽度 < 120 字符 → 紧凑模式
- 高度 < 30 字符 → 移动端布局

### 4.4 UI 状态管理（8 类）

1. **布局状态** — 尺寸、响应式断点
2. **焦点状态** — 哪个组件接收输入
3. **应用状态** — onboarding、着陆页、聊天模式
4. **会话状态** — 当前会话数据
5. **组件状态** — 各子组件内部状态
6. **外部集成** — LSP/MCP 连接状态
7. **动画状态** — 加载/过渡动画
8. **事件订阅** — Pub/Sub 注册

### 4.5 消息路由优先级

`Update()` 按以下顺序处理消息：

1. 对话框消息（最高优先级）
2. 终端能力检测
3. 会话加载
4. 自定义内容
5. 窗口调整大小
6. Pub/Sub 事件
7. 鼠标/键盘输入
8. 动画

### 4.6 输入系统

- 基于 Bubble Tea `textarea.Model` + 自定义样式
- 多行输入支持
- 附件管理（最多 5 个，`[0] 📄 file.txt` 格式）
- `Ctrl+E` 打开外部编辑器（`$EDITOR` 或 nvim）
- `@` 触发文件模糊搜索
- 命令历史导航

### 4.7 会话管理

- **存储**：SQLite + SQLC 类型安全查询
- **自动压缩**：达到 95% 上下文窗口时触发总结
- **延迟创建**：用户发送首条消息时创建
- **异步标题生成**：专用代理生成，限 80 token
- **Token 追踪**：分别统计 input/output/cached token
- **成本持久化**：压缩后 token 重置但成本保留

### 4.8 Pub/Sub 事件系统

TUI 通过发布-订阅模式接收实时更新：
- sessions — 会话创建/更新/删除
- messages — 消息流
- files — 文件变更
- lsp_states — 语言服务器事件
- mcp_events — MCP 工具/资源更新

---

## 5. Aider UI 架构

### 5.1 技术栈

| 维度 | 技术选择 |
|------|----------|
| 语言 | Python |
| 输入框架 | prompt-toolkit |
| 样式 | 内置 ANSI |

### 5.2 布局

Aider 采用更简单的**单面板聊天**布局：

```
┌─────────────────────────────────────┐
│  对话输出（流式 Markdown 渲染）     │
│  - 用户消息                         │
│  - AI 回复                          │
│  - Git diff 预览                    │
├─────────────────────────────────────┤
│  > 输入提示符                       │
└─────────────────────────────────────┘
```

### 5.3 特色功能

- **键盘绑定**：支持 Emacs 和 Vi 模式（`--vim` 标志）
- **多行输入**：`Meta-Enter` 切换
- **编辑器集成**：`Ctrl-X Ctrl-E` 打开外部编辑器
- **历史导航**：`Ctrl-Up` / `Ctrl-Down`
- **Git 深度集成**：自动提交、repo mapping、diff 预览
- **自动上下文**：基于仓库映射自动检测相关文件

---

## 6. 通用布局模式

### 6.1 三区域标准布局

所有现代 Agent TUI 都采用某种形式的三区域布局：

| 区域 | 功能 | 实现方式 |
|------|------|----------|
| **顶部/头部** | 状态信息（模型、上下文、Git） | 静态渲染或定时刷新 |
| **中部/主体** | 对话内容（流式文本、工具卡片） | 可滚动 Viewport |
| **底部/输入** | 用户输入 + 快捷键提示 | 文本编辑器组件 |

### 6.2 内容块类型

现代 Agent 对话区域需要渲染以下内容块：

```
对话区域
├── 用户消息块
│   └── 纯文本 / 附件列表
├── AI 响应块
│   ├── 思维块（可折叠，灰色/紫色背景）
│   ├── 文本块（Markdown 格式化）
│   └── 代码块（语法高亮）
├── 工具调用块
│   ├── 工具名称 + 图标
│   ├── 参数显示（JSON 格式化）
│   ├── 执行状态（⏳ 运行中 / ✅ 成功 / ❌ 失败）
│   └── 输出结果（流式追加）
├── 权限审批块
│   ├── 操作预览
│   └── [批准] [拒绝] 按钮
└── Diff 块
    ├── 文件路径
    ├── 变更摘要（+N / -M 行）
    └── 语法高亮差异视图
```

### 6.3 状态栏标准信息

| 信息项 | 说明 | 优先级 |
|--------|------|--------|
| 模型名称 | 当前使用的 LLM | 高 |
| 上下文使用 | 已用/总量 百分比 | 高 |
| Token 计数 | input / output / cached | 高 |
| 会话成本 | 累计 USD 费用 | 中 |
| Git 分支 | 当前分支名 | 中 |
| 运行时间 | 会话持续时间 | 低 |
| 快捷键提示 | 常用操作快捷键 | 低 |

---

## 7. TUI 框架对比

### 7.1 框架一览

| 框架 | 语言 | 架构模式 | 布局系统 | 适用场景 |
|------|------|----------|----------|----------|
| **Ink** | TypeScript | React 组件 | Yoga Flexbox | JS/TS 项目 |
| **Bubble Tea** | Go | Elm (MUV) | Lipgloss 声明式 | Go 项目 |
| **Spectre.Console** | C#/.NET | 命令式 + 组件 | Layout/Panel | .NET 项目 |
| **Textual** | Python | Widget + CSS | CSS Grid/Flex | Python 项目 |
| **Ratatui** | Rust | 即时渲染 | 约束布局 | Rust 高性能 |

### 7.2 Ink (TypeScript)

```tsx
// React JSX 组件模型
<Box flexDirection="column">
  <Box><Text color="green">Assistant:</Text></Box>
  <Box><Text>{streamingText}</Text></Box>
  <Box borderStyle="round">
    <TextInput value={input} onChange={setInput} />
  </Box>
</Box>
```

- **优势**：React 开发者零学习成本，丰富的 Hooks 生态
- **劣势**：需要 Node.js 运行时，GC 暂停风险
- **使用者**：Claude Code（自定义渲染器）、npm、Jest

### 7.3 Bubble Tea (Go)

```go
// Elm Architecture: Model → Update → View
type Model struct {
    messages []Message
    input    textarea.Model
    viewport viewport.Model
}

func (m Model) Update(msg tea.Msg) (tea.Model, tea.Cmd) {
    switch msg := msg.(type) {
    case tea.KeyMsg:
        // 处理输入
    case StreamChunkMsg:
        // 追加流式内容
    }
    return m, nil
}

func (m Model) View() string {
    return lipgloss.JoinVertical(
        lipgloss.Left,
        m.viewport.View(),
        m.input.View(),
        m.statusBar(),
    )
}
```

- **优势**：函数式编程清晰、高性能、并发友好
- **劣势**：学习曲线（Elm 范式）
- **使用者**：OpenCode/Crush

### 7.4 Spectre.Console (C#/.NET)

```csharp
// 命令式 + 组件化
var layout = new Layout("Root")
    .SplitRows(
        new Layout("Header").Size(3),
        new Layout("Content"),
        new Layout("Input").Size(3),
        new Layout("Footer").Size(1)
    );

layout["Header"].Update(new Panel("StarAgent v1.0")
    .Border(BoxBorder.Rounded));
layout["Content"].Update(new Panel(conversationMarkup)
    .Expand());
layout["Footer"].Update(new Markup(
    $"[grey]Model: claude-4[/] | [green]Tokens: {count}[/]"));

AnsiConsole.Write(layout);
```

**核心能力**：
- 表格、进度条、面板、树形、日历等丰富组件
- `Live()` 实时更新显示
- `Status()` 旋转加载指示器
- Markup 标记语言：`[bold red]Error[/]`
- 自动颜色降级（24bit → 256 → 16 → 8）
- 交互式提示（单选、多选、确认、文本输入）

- **优势**：.NET 原生，API 丰富，活跃社区（7000+ Stars）
- **劣势**：非全屏 TUI（无内置 Viewport 滚动），更适合"增强控制台"而非"全屏应用"
- **使用者**：.NET CLI 工具生态

### 7.5 Textual (Python)

```python
# CSS 驱动的样式 + Widget 组件
class AgentApp(App):
    CSS = """
    #chat { height: 1fr; overflow-y: auto; }
    #input { height: 3; dock: bottom; }
    #status { height: 1; dock: bottom; background: $primary; }
    """

    def compose(self):
        yield Header()
        yield RichLog(id="chat")
        yield Input(id="input", placeholder="Ask something...")
        yield Footer()
```

- **优势**：CSS 样式分离、asyncio 原生、可在浏览器运行
- **劣势**：Python 性能限制
- **使用者**：Python AI 工具链

### 7.6 Ratatui (Rust)

- 即时渲染模式：每帧重建整个 UI
- 智能差异检测：最小化 ANSI 终端输出
- 亚毫秒级渲染，零 GC
- **使用者**：Codex CLI（当前版本）

---

## 8. 核心设计模式

### 8.1 流式输出渲染

**问题**：LLM 逐 token 流式返回，频繁重绘导致性能问题。

**最佳实践**：

| 策略 | 说明 |
|------|------|
| **批量处理** | 80ms 间隔批量处理输出块，避免过度重绘 |
| **增量更新** | 只重绘变化部分，非整个 UI |
| **活跃单元分离** | Codex 的 `active_cell` 设计：流式内容与历史内容分离 |
| **缓冲管理** | 限制滚回溯缓冲（tmux 默认 2000 行，VS Code 默认 3000 行） |

**Claude Code 已知问题**：过度滚动事件（4000-6700 次/秒）导致 UI 闪烁卡顿，根因是全终端重绘而非增量更新。

### 8.2 工具执行可视化

**三段式显示模式**：

```
┌── 预执行 ──────────────────────┐
│  工具: bash                    │
│  命令: npm test                │
│  [批准] [拒绝] [始终批准]      │
├── 执行中 ──────────────────────┤
│  ⏳ 运行中...                  │
│  > Running tests...            │
│  > PASS src/test.ts            │
├── 执行完成 ────────────────────┤
│  ✅ 退出码: 0                  │
│  耗时: 2.3s                    │
│  [展开输出] [折叠]             │
└────────────────────────────────┘
```

### 8.3 思维块处理

| 产品 | 思维块显示 |
|------|-----------|
| Claude Code | 灰色斜体，Ctrl+O 切换 |
| Codex CLI | ReasoningSummaryCell，可折叠 |
| OpenCode | 高亮背景，独立渲染区 |

### 8.4 Markdown 和代码渲染

**终端 Markdown 渲染工具链**：

| 工具 | 语言 | 功能 |
|------|------|------|
| Glow | Go | GFM 渲染，自动主题 |
| Rich | Python | 完整代码高亮（Pygments） |
| Spectre.Console | C# | 内置 Markup + Panel |
| marked-terminal | JS | Markdown → ANSI |
| bat | Rust | Cat 替代品，语法高亮 |

**当前痛点**：Claude Code 仍显示原始 Markdown 语法（不格式化），这是已知缺陷。

### 8.5 Diff 视图

| 工具 | 特性 |
|------|------|
| delta | 语法高亮 + 内联/并排 |
| git-split-diffs | GitHub 风格分割视图 |
| ydiff | 统一 + 并排 + 内联高亮 |

**显示模式**：
- **并排视图**：左侧原始 / 右侧修改
- **统一视图**：`+` 绿色添加 / `-` 红色删除
- **文件树折叠**：独立展示各文件差异

### 8.6 Token 计数和成本监控

**专用工具**：
- **tokentop**："htop for AI costs"，实时 ASCII 图表
- **Claude Code Usage Monitor**：P90 分析 + 烧钱速率

**显示策略**：
- Footer 持续显示 Session Token 用量和成本
- 进度条表示上下文窗口使用百分比
- 颜色编码：绿（<70%）→ 黄（70-90%）→ 红（>90%）

### 8.7 输入编辑

| 功能 | Claude Code | Codex | OpenCode |
|------|------------|-------|----------|
| 多行输入 | Shift+Enter | 原生支持 | 原生支持 |
| 命令历史 | ↑/↓ 导航 | 历史导航 | 历史导航 |
| 外部编辑器 | — | — | Ctrl+E |
| 文件补全 | @前缀 | — | @模糊搜索 |
| Vim 模式 | /vim | — | — |

### 8.8 响应式布局

| 产品 | 策略 |
|------|------|
| Crush | 120×30 断点切换紧凑模式 |
| Ratatui | 约束式布局自动适应 |
| Textual | CSS Grid + Flexbox |
| Ink | Yoga Flexbox 引擎 |

---

## 9. 对 StarAgent 的建议

### 9.1 推荐技术方案

StarAgent 作为 C#/.NET 项目，推荐以下技术栈：

| 层次 | 推荐方案 | 备选方案 |
|------|----------|----------|
| UI 框架 | Spectre.Console | Terminal.Gui (全屏 TUI) |
| 布局 | Layout + Panel 组件 | 自定义 ANSI 渲染 |
| 实时更新 | `Live()` / `Status()` | 手动 ANSI 控制 |
| Markdown | Spectre Markup | 集成 Markdig |
| 代码高亮 | 自定义 ANSI 输出 | 集成 ColorCode |

### 9.2 推荐布局结构

```
┌─────────────────────────────────────────────────┐
│  StarAgent v1.0  │  claude-4-sonnet  │  main    │  ← Header
├─────────────────────────────────────────────────┤
│                                                  │
│  [User] 请帮我分析这个文件                       │
│                                                  │
│  [Assistant]                                     │
│  ┌─ 思维 ──────────────────────────────┐        │
│  │ 用户需要分析文件，我先读取内容...     │        │  ← 对话区
│  └─────────────────────────────────────┘        │
│  ┌─ ReadFile("src/main.cs") ──────────┐        │
│  │ ✅ 读取成功 (42 行)                 │        │
│  └─────────────────────────────────────┘        │
│  这是一个 C# 入口文件，主要功能是...            │
│                                                  │
├─────────────────────────────────────────────────┤
│  > █                                             │  ← 输入区
├─────────────────────────────────────────────────┤
│  Tokens: 1.2K/200K (0.6%)  │  $0.003  │  2m30s │  ← 状态栏
└─────────────────────────────────────────────────┘
```

### 9.3 实现优先级

1. **P0 - 基础布局**：Header + 对话区 + 输入区 + 状态栏
2. **P0 - 流式输出**：批量处理（80ms），增量渲染
3. **P1 - 工具调用卡片**：三段式显示（预览→执行→结果）
4. **P1 - Token 状态栏**：实时显示 token / 成本 / 上下文百分比
5. **P2 - 思维块折叠**：可展开/折叠的推理显示
6. **P2 - 代码语法高亮**：至少支持 C#、JSON、PowerShell
7. **P3 - Diff 视图**：文件变更的颜色编码差异显示
8. **P3 - 主题系统**：暗色/亮色切换

### 9.4 Spectre.Console 关键限制

Spectre.Console 更适合"增强控制台"而非"全屏 TUI 应用"：
- 没有内置的 Viewport 滚动组件
- 没有原生的焦点管理和键盘路由
- `Live()` 适合单区域实时更新，多区域独立更新需要自行实现

**补充方案**：
- 考虑 **Terminal.Gui** (C# 全屏 TUI，类似 ncurses)
- 或基于 ANSI 转义码自建轻量级布局引擎
- 或混合使用：Spectre.Console 组件 + 自定义布局控制

---

## 参考资源

### 产品文档
- [Claude Code 官方文档](https://code.claude.com/docs/)
- [Claude Code 状态栏配置](https://code.claude.com/docs/en/statusline)
- [Codex CLI 官方文档](https://developers.openai.com/codex/cli)
- [Codex CLI 功能](https://developers.openai.com/codex/cli/features/)
- [OpenCode 文档](https://opencode.ai/docs/)
- [Aider 文档](https://aider.chat/docs/)

### 源代码
- [anthropics/claude-code](https://github.com/anthropics/claude-code)
- [openai/codex](https://github.com/openai/codex)
- [charmbracelet/crush](https://github.com/charmbracelet/crush) (原 opencode-ai/opencode)
- [Aider-AI/aider](https://github.com/Aider-AI/aider)

### TUI 框架
- [Ink - React for CLI](https://github.com/vadimdemedes/ink)
- [Bubble Tea](https://github.com/charmbracelet/bubbletea)
- [Lipgloss](https://github.com/charmbracelet/lipgloss)
- [Spectre.Console](https://spectreconsole.net/)
- [Textual](https://textual.textualize.io/)
- [Ratatui](https://ratatui.rs/)

### 分析文章
- [Claude Code Internals: Terminal UI](https://kotrotsos.medium.com/claude-code-internals-part-11-terminal-ui-542fe17db016)
- [How Claude Code is Built - Pragmatic Engineer](https://newsletter.pragmaticengineer.com/p/how-claude-code-is-built)
- [Unlocking the Codex Harness](https://openai.com/index/unlocking-the-codex-harness/)
- [TUI Architecture - DeepWiki](https://deepwiki.com/charmbracelet/crush/5.1-tui-architecture)

### 工具
- [tokentop - AI 成本监控](https://tokentop.app/)
- [delta - 终端 Diff 工具](https://github.com/dandavison/delta)
- [Glow - 终端 Markdown 渲染](https://github.com/charmbracelet/glow)
