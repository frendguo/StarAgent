# Terminal.Gui 迁移任务列表

> 基于: docs/terminal/terminal-gui-plan.md
> 创建日期: 2026-03-17

---

## 依赖关系图

```
T1 (csproj) ─────────────────────────────────────────────┐
T2 (FormatTokens 迁移) ──────────┐                       │
T3 (IUserInterface 异步化) ──┐    │                       │
                             │    │                       │
                    T4 (单元测试适配) ◄── T2, T3           │
                    T5 (集成测试适配) ◄── T3               │
                             │    │                       │
                    T6 (绿色基线) ◄── T4, T5              │
                             │                            │
T7 (OutputLine 数据模型) ◄── T1                           │
T8 (ChannelUserInterface) ◄── T3                          │
T9 (SpinnerView) ◄── T1                                  │
T10 (OutputView) ◄── T7, T9                              │
T11 (TerminalGuiRenderer) ◄── T8, T10                    │
T12 (MainView) ◄── T11                                   │
                             │                            │
                    T13 (Program.cs 改造) ◄── T6, T12     │
                    T14 (删除旧文件) ◄── T13              │
                    T15 (全量构建验证) ◄── T14            │
                    T16 (手动端到端验证) ◄── T15          │
```

**可并行的任务组**：
- T1 / T2 / T3 可同时开始（无互相依赖）
- T4 + T5 可在 T3 完成后并行
- T7 / T8 / T9 可在各自前置完成后并行
- T10 → T11 → T12 → T13 为严格串行链

---

## Phase 1: 基础设施变更

### T1: csproj 依赖变更
- **状态**: [x] 已完成
- **依赖**: 无
- **范围**:
  - `src/StarAgent/StarAgent.csproj`: 添加 `Terminal.Gui` 2.0.0-beta.1，移除 `Spectre.Console` 0.54.0
  - `tests/StarAgent.PocTests/StarAgent.PocTests.csproj`: 移除 Spectre.Console 引用
- **不做**: 不删除任何 .cs 文件，只改 csproj
- **验证**:
  ```bash
  dotnet restore
  # 预期：restore 成功，build 会失败（SpectreRenderer 引用了 Spectre 命名空间），属正常
  ```

### T2: FormatTokens 迁移到 StringExtensions
- **状态**: [x] 已完成
- **依赖**: 无
- **范围**:
  1. 读取 `src/StarAgent/AgentLoop/StatusBar.cs` 中的 `FormatTokens()` 静态方法
  2. 迁移到 `src/StarAgent/AgentLoop/StringExtensions.cs`，优化格式（>= 1K → "12.3K tokens"，>= 1M → "1.2M tokens"）
  3. 更新 `SpectreRenderer.cs` 中 `StatusBar.FormatTokens` 调用 → `StringExtensions.FormatTokens`（临时）
  4. 更新 `tests/StarAgent.Tests/AgentLoop/StatusBarTests.cs` → 测试 `StringExtensions.FormatTokens()`
- **验证**:
  ```bash
  dotnet test --filter "StatusBar"
  # 所有 StatusBarTests 通过
  ```

### T3: IUserInterface 异步化 + AgentLoop 适配
- **状态**: [x] 已完成
- **依赖**: 无
- **范围**:
  1. `src/StarAgent/AgentLoop/IUserInterface.cs`:
     - 接口: `string? ReadInput(string prompt)` → `Task<string?> ReadInputAsync(string prompt, CancellationToken ct)`
     - 同文件 `ConsoleUserInterface`: 用 `Task.FromResult(Console.ReadLine())` 包装
  2. `src/StarAgent/AgentLoop/AgentLoop.cs:64`:
     - `var userInput = _ui.ReadInput();` → `var userInput = await _ui.ReadInputAsync("> ", ct);`
- **不做**: 不改测试文件（T4 负责），不改 PlainTextRenderer（不需要改）
- **验证**:
  ```bash
  dotnet build src/StarAgent
  # 主项目编译通过
  ```

---

## Phase 2: 测试适配（确保绿色基线）

