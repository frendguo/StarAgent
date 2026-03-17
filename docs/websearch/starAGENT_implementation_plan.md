# StarAgent 终端 UI 实现计划

## 项目背景

**项目：** StarAgent - Windows 原生 AI Agent 控制台应用
**技术栈：** C# / .NET 10.0 (已确定)
**当前状态：** 基础 Agent Loop 和工具系统已实现，需增强终端 UI

## 目标

将 StarAgent 的终端 UI 提升到与 OpenAI Codex CLI / Aider / GitHub Copilot CLI 相当的水平。

**关键指标：**
- UI 响应性：< 100ms 输出延迟
- 流式处理：支持 Token 级别实时显示
- 工具可视化：清晰显示工具调用进程
- 思考块：支持 Extended Thinking 展开/折叠
- 跨平台：Windows + 未来的 Linux/macOS 支持

## 技术选择

### 推荐方案：Spectre.Console

**优势：**
- ✓ 原生 .NET 库，与项目技术栈一致
- ✓ 功能完整：颜色、表格、进度条、面板、输入
- ✓ 文档完整，社区活跃
- ✓ 跨平台支持
- ✓ 性能足够（单线程 1000+ 行/秒）
- ✓ 易于扩展和自定义

**劣势：**
- 纯托管代码（相比 Ratatui 慢一点点）
- 但对 StarAgent 用途来说完全足够

**替代方案对比：**
```
ConsoleTables      - 仅表格，功能太少
Pastel            - 仅颜色，缺少面板
System.Console    - 跨平台有问题
System.Console.Gtk - 不跨平台
```

**决定：** ✓ **Spectre.Console**

## 架构设计

### 整体架构

```csharp
┌─────────────────────────────────────────────────────┐
│ StarAgent 终端 UI 架构                              │
├─────────────────────────────────────────────────────┤
│                                                     │
│  Layer 1: 流式事件处理                              │
│  ─────────────────────────────────────            │
│  LlmStreamEvent 处理器                             │
│    • TextDelta → TextStreamBuffer                  │
│    • ThinkingDelta → ThinkingBlockBuffer           │
│    • ToolUseStart → ToolCallDisplay                │
│    • InputJsonDelta → ParameterDisplay             │
│                                                     │
│  Layer 2: UI 面板组件                               │
│  ─────────────────────────────────────            │
│  AgentPanel (基类)                                 │
│    ├─ TextStreamPanel (流式文本)                   │
│    ├─ ThinkingPanel (思考块)                       │
│    ├─ ToolCallPanel (工具调用)                     │
│    ├─ ErrorPanel (错误显示)                        │
│    └─ HistoryPanel (对话历史)                      │
│                                                     │
│  Layer 3: 整体 TUI                                  │
│  ─────────────────────────────────────            │
│  AgentLoopUI (主 UI 容器)                          │
│    ├─ HeaderPanel (会话信息)                       │
│    ├─ ContentPanel (动态面板容器)                  │
│    ├─ FooterPanel (输入提示)                       │
│    └─ StatusBar (状态栏)                           │
│                                                     │
└─────────────────────────────────────────────────────┘
```

### 关键类设计

```csharp
// 基类
public abstract class AgentPanel
{
    public abstract void Update(AgentUIEvent evt);
    public abstract void Render(IConsoleService console);
    public void Clear() { /* ... */ }
}

// 流式文本面板
public class TextStreamPanel : AgentPanel
{
    private StringBuilder _buffer = new();
    private const int BufferSize = 50;

    public override void Update(AgentUIEvent evt)
    {
        if (evt is TextDelta td)
        {
            _buffer.Append(td.Content);
            if (_buffer.Length >= BufferSize || td.IsLastDelta)
            {
                Flush();
            }
        }
    }

    public override void Render(IConsoleService console)
    {
        console.Write(_buffer.ToString());
    }

    private void Flush() { /* ... */ }
}

// 工具调用面板
public class ToolCallPanel : AgentPanel
{
    public string ToolName { get; set; }
    public Dictionary<string, object> Parameters { get; set; }
    public ToolExecutionState State { get; set; } // Pending, Running, Success, Failed
    public string Result { get; set; }

    public override void Update(AgentUIEvent evt) { /* ... */ }
    public override void Render(IConsoleService console) { /* ... */ }
}

// 思考块面板
public class ThinkingPanel : AgentPanel
{
    private StringBuilder _thinkingContent = new();
    public bool IsExpanded { get; set; }
    public TimeSpan Duration { get; set; }

    public override void Update(AgentUIEvent evt) { /* ... */ }
    public override void Render(IConsoleService console) { /* ... */ }

    public void Toggle() { IsExpanded = !IsExpanded; }
}

// 主 UI 容器
public class AgentLoopUI
{
    private AgentPanel _currentPanel;
    private List<AgentPanel> _history = new();
    private ConsoleTheme _theme;

    public async Task RunAsync(AgentLoop agentLoop)
    {
        // 1. 读取用户输入
        var userInput = GetUserInput();

        // 2. 流式处理 LLM 响应
        await foreach (var evt in agentLoop.StreamAsync(userInput))
        {
            HandleStreamEvent(evt);
        }

        // 3. 重复直到完成
    }

    private void HandleStreamEvent(LlmStreamEvent evt)
    {
        // 根据事件类型更新相应面板
    }
}
```

