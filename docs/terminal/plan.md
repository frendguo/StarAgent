# StarAgent TUI 改造方案

> 编写日期：2026-03-17
> 修订日期：2026-03-17（根据设计/架构/可行性三方评审反馈修订）
> 基于：[ui-arch-research.md](ui-arch-research.md)（行业调研）+ [research.md](research.md)（技术选型）
> 任务拆分：[tasklist.md](tasklist.md)

---

## 一、现状评估

### 1.1 已完成

| 能力 | 实现 |
|------|------|
| 渲染策略解耦 | `IAgentOutputRenderer` + PlainText/Spectre 双实现 |
| Spinner | 自定义 Braille 动画（80ms），不依赖 Spectre Status/Live |
| 工具面板 | Rounded Panel + 参数 JSON |
| 思考块 | 灰色流式输出 + 计时 |
| Token 统计 | 累计 in/out，每轮打印到对话流 |
| 启动面板 | Spectre Table + Panel |
| Spectre.Console 0.54.0 | 已集成 |

### 1.2 缺失

| 缺失项 | 优先级 |
|--------|--------|
| 固定状态栏（模型/tokens/版本号） | P0 |
| 输入框边框 | P0 |
| 工具结果摘要显示 + Ctrl+O 展开 | P0 |
| 思维块默认折叠 | P0 |
| 流式缓冲 80ms 防抖 | P0 |
| Markdown 渲染 + 代码高亮 | P1 |
| 输入增强（历史/多行/斜杠命令） | P1 |
| Diff 视图 | P2 |
| 主题/会话管理/智能提示 | P3 |

---

## 二、设计决策

### D1. 不换框架

继续使用 Spectre.Console + 轻量 ANSI 控制。不引入 Terminal.Gui。
理由：SpectreRenderer 已稳定运行，切换代价大于收益。

### D2. 固定状态栏使用 ANSI Scrolling Region (DECSTBM)

与 Claude Code 一致的方案。状态栏固定在终端底部，不随内容滚动。

- Windows Terminal / VS Code 终端支持 DECSTBM
- Claude Code 同方案在生产运行（遇到 bug 但未放弃）
- ConsoleSpinner 已验证 Spectre + ANSI 混用可行
- cmd.exe 不支持 → 自动降级为"每轮打印"模式

**混用安全规则**：状态栏用 `Console.Write` + 原始 ANSI；对话区用 Spectre 组件；不在同一行混用。

### D3. Ctrl+O 在 Phase 4 实现

Phase 1 使用 `Console.ReadLine()`，无法拦截快捷键。Ctrl+O toggle 必须等 Phase 4 的 InputEngine（基于 `Console.ReadKey`）。Phase 1 只做工具结果摘要显示（前 3 行），缓存完整结果供后续使用。

### D4. 接口拆分为 4 个角色

防止 IAgentOutputRenderer 膨胀到 18 个方法：

| 接口 | 职责 | 必须实现 |
|------|------|----------|
| `IAgentOutputRenderer` | 核心流式内容（现有方法） | 是 |
| `IStatusBarRenderer` | 状态栏初始化/更新/清理 | 否（可选） |
| `IInputDecorationRenderer` | 输入边框 + 候选区 | 否（可选） |
| `IToolResultRenderer` | 工具结果展开/Diff | 否（可选） |

SpectreRenderer 实现全部 4 个；PlainTextRenderer 只实现第一个。AgentLoop 通过 `as` 检查可选接口。

### D5. 前向 Markdown 渲染

不做"先输出原始文本再回溯格式化"（终端无法修改已滚出内容）。