### T4: 单元测试适配
- **状态**: [x] 已完成
- **依赖**: T2, T3
- **范围**:
  1. `tests/StarAgent.Tests/AgentLoop/AgentLoopTests.cs`: 7 处 ReadInput mock 改为 ReadInputAsync
     ```csharp
     // 改动前
     _mockUi.ReadInput(Arg.Any<string>()).Returns("input");
     // 改动后
     _mockUi.ReadInputAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>("input"));
     ```
  2. `tests/StarAgent.Tests/AgentLoop/StatusBarTests.cs`: 已在 T2 中迁移
- **验证**:
  ```bash
  dotnet test tests/StarAgent.Tests
  # 全部通过
  ```

### T5: 集成测试适配
- **状态**: [x] 已完成
- **依赖**: T3
- **范围**:
  1. `tests/StarAgent.IntegrationTests/Fixtures/TestUserInterface.cs`:
     - `ReadInput()` → `ReadInputAsync()`，从 `Queue<string>` 异步出列
  2. 确认 `FakeOutputRenderer.cs` 无需修改（IAgentOutputRenderer 签名不变）
  3. 确认以下集成测试通过：AgentLoopMultiTurnTests, AgentLoopToolExecutionTests, AgentLoopEdgeCaseTests
- **验证**:
  ```bash
  dotnet test tests/StarAgent.IntegrationTests
  # 全部通过
  ```

### T6: 绿色基线确认
- **状态**: [x] 已完成
- **依赖**: T4, T5
- **范围**: 不写代码，仅运行全量测试确认无回归
- **验证**:
  ```bash
  dotnet test
  # 所有测试项目全部通过（PocTests 可能因 T1 移除 Spectre 引用而需处理）
  ```

---

## Phase 3: 新建 TUI 组件

### T7: 创建 OutputLine 数据模型
- **状态**: [x] 已完成
- **依赖**: T1（需要 Terminal.Gui 包）
- **范围**: 新建 `src/StarAgent/TUI/OutputLine.cs`
  ```csharp
  internal enum LineType { UserMessage, AssistantText, Thinking, ToolPanel, ToolResult, Error, Warning, Separator }
  internal record OutputLine(LineType Type, string Text);
  ```
- **验证**:
  ```bash
  dotnet build src/StarAgent
  ```

### T8: 创建 ChannelUserInterface
- **状态**: [x] 已完成
- **依赖**: T3（需要异步 IUserInterface 接口）
- **范围**: 新建 `src/StarAgent/TUI/ChannelUserInterface.cs`
  - `Channel<string>` 输入桥梁
  - `SubmitInput()` / `ReadInputAsync()` / `Complete()`
  - 捕获 `OperationCanceledException` 和 `ChannelClosedException`
  - `Write/WriteLine` 空操作 + `Debug.Assert` 防误用
  - `Complete()` 防重复调用
- **验证**:
  ```bash
  dotnet build src/StarAgent
  # 可选：为 ChannelUserInterface 写单元测试验证 Submit → ReadAsync 流程
  ```

### T9: 创建 SpinnerView
- **状态**: [x] 已完成
- **依赖**: T1（需要 Terminal.Gui 包）
- **范围**: 新建 `src/StarAgent/TUI/SpinnerView.cs`
  - Braille 字符动画 View
  - `App.AddTimeout()` 驱动，回调签名 `Func<bool>`（无参数，v2 API）
  - `Start(text)` / `Stop()`
  - `OnDrawingContent()` 使用 `GetNormalColor()` 而非硬编码颜色
- **验证**:
  ```bash
  dotnet build src/StarAgent
  ```

### T10: 创建 OutputView
- **状态**: [x] 已完成
- **依赖**: T7, T9
- **范围**: 新建 `src/StarAgent/TUI/OutputView.cs`
  - 内部 `List<OutputLine> _lines` + `MaxLines = 10,000` 上限 + `TrimIfNeeded()`
  - 80ms 批量缓冲：`AppendTextDelta()` → lock 仅保护 buffer → Invoke 在 lock 外
  - `ForceFlush()` 供 OnResponseEnd 前调用
  - `_isAutoScroll` 标志：鼠标上滚暂停，End 键/滚到底恢复
  - `OnDrawingContent()` 使用 `Rune.GetColumns()` 处理 CJK 宽字符
  - 公开方法：`AppendUserMessage`, `AppendToolPanel`, `AppendToolResult`, `AppendThinkingDelta`, `AppendThinkingSummary`, `AppendError`, `AppendWarning`, `AppendStartupInfo`, `ShowSpinner`, `HideSpinner`, `EndCurrentBlock`, `Clear`
  - `Dispose` 中停止 Timer