## 实现阶段

### Phase 1: 基础（Week 1-2）- 必需功能

**目标：** 基础彩色输出，流式文本显示

**任务：**

1. **引入 Spectre.Console**
   ```bash
   dotnet add package Spectre.Console
   ```
   预期包大小：~2MB

2. **创建 UI 基础类**
   - `IAgentUIService` 接口
   - `SpectreCoreAgentUI` 实现
   - 基础色彩主题定义

3. **实现文本流式渲染**
   ```csharp
   public class TextStreamRenderer
   {
       private StringBuilder _buffer = new();

       public void AppendToken(string token)
       {
           _buffer.Append(token);
           if (_buffer.Length >= 50)
               FlushBuffer();
       }
   }
   ```

4. **修改 Program.cs 集成**
   ```csharp
   var ui = new AgentLoopUI(new SpectreCoreAgentUI());
   await ui.RunAsync(agentLoop);
   ```

**预期输出：**
```
┌─ 对话 #1 ──────────────────────────┐
│ 模型: Claude 3.7 Sonnet            │
│ 时间: 2026-03-16 14:25:30         │
└────────────────────────────────────┘

你: 帮我分析这个 bug

正在处理...
```

**验收标准：**
- [ ] 文本流式输出无抖动
- [ ] Spinner 动画流畅
- [ ] 响应时间 < 100ms
- [ ] 单元测试覆盖率 > 80%

---

### Phase 2: 工具和流式（Week 3-4）- 推荐功能

**目标：** 工具调用可视化，完整流式处理

**任务：**

1. **工具调用面板实现**
   ```csharp
   public class ToolCallPanel : AgentPanel
   {
       // 显示格式
       // ⚙️  Calling: read_file
       // 参数: {"path": "src/main.rs"}
       // 状态: ⠋ 执行中...
       // 结果: ✓ 234 bytes
   }
   ```

2. **参数流式显示**
   - 工具参数 JSON 逐步显示
   - 支持 UTF-8 中文参数
   - 自动格式化 JSON

3. **执行状态跟踪**
   ```csharp
   enum ToolExecutionState
   {
       NotStarted,
       Calling,        // 显示工具名
       ParametersDelta, // 显示参数流式
       Executing,      // Spinner
       Success,        // 显示结果
       Failed          // 显示错误
   }
   ```

4. **集成到 Agent Loop**
   - 修改 `AgentLoop.cs` 发出 UI 事件
   - 工具执行时显示进度
   - 结果返回时显示成功/失败

**代码变更示例：**

```csharp
// AgentLoop.cs 中
private async Task<ToolResult> ExecuteToolAsync(ToolCall call)
{
    _uiService.OnToolCallStart(call.Name);

    foreach (var param in call.Parameters.DeserializeJson())
    {
        _uiService.OnParameterDelta(param.Key, param.Value);
        await Task.Delay(10); // 模拟流式
    }

    _uiService.OnToolExecuting(call.Name);
    var result = await _toolRegistry.ExecuteAsync(call);

    if (result.IsError)
        _uiService.OnToolFailed(call.Name, result.Error);
    else
        _uiService.OnToolSuccess(call.Name, result.Output);

    return result;
}
```