策略：普通文本直接流式输出；代码块检测到 ``` 后累积，闭合后一次性渲染 Panel；标题/列表在段落边界前向格式化。代价是行内 **粗体**/`斜体` 在流式中丢失，与 Claude Code 一致。

### D6. InputEngine 插件架构

输入系统基于 `Console.ReadKey` + `IInputFeature` 插件模式：

- 每个 Feature 通过 `CanHandle(key, InputContext)` 声明拦截意图
- `InputContext` 携带上下文（候选区是否可见、多行模式等）
- 解决按键争用：候选区可见时 SlashCommandFeature 优先，HistoryFeature 让步
- 候选项使用结构化 `CandidateItem`（Label/Description/Group/Highlight），从第一天就预留智能提示扩展

### D7. 候选区纯 ANSI 绘制

候选区不使用 Spectre Panel，避免光标管理冲突。出现时临时调整 Scrolling Region 底部边界，消失时恢复。限制最多 5 项。

---

## 三、目标 UI

```
  You > 帮我分析 src/Program.cs

  ─── 思考 1.2s ──────────────────────────────────────────────

  ╭─ read_file ──────────────────────────────────────────────╮
  │ {"path": "src/Program.cs"}                               │
  ╰──────────────────────────────────────────────────────────╯
  ✓ read_file done. (128 lines, 3.2KB)
  │ using System.Text;
  │ using Microsoft.Extensions.Configuration;
  │ using Microsoft.Extensions.Logging;
  │ ... (3/128 lines)

  这是一个 .NET 10 控制台应用的入口文件...

  ────────────────────────────────────────────────────────────
  > █
  ────────────────────────────────────────────────────────────
  claude-sonnet-4 │ 2,056 tokens │ v0.1.0            ← 固定底部
```

| 元素 | 说明 |
|------|------|
| **状态栏** | ANSI Scrolling Region 固定底部；不支持时降级为每轮打印 |
| **对话流** | 流式追加：用户消息、思维摘要、工具面板、AI 回复 |
| **输入框** | 上下 `───` 边框，`> ` 前缀 |
| **工具面板** | Rounded Panel（参数），摘要（前 3 行），Ctrl+O 展开（Phase 4） |
| **思维摘要** | 默认只显示 `─── 思考 Xs ───`，`/verbose` 切换完整显示 |
| **候选区** | 输入框下方，纯 ANSI 绘制，限 5 项（Phase 4） |

---

## 四、分阶段概览

```
Phase 0  POC 验证             → 验证 DECSTBM / CJK / ReadKey 兼容性
Phase 1  基础 UI 升级         → 状态栏 + 输入边框 + 工具摘要 + 思维折叠 + 流式缓冲
Phase 2  Markdown + 代码高亮  → 前向渲染 + Markdig + 轻量关键字着色
Phase 3  Diff 视图            → WriteFileTool diff + 红绿着色
Phase 4  输入增强 + Ctrl+O    → InputEngine + 历史/多行/斜杠候选/工具展开
Phase 5  高级特性（按需）     → 状态栏扩展 / 主题 / 会话 / 智能提示
```

详细任务分解见 [tasklist.md](tasklist.md)。

---

## 五、风险

| 风险 | 级别 | 缓解 |
|------|------|------|
| DECSTBM Windows Terminal 个别渲染 bug | 中 | POC 0 验证；Claude Code 同方案已生产运行；cmd.exe 自动降级 |
| Spectre CJK 字符宽度 bug | 中 | POC 0 验证；边框错位时退回纯 ANSI 绘制 |
| Console.ReadKey VS Code 终端差异 | 中 | POC 0 验证；管道模式退回 ReadLine |
| Ctrl+O 被 VS Code 绑定为"打开文件" | 中 | 可配置快捷键；或 `/expand` 斜杠命令替代 |
| 流式 Markdown 代码块未闭合 | 低 | 3s 超时强制输出原始文本 |
| 候选区 ANSI 光标管理 | 中 | 限制最多 5 项；精确跟踪行数 |

---

## 六、参考

| 资源 | 用途 |
|------|------|
| [ui-arch-research.md](ui-arch-research.md) | 行业 TUI 架构调研 |
| [research.md](research.md) | 技术选型 |
| [Spectre.Console](https://spectreconsole.net/) | Markup/Panel/Table API |
| [Markdig](https://github.com/xoofx/markdig) | .NET Markdown 解析 |
| [Claude Code StatusLine](https://code.claude.com/docs/en/statusline) | 状态栏参考 |
| [Windows Terminal DECSTBM #14622](https://github.com/microsoft/terminal/issues/14622) | 兼容性参考 |