- **验证**:
  ```bash
  dotnet build src/StarAgent
  # 可选：为 OutputView 写单元测试（验证 AppendTextDelta 后 _lines 内容正确、TrimIfNeeded 逻辑）
  ```

### T11: 创建 TerminalGuiRenderer
- **状态**: [x] 已完成
- **依赖**: T8, T10
- **范围**: 新建 `src/StarAgent/TUI/TerminalGuiRenderer.cs`
  - 实现 `IAgentOutputRenderer`, `IStatusBarRenderer`, `IInputDecorationRenderer`, `IToolResultRenderer`
  - `BindViews()` 延迟注入 + `Debug.Assert` / `ArgumentNullException` 保护
  - 通过 `_outputView.App?.Invoke()` 间接调用（非 View 子类，无 App 属性）
  - `AgentState` 枚举（WaitingInput / LlmStreaming / ToolExecuting）
  - `HandleCtrlC(cts)` 根据状态决定行为
  - `OnResponseEnd` 前调用 `_outputView.ForceFlush()`
  - `OnLlmCallStart` 禁用输入框，`OnResponseEnd` / `OnInputStart` 恢复
  - 实现 `OnCandidatesShow` / `OnCandidatesHide`（空实现 + TODO 注释）
  - 工具输出只追加摘要行（`GetSummary()`）
  - `OnTokenUsage` 调用 `StringExtensions.FormatTokens()` 更新状态栏
- **验证**:
  ```bash
  dotnet build src/StarAgent
  ```

### T12: 创建 MainView
- **状态**: [x] 已完成
- **依赖**: T11
- **范围**: 新建 `src/StarAgent/TUI/MainView.cs`
  - `Window` 子类，三段布局：OutputView + TextView 输入区 + StatusBar
  - `TextView` 多行输入，`Ctrl+Enter` 提交（KeyDown 事件拦截）
  - `StatusBar` 使用 `Shortcut[]`（v2 API），`Key.Empty`
  - `Loaded` 事件（v2 推荐事件而非 override）中 `Task.Run(AgentLoop.RunAsync)`
  - Task.Run 中捕获所有异常 + `App?.Invoke()` 显示错误 + finally `RequestStop`
  - `ConfigureAwait(false)` 防止 SyncContext 意外切换
  - 保存 `_agentTask` 引用，`Dispose` 中 `Wait(3s)` 等待完成
  - 暴露 `OutputView` / `InputArea` / `AppStatusBar` 属性供 Renderer 绑定
  - `CanFocus = true` 显式设置在 TextView 上
- **验证**:
  ```bash
  dotnet build src/StarAgent
  ```

---

## Phase 4: 集成与清理

### T13: Program.cs 改造
- **状态**: [x] 已完成
- **依赖**: T6（绿色基线）, T12（MainView）
- **范围**: 修改 `src/StarAgent/Program.cs`
  1. 环境检测：`IsOutputRedirected` + `IsInputRedirected` + `STARAGEN_PLAIN` + `SSH_CONNECTION`
  2. TUI 分支：
     - 禁用 Console Logger，仅保留文件日志
     - `Application.Create().Init()` 实例化模式
     - try-catch 包裹，Init 失败 fallback 到 Plain 模式
     - `renderer.BindViews(...)` 在 `app.Run()` 前调用
     - `OutputView.AppendStartupInfo()` 替代 `SpectreRenderer.RenderStartupInfo()`
     - 设置 `Application.QuitKey = Key.Q.WithCtrl`（覆盖 v2 默认 Esc）
  3. Plain 分支：
     - 抽取 `RunPlainMode()` 独立方法，避免代码重复
     - PlainTextRenderer 需新增 `RenderStartupInfo()` 或独立实现启动信息输出
  4. 公共初始化代码（~115 行）保持在分支前
- **验证**:
  ```bash
  dotnet build
  dotnet run --project src/StarAgent  # TUI 窗口启动
  STARAGEN_PLAIN=1 dotnet run --project src/StarAgent  # Plain 模式启动
  ```