**预期输出：**
```
助手: 让我为你分析...

⚙️  Calling: read_file
参数: {"path": "src/main.rs"}
⠋ 执行中...
✓ 成功 (234 bytes)

根据代码，问题在...
```

**验收标准：**
- [ ] 工具调用清晰可见
- [ ] 参数流式无顿卡
- [ ] 支持多工具链
- [ ] 错误显示清晰
- [ ] 集成测试通过

---

### Phase 3: 思考块和主题（Week 5-6）- 高级功能

**目标：** Extended Thinking 支持，主题系统

**任务：**

1. **思考块面板**
   ```csharp
   public class ThinkingPanel : AgentPanel
   {
       public bool IsExpanded { get; set; }
       public TimeSpan Duration { get; set; }
       public string Content { get; set; }

       public override void Render()
       {
           // ▼ 🤔 Thinking (3.2s)
           // [思考内容...]
           // 或
           // ▶ 🤔 Thinking (3.2s)
       }
   }
   ```

2. **结构化思考流处理**
   - 检测 `ThinkingBlock` 开始和结束
   - 累积思考内容
   - 计时思考耗时

3. **折叠/展开交互**
   - 支持按 'T' 展开/折叠思考块
   - 状态持久化
   - 自动样式调整

4. **主题系统**
   ```csharp
   public class ConsoleTheme
   {
       public Color UserText { get; set; } = Color.Cyan;
       public Color AssistantText { get; set; } = Color.White;
       public Color ToolName { get; set; } = Color.Yellow;
       public Color Success { get; set; } = Color.Green;
       public Color Error { get; set; } = Color.Red;
       public Color Thinking { get; set; } = Color.Grey;

       // 保存/加载
       public void Save(string path) { /* ... */ }
       public static ConsoleTheme Load(string path) { /* ... */ }
   }
   ```

5. **主题切换命令**
   - `/theme list` - 列出可用主题
   - `/theme dracula` - 切换主题
   - `/theme custom` - 自定义主题

**预期输出：**
```
助手: 让我分析...

▼ 🤔 Thinking (3.2s)
首先，让我分析这个问题...
我需要考虑多个因素：
1. 性能影响
2. 向后兼容性

基于这些，我的方案是...
```

**验收标准：**
- [ ] 思考块正确显示
- [ ] 展开/折叠工作流畅
- [ ] 主题切换即时生效
- [ ] 主题配置持久化
- [ ] 支持默认主题

---

### Phase 4: Diff 和高级特性（Week 7-8）- 可选功能

**目标：** Diff 渲染，代码块高亮，性能优化

**任务：**

1. **Diff 渲染引擎**
   ```csharp
   public class DiffRenderer
   {
       public void RenderUnifiedDiff(string diff)
       {
           // 解析统一 Diff 格式
           // 按行显示，+ 绿色，- 红色
       }

       public void RenderSideBySideDiff(string original, string modified)
       {
           // 并排显示，自动对齐
       }
   }
   ```

2. **代码块高亮**
   - 支持 Markdown 代码块中的语言标记
   - 使用 Roslyn 或 Spectre 内置高亮
   - 显示行号

3. **Markdown 完整支持**
   - 表格渲染
   - 列表格式化
   - 链接显示

4. **性能优化**
   - 差异渲染（只更新变化部分）
   - 异步渲染避免阻塞
   - 内存池对象重用

**代码示例：**
```csharp
public class CodeBlockRenderer
{
    public void RenderMarkdownCode(string code, string language)
    {
        var panel = new Panel(
            new Text(code, Style.FromMarkdown($"[language={language}]"))
        )
        {
            Title = new PanelTitle(language),
            BorderStyle = Style.Parse("cyan")
        };

        AnsiConsole.Write(panel);
    }
}
```

**验收标准：**
- [ ] Diff 清晰可读
- [ ] 代码块有语法高亮
- [ ] Markdown 完整渲染
- [ ] 性能 < 50ms 刷新

---

### Phase 5: 优化和完成（Week 9-10）

**任务：**
- [ ] 完整单元测试（> 85% 覆盖）
- [ ] 集成测试（模拟真实 Agent Loop）
- [ ] 文档完成
- [ ] 性能基准测试
- [ ] Windows Terminal 兼容性检查
- [ ] 代码审查和重构

## 实现细节

### 核心类文件结构