### T14: 删除旧文件
- **状态**: [x] 已完成
- **依赖**: T13
- **范围**:
  1. 删除 `src/StarAgent/AgentLoop/SpectreRenderer.cs`
  2. 删除 `src/StarAgent/AgentLoop/StatusBar.cs`（FormatTokens 已迁移）
  3. 删除 `src/StarAgent/AgentLoop/ConsoleSpinner.cs`
  4. 用 Grep 确认无遗留引用（SpectreRenderer / StatusBar / ConsoleSpinner）
  5. 确认 PocTests 项目编译通过（T1 已移除 Spectre 引用）
- **验证**:
  ```bash
  dotnet build
  # 零编译错误，无对已删除类型的引用
  ```

### T15: 全量构建与测试验证
- **状态**: [x] 已完成
- **依赖**: T14
- **范围**: 不写代码，运行全量验证
- **验证**:
  ```bash
  dotnet build
  dotnet test
  # 所有项目构建成功，所有测试通过
  ```

---

## Phase 5: 端到端验证

### T16: 手动端到端验证
- **状态**: [x] 已完成
- **依赖**: T15
- **验证清单**:
  - [ ] TUI 窗口正常启动，三段式布局显示正确
  - [ ] 多行输入框能接受文本，Ctrl+Enter 提交
  - [ ] LLM 流式输出逐步显示，无闪烁
  - [ ] LLM 生成过程中输入框灰化禁用
  - [ ] 用户回滚时新内容不强制跳回底部，End 键恢复
  - [ ] 工具调用面板正确显示（仅摘要行）
  - [ ] 状态栏实时更新模型名和 token 统计
  - [ ] Ctrl+C 在 LLM 流式输出时能中断生成
  - [ ] Ctrl+Q 能退出程序
  - [ ] 启动信息正确显示（替代原 SpectreRenderer 欢迎面板）
  - [ ] 管道模式自动降级：`echo "hello" | dotnet run --project src/StarAgent`
  - [ ] 环境变量强制 Plain：`STARAGEN_PLAIN=1 dotnet run --project src/StarAgent`
  - [ ] SSH 环境降级：`SSH_CONNECTION=x dotnet run --project src/StarAgent`

---

## 进度总览

| Phase | 任务 | 状态 | 备注 |
|-------|------|------|------|
| 1 基础 | T1 csproj 依赖变更 | [x] | Terminal.Gui 2.0.0-beta.10，Spectre.Console 在 T14 移除 |
| 1 基础 | T2 FormatTokens 迁移 | [x] | >= 1K/1M 格式化，7 个测试通过 |
| 1 基础 | T3 IUserInterface 异步化 | [x] | ReadInputAsync + CancellationToken |
| 2 测试 | T4 单元测试适配 | [x] | 151 个单元测试全部通过 |
| 2 测试 | T5 集成测试适配 | [x] | 28 个集成测试全部通过 |
| 2 测试 | T6 绿色基线确认 | [x] | 179 个测试全部绿色 |
| 3 TUI | T7 OutputLine 数据模型 | [x] | LineType 枚举 + OutputLine record |
| 3 TUI | T8 ChannelUserInterface | [x] | Channel<string> 输入桥梁 |
| 3 TUI | T9 SpinnerView | [x] | 封装 Terminal.Gui 内置 SpinnerView |
| 3 TUI | T10 OutputView | [x] | CJK 宽字符 + 80ms 批量缓冲 + 10K 行上限 |
| 3 TUI | T11 TerminalGuiRenderer | [x] | 实现四个渲染接口 + AgentState 状态机 |
| 3 TUI | T12 MainView | [x] | Window 三段布局 + Ctrl+Enter 提交 |
| 4 集成 | T13 Program.cs 改造 | [x] | 环境检测 + TUI/Plain 双模式 + fallback |
| 4 集成 | T14 删除旧文件 | [x] | SpectreRenderer/StatusBar/ConsoleSpinner 已删除 |
| 4 集成 | T15 全量构建验证 | [x] | 0 错误，179 个测试全部通过 |
| 5 验证 | T16 手动端到端验证 | [ ] | 需要用户手动验证 |

**总计**: 16 个任务，5 个阶段
**完成**: 15/16（T1-T15 全部完成）
**剩余**: T16 需要用户手动端到端验证