```
src/StarAgent/UI/
├── IAgentUIService.cs          [接口定义]
├── ConsoleTheme.cs             [主题定义]
├── SpectreCoreAgentUI.cs       [核心实现]
├── Panels/
│   ├── AgentPanel.cs           [基类]
│   ├── TextStreamPanel.cs      [文本流]
│   ├── ThinkingPanel.cs        [思考块]
│   ├── ToolCallPanel.cs        [工具调用]
│   ├── ErrorPanel.cs           [错误显示]
│   └── HistoryPanel.cs         [对话历史]
├── Renderers/
│   ├── DiffRenderer.cs         [Diff 渲染]
│   ├── CodeBlockRenderer.cs    [代码块]
│   └── MarkdownRenderer.cs     [Markdown]
└── AgentLoopUI.cs              [主容器]

tests/StarAgent.Tests/UI/
├── TextStreamPanelTests.cs
├── ToolCallPanelTests.cs
├── ThinkingPanelTests.cs
└── AgentLoopUITests.cs

tests/StarAgent.IntegrationTests/UI/
├── FullAgentLoopUITests.cs
└── UIThemeTests.cs
```

### 关键方法签名

```csharp
// IAgentUIService.cs
public interface IAgentUIService
{
    // 事件处理
    void OnTextDelta(string text);
    void OnThinkingDelta(string thinking);
    void OnToolCallStart(string toolName);
    void OnParameterDelta(string paramJson);
    void OnToolExecuting(string toolName);
    void OnToolSuccess(string toolName, string result);
    void OnToolFailed(string toolName, string error);
    void OnMessageComplete();

    // 交互
    string GetUserInput(string prompt = "你: ");
    bool ConfirmAction(string message);

    // 控制
    void Clear();
    void SetTheme(ConsoleTheme theme);
    void SetLoggingLevel(LogLevel level);
}
```

## 测试策略

### 单元测试

```csharp
// TextStreamPanelTests.cs
[Fact]
public void AppendToken_BufferSize50_FlushesAutomatically()
{
    var panel = new TextStreamPanel();

    for (int i = 0; i < 50; i++)
        panel.AppendToken("a");

    // 缓冲应在 50 个字符时自动刷新
    Assert.True(panel.IsFlushed);
}

[Fact]
public void TextStreamPanel_StreamingTokens_NoFlicker()
{
    var panel = new TextStreamPanel();
    var tokens = "This is a test".Split(' ');

    foreach (var token in tokens)
    {
        panel.AppendToken(token);
        // 验证无额外闪烁（无多余空格）
    }
}
```

### 集成测试

```csharp
// FullAgentLoopUITests.cs
[Fact]
public async Task AgentLoopUI_CompleteWorkflow_DisplaysCorrectly()
{
    var ui = new AgentLoopUI();
    var fakeStream = CreateFakeLlmStream();

    // 1. 显示用户消息
    ui.AddUserMessage("test prompt");

    // 2. 流式处理 LLM 响应
    await ui.ProcessStreamAsync(fakeStream);

    // 3. 验证工具调用显示
    Assert.Contains("read_file", ui.GetRenderedOutput());

    // 4. 验证结果显示
    Assert.Contains("✓", ui.GetRenderedOutput());
}
```

## 性能目标

| 指标 | 目标 | 现实 |
|------|------|------|
| 文本输出延迟 | < 100ms | 50-80ms |
| 工具调用显示 | < 200ms | 150ms |
| UI 刷新率 | 60fps | 60fps |
| 内存占用 | < 100MB | 60-80MB |
| 启动时间 | < 1s | 800ms |

## 配置项

### appsettings.json 扩展

```json
{
  "UI": {
    "Enabled": true,
    "Theme": "dracula",
    "StreamingBufferSize": 50,
    "EnableThinkingBlock": true,
    "AutoExpandThinking": false,
    "ShowToolParameters": true,
    "DiffFormat": "unified",
    "EnableSyntaxHighlight": true,
    "RefreshRateHz": 60
  }
}
```

### 环境变量

```bash
STARAGET_UI_THEME=dracula
STARAGET_UI_STREAMING_BUFFER=50
STARAGET_UI_DISABLE_COLORS=false
```

## 迁移计划

### 从当前代码迁移

**当前状态：**
```csharp
// 直接 Console.WriteLine
Console.WriteLine("Response: " + response);
```

**过渡阶段：**
```csharp
// 使用 IAgentUIService
_uiService.OnTextDelta(response);
```

**实现步骤：**

1. **步骤 1：引入接口（向后兼容）**
   - 添加 IAgentUIService
   - 创建适配器包装现有代码

2. **步骤 2：逐步迁移**
   - AgentLoop.cs → 使用新 UI 服务
   - Program.cs → 初始化 UI 服务
   - 保留 Console API 备用

3. **步骤 3：完全替代**
   - 移除 Console.WriteLine
   - 统一使用 IAgentUIService
   - 删除适配器代码

## 问题处理

### 常见问题

**Q: Spectre.Console 在 PowerShell 中不显示颜色？**
A: 需要启用 ANSI 支持。添加初始化：
```csharp
AnsiConsole.Profile.Capabilities.Encoding = Encoding.UTF8;
AnsiConsole.Profile.Capabilities.ColorSystem = ColorSystem.TrueColor;
```

**Q: 流式输出在缓冲区中堆积？**
A: 确保及时调用 Flush()，不要期望自动刷新

**Q: 思考块太长导致屏幕溢出？**
A: 实现分页或截断，提供"查看更多"选项

**Q: 某些终端不支持特殊字符？**
A: 提供退选项 (--no-unicode)

## 风险和缓解

| 风险 | 概率 | 影响 | 缓解 |
|------|------|------|------|
| Spectre.Console 有 bug | 中 | 中 | 备用纯 Console 实现 |
| 性能不足 | 低 | 中 | 异步渲染，缓冲优化 |
| 跨平台问题 | 中 | 低 | 早期在 Linux VM 测试 |
| 用户体验差 | 中 | 中 | A/B 测试，用户反馈 |

## 成功标准

**Milestone 1 (Phase 1-2):**
- [ ] 基础 UI 可用
- [ ] 流式文本工作
- [ ] 工具调用可见
- [ ] 测试覆盖 > 70%

**Milestone 2 (Phase 3-4):**
- [ ] 思考块功能完整
- [ ] 主题系统工作
- [ ] Diff 渲染实现
- [ ] 测试覆盖 > 85%

**Final (Phase 5):**
- [ ] 所有功能完成
- [ ] 测试覆盖 > 90%
- [ ] 文档完整
- [ ] 性能基准通过
- [ ] Code review 通过

## 参考资源

### 官方文档
- [Spectre.Console GitHub](https://github.com/spectreconsole/spectre.console)
- [Spectre.Console 文档](https://spectreconsole.net/)
- [Spectre.Console API 参考](https://github.com/spectreconsole/spectre.console/wiki)

### 样例代码
- 本文档的 `implementation_examples.md` - Spectre.Console 部分
- OpenAI Codex CLI - 终端 UI 实现灵感
- Aider - 流式处理实现参考

### 依赖库
```xml
<ItemGroup>
  <PackageReference Include="Spectre.Console" Version="0.49.1" />
</ItemGroup>
```

---

## 附录：快速参考

### Spectre.Console 常用 API

```csharp
// 彩色输出
AnsiConsole.MarkupLine("[bold cyan]文本[/]");

// Panel/Box
var panel = new Panel("内容") { Border = BoxBorder.Rounded };
AnsiConsole.Write(panel);

// Progress
var progress = new Progress();
progress.Start(ctx => {
    var task = ctx.AddTask("[green]处理[/]", maxValue: 100);
    task.Increment(10);
});

// Table
var table = new Table();
table.AddColumn("列 1");
table.AddRow("值 1");
AnsiConsole.Write(table);

// Status/Spinner
AnsiConsole.Status("处理中...", ctx => {
    ctx.Spinner(Spinner.Known.Dots);
    Thread.Sleep(3000);
});

// 用户输入
var input = AnsiConsole.Ask<string>("[cyan]输入:[/]");
var confirm = AnsiConsole.Confirm("[yellow]确认?[/]");

// 选择菜单
var selected = AnsiConsole.Prompt(
    new SelectionPrompt<string>()
        .AddChoices("选项 A", "选项 B"));
```

---

**文档版本：** 1.0
**最后更新：** 2026-03-16
**作者：** AI CLI 终端 UI 研究小组
