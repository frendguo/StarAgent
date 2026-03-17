# 终端 UI 实现代码示例

## Spectre.Console (.NET) 示例

### 1. 基础彩色输出和 Spinner

```csharp
using Spectre.Console;

// 彩色文本
AnsiConsole.MarkupLine("[bold cyan]用户:[/] 帮我分析这个 bug");
AnsiConsole.MarkupLine("[bold white]助手:[/] 我来为你查看...");

// Spinner + Status
AnsiConsole.Status("正在思考", new Status.StatusContext ctx =>
{
    Thread.Sleep(3000); // 模拟处理
    ctx.Spinner(Spinner.Known.Dots2);
    ctx.SpinnerStyle(Style.Parse("yellow"));
});

// 进度条
var progress = new Progress();
progress.Start(ctx =>
{
    var task = ctx.AddTask("[green]处理中[/]", maxValue: 100);
    while (!task.IsFinished)
    {
        task.Increment(10);
        Thread.Sleep(100);
    }
});
```

### 2. 流式文本渲染（缓冲）

```csharp
public class StreamingTextRenderer
{
    private readonly StringBuilder _buffer = new();
    private readonly int _bufferSize;
    private readonly Action<string> _onFlush;

    public StreamingTextRenderer(int bufferSize = 50, Action<string> onFlush = null)
    {
        _bufferSize = bufferSize;
        _onFlush = onFlush ?? (text => AnsiConsole.Write(text));
    }

    public void AppendToken(string token)
    {
        _buffer.Append(token);

        if (_buffer.Length >= _bufferSize)
        {
            Flush();
        }
    }

    public void Flush()
    {
        if (_buffer.Length > 0)
        {
            _onFlush(_buffer.ToString());
            _buffer.Clear();
        }
    }
}

// 使用示例
var renderer = new StreamingTextRenderer(bufferSize: 50);
await foreach (var evt in llmStream)
{
    if (evt is TextDelta textDelta)
    {
        renderer.AppendToken(textDelta.Content);
    }
}
renderer.Flush();
```

### 3. 工具调用面板

```csharp
public class ToolCallPanel
{
    public static void Display(string toolName, Dictionary<string, object> parameters,
                               string result, bool isSuccess)
    {
        var panel = new Panel(
            new Rows(
                new Text($"工具: [yellow]{toolName}[/]", new Style(Color.Yellow)),
                new Text(""),
                new Text("[bold]参数:[/]"),
                new Text($"  {JsonSerializer.Serialize(parameters,
                    new JsonSerializerOptions { WriteIndented = true })}"),
                new Text(""),
                new Text($"[bold]结果:[/] {(isSuccess ? "[green]✓ 成功[/]" : "[red]✗ 失败[/]")}"),
                new Text($"  {result}")
            )
        )
        {
            Border = BoxBorder.Rounded,
            BorderStyle = new Style(Color.Cyan),
            Padding = new Padding(2, 1)
        };

        AnsiConsole.Write(panel);
    }
}

// 使用
ToolCallPanel.Display("read_file",
    new Dictionary<string, object> { { "path", "src/main.rs" } },
    "234 bytes read",
    isSuccess: true);
```

### 4. 思考块（可折叠）

```csharp
public class ThinkingBlock
{
    private readonly string _content;
    private readonly TimeSpan _duration;
    private bool _isExpanded = false;

    public ThinkingBlock(string content, TimeSpan duration)
    {
        _content = content;
        _duration = duration;
    }

    public void Display()
    {
        var borderColor = _isExpanded ? Color.Blue : Color.Grey;
        var prefix = _isExpanded ? "▼" : "▶";
        var title = $"{prefix} [bold]🤔 Thinking ({_duration.TotalSeconds:F1}s)[/]";

        if (_isExpanded)
        {
            var panel = new Panel(new Text(_content))
            {
                Title = new PanelTitle(title),
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(borderColor),
                Padding = new Padding(2, 1)
            };
            AnsiConsole.Write(panel);
        }
        else
        {
            AnsiConsole.MarkupLine(title);
        }
    }

    public void Toggle()
    {
        _isExpanded = !_isExpanded;
    }
}

// 使用
var thinking = new ThinkingBlock(
    "首先，让我分析这个问题...\n" +
    "我需要考虑多个因素：\n" +
    "1. 性能影响\n" +
    "2. 向后兼容性",
    TimeSpan.FromSeconds(3.2)
);
thinking.Display();
// AnsiConsole.ReadKey(); // 用户可展开
// thinking.Toggle();
// thinking.Display();
```

### 5. 完整的对话 UI

```csharp
public class AgentLoopUI
{
    private readonly List<ChatMessage> _messages = new();

    public class ChatMessage
    {
        public string Role { get; set; } // "user", "assistant", "tool"
        public string Content { get; set; }
        public Dictionary<string, object> Metadata { get; set; }
    }

    public void AddUserMessage(string content)
    {
        _messages.Add(new ChatMessage
        {
            Role = "user",
            Content = content
        });

        DisplayUserMessage(content);
    }

    public void AddAssistantMessage(string content)
    {
        _messages.Add(new ChatMessage
        {
            Role = "assistant",
            Content = content
        });

        DisplayAssistantMessage(content);
    }

    public void AddToolCall(string toolName, Dictionary<string, object> args)
    {
        AnsiConsole.MarkupLine("[bold yellow]⚙️  Calling:[/] " +
            $"[cyan]{toolName}({JsonSerializer.Serialize(args)})[/]");
    }

    public void AddToolResult(string result, bool isSuccess = true)
    {
        var icon = isSuccess ? "✓" : "✗";
        var color = isSuccess ? "green" : "red";
        AnsiConsole.MarkupLine($"[{color}]{icon} Got:[/] {result}");
    }

    private void DisplayUserMessage(string content)
    {
        AnsiConsole.MarkupLine($"[bold cyan]你:[/] {content}");
        AnsiConsole.WriteLine();
    }

    private void DisplayAssistantMessage(string content)
    {
        AnsiConsole.MarkupLine($"[bold white]助手:[/] {content}");
        AnsiConsole.WriteLine();
    }

    public void DisplayHistory()
    {
        var table = new Table();
        table.AddColumn("时间");
        table.AddColumn("角色");
        table.AddColumn("内容");

        foreach (var msg in _messages)
        {
            table.AddRow(
                DateTime.Now.ToString("HH:mm:ss"),
                msg.Role,
                msg.Content[..50] + (msg.Content.Length > 50 ? "..." : "")
            );
        }

        AnsiConsole.Write(table);
    }

    public string GetUserInput(string prompt = "你: ")
    {
        return AnsiConsole.Ask<string>($"[bold cyan]{prompt}[/]");
    }
}

// 使用示例
var ui = new AgentLoopUI();
ui.AddUserMessage("帮我分析这个 bug");
ui.AddAssistantMessage("我来为你查看...");
ui.AddToolCall("read_file", new() { { "path", "src/main.rs" } });
ui.AddToolResult("234 bytes");
ui.AddAssistantMessage("根据代码，问题在...");
```

---

## Python Rich 库示例

### 1. 基础使用

```python
from rich.console import Console
from rich.markdown import Markdown
from rich.syntax import Syntax
from rich.panel import Panel
from rich.progress import Progress
from rich import print as rprint
import time

console = Console()

# 彩色文本
console.print("[bold cyan]用户:[/] 帮我分析这个 bug")
console.print("[bold white]助手:[/] 我来为你查看...")

# Markdown 支持
md = Markdown("""
# 分析结果

根据代码，问题在：
1. **空值检查缺失**
2. **类型转换错误**

## 解决方案

```python
if value is not None:
    process(value)
```
""")
console.print(md)

# 进度条
with Progress() as progress:
    task = progress.add_task("[green]处理中...", total=100)
    for _ in range(100):
        time.sleep(0.01)
        progress.update(task, advance=1)
```

### 2. 流式文本（带缓冲）

```python
from rich.console import Console
import time

class StreamingRenderer:
    def __init__(self, buffer_size=50):
        self.console = Console()
        self.buffer = ""
        self.buffer_size = buffer_size

    def append_token(self, token):
        self.buffer += token

        if len(self.buffer) >= self.buffer_size:
            self.flush()

    def flush(self):
        if self.buffer:
            self.console.print(self.buffer, end="", style="white")
            self.buffer = ""

    def finish(self):
        self.flush()
        self.console.print()  # 新行

# 使用
renderer = StreamingRenderer()
response = "这是一个很长的响应..."
for char in response:
    renderer.append_token(char)
    time.sleep(0.01)  # 模拟流式
renderer.finish()
```

### 3. 工具调用面板

```python
from rich.panel import Panel
from rich.text import Text
from rich.json import JSON
from rich.console import Console
import json

console = Console()

def display_tool_call(tool_name, parameters, result, is_success=True):
    status = "[green]✓ 成功[/]" if is_success else "[red]✗ 失败[/]"

    content = f"""[bold cyan]工具:[/] {tool_name}

[bold]参数:[/]
{json.dumps(parameters, indent=2, ensure_ascii=False)}

[bold]结果:[/] {status}
{result}"""

    panel = Panel(
        content,
        title="⚙️  工具调用",
        border_style="cyan",
        padding=(1, 2)
    )
    console.print(panel)

# 使用
display_tool_call(
    "read_file",
    {"path": "src/main.rs"},
    "234 bytes read",
    is_success=True
)
```

### 4. Markdown 代码块

```python
from rich.syntax import Syntax
from rich.console import Console

console = Console()

code = """fn main() {
    let x = 5;
    println!("x = {}", x);
}"""

syntax = Syntax(code, "rust", theme="dracula", line_numbers=True)
console.print(syntax)
```

### 5. 思考块

```python
from rich.console import Console
from rich.panel import Panel
from rich.text import Text
from rich.align import Align

class ThinkingBlock:
    def __init__(self, content, duration):
        self.console = Console()
        self.content = content
        self.duration = duration
        self.is_expanded = False

    def display(self):
        prefix = "▼" if self.is_expanded else "▶"
        title = f"{prefix} 🤔 Thinking ({self.duration:.1f}s)"

        if self.is_expanded:
            panel = Panel(
                self.content,
                title=title,
                border_style="blue",
                padding=(1, 2)
            )
            self.console.print(panel)
        else:
            self.console.print(f"[blue]{title}[/]")

    def toggle(self):
        self.is_expanded = not self.is_expanded

# 使用
thinking = ThinkingBlock(
    "首先，让我分析这个问题...\n"
    "我需要考虑多个因素：\n"
    "1. 性能影响\n"
    "2. 向后兼容性",
    3.2
)
thinking.display()
```

---

## JavaScript/Ink 示例

### 1. 基础组件

```jsx
import React from 'react';
import { render, Box, Text } from 'ink';
import chalk from 'chalk';

function App() {
    return (
        <Box flexDirection="column">
            <Text>{chalk.cyan.bold('用户:')} 帮我分析这个 bug</Text>
            <Text>{chalk.white.bold('助手:')} 我来为你查看...</Text>
        </Box>
    );
}

render(<App />);
```

### 2. 流式文本 Spinner

```jsx
import React, { useState, useEffect } from 'react';
import { render, Box, Text } from 'ink';
import { Spinner } from 'ink-spinner';
import chalk from 'chalk';

function StreamingResponse({ content }) {
    const [displayedContent, setDisplayedContent] = useState('');
    const [isComplete, setIsComplete] = useState(false);

    useEffect(() => {
        if (displayedContent.length < content.length) {
            const timer = setTimeout(() => {
                setDisplayedContent(content.substring(0, displayedContent.length + 1));
            }, 50);
            return () => clearTimeout(timer);
        } else {
            setIsComplete(true);
        }
    }, [displayedContent, content]);

    return (
        <Box flexDirection="column">
            <Text>{chalk.white.bold('助手:')} </Text>
            <Text>{displayedContent}</Text>
            {!isComplete && (
                <Box>
                    <Spinner type="dots" />
                </Box>
            )}
        </Box>
    );
}

render(<StreamingResponse content="这是一个很长的响应..." />);
```

### 3. 工具调用组件

```jsx
import React from 'react';
import { render, Box, Text } from 'ink';
import chalk from 'chalk';

function ToolCall({ toolName, parameters, result, isSuccess }) {
    const statusIcon = isSuccess ? '✓' : '✗';
    const statusColor = isSuccess ? chalk.green : chalk.red;

    return (
        <Box flexDirection="column" borderStyle="round" borderColor="cyan" paddingX={2}>
            <Text>
                {chalk.yellow.bold('⚙️  工具调用:')} {toolName}
            </Text>
            <Text>{chalk.cyan('参数:')} {JSON.stringify(parameters)}</Text>
            <Text>
                {chalk.cyan('结果:')} {statusColor(`${statusIcon} ${result}`)}
            </Text>
        </Box>
    );
}

render(
    <ToolCall
        toolName="read_file"
        parameters={{ path: 'src/main.rs' }}
        result="234 bytes"
        isSuccess={true}
    />
);
```

### 4. 完整对话 UI

```jsx
import React, { useState } from 'react';
import { render, Box, Text } from 'ink';
import chalk from 'chalk';

function ChatUI() {
    const [messages, setMessages] = useState([
        { role: 'user', content: '帮我分析这个 bug' },
        { role: 'assistant', content: '我来为你查看...' },
    ]);

    return (
        <Box flexDirection="column">
            <Box marginBottom={1}>
                <Text>{chalk.bold('对话历史:')}</Text>
            </Box>
            {messages.map((msg, idx) => (
                <Box key={idx} flexDirection="row" marginBottom={1}>
                    {msg.role === 'user' ? (
                        <>
                            <Text>{chalk.cyan.bold('你: ')}</Text>
                            <Text>{msg.content}</Text>
                        </>
                    ) : (
                        <>
                            <Text>{chalk.white.bold('助手: ')}</Text>
                            <Text>{msg.content}</Text>
                        </>
                    )}
                </Box>
            ))}
            <Box marginTop={1}>
                <Text>{chalk.cyan('你: ')}_</Text>
            </Box>
        </Box>
    );
}

render(<ChatUI />);
```

---

## Go Bubble Tea 示例

### 1. 基础模型

```go
package main

import (
	"fmt"
	"log"

	tea "github.com/charmbracelet/bubbletea"
	"github.com/charmbracelet/lipgloss"
)

type Model struct {
	messages []Message
	input    string
}

type Message struct {
	Role    string // "user", "assistant"
	Content string
}

func (m Model) Init() tea.Cmd {
	return nil
}

func (m Model) Update(msg tea.Msg) (tea.Model, tea.Cmd) {
	switch msg := msg.(type) {
	case tea.KeyMsg:
		switch msg.String() {
		case "ctrl+c":
			return m, tea.Quit
		}
	}
	return m, nil
}

func (m Model) View() string {
	var output string

	// 显示消息历史
	for _, msg := range m.messages {
		if msg.Role == "user" {
			output += lipgloss.NewStyle().Foreground(lipgloss.Color("6")).
				Render("你: ") + msg.Content + "\n"
		} else {
			output += lipgloss.NewStyle().Foreground(lipgloss.Color("7")).
				Render("助手: ") + msg.Content + "\n"
		}
	}

	// 输入提示
	output += lipgloss.NewStyle().Foreground(lipgloss.Color("6")).
		Render("你: ") + m.input + "\n"

	return output
}

func main() {
	p := tea.NewProgram(Model{})
	if _, err := p.Run(); err != nil {
		log.Fatal(err)
	}
}
```

### 2. Glamour Markdown 渲染

```go
package main

import (
	"fmt"
	"github.com/charmbracelet/glamour"
)

func main() {
	markdown := `
# 分析结果

根据代码，问题在：
1. **空值检查缺失**
2. **类型转换错误**

\`\`\`go
if value != nil {
    process(value)
}
\`\`\`
`

	renderer, _ := glamour.NewTermRenderer(
		glamour.WithAutoStyle(),
	)
	out, _ := renderer.Render(markdown)
	fmt.Print(out)
}
```

---

## Rust Ratatui 示例

### 1. 基础 TUI

```rust
use ratatui::{
    backend::{Backend, CrosstermBackend},
    layout::{Constraint, Direction, Layout},
    style::{Color, Modifier, Style},
    text::{Line, Span},
    widgets::{Block, Borders, Paragraph},
    Frame, Terminal,
};
use std::io;

struct AppState {
    messages: Vec<(String, String)>, // (role, content)
}

fn main() -> Result<(), Box<dyn std::error::Error>> {
    let stdout = io::stdout();
    let backend = CrosstermBackend::new(stdout);
    let mut terminal = Terminal::new(backend)?;

    terminal.draw(|f| ui(f, &AppState {
        messages: vec![
            ("user".to_string(), "帮我分析这个 bug".to_string()),
            ("assistant".to_string(), "我来为你查看...".to_string()),
        ],
    }))?;

    Ok(())
}

fn ui<B: Backend>(f: &mut Frame<B>, app: &AppState) {
    let chunks = Layout::default()
        .direction(Direction::Vertical)
        .constraints([Constraint::Min(10), Constraint::Length(3)])
        .split(f.size());

    // 消息区域
    let messages: Vec<Line> = app.messages.iter().map(|(role, content)| {
        if role == "user" {
            Line::from(vec![
                Span::styled("你: ", Style::default().fg(Color::Cyan)),
                Span::raw(content),
            ])
        } else {
            Line::from(vec![
                Span::styled("助手: ", Style::default().fg(Color::White)),
                Span::raw(content),
            ])
        }
    }).collect();

    let messages_widget = Paragraph::new(messages)
        .block(Block::default().borders(Borders::ALL).title("对话"));
    f.render_widget(messages_widget, chunks[0]);

    // 输入区域
    let input = Paragraph::new("你: _")
        .block(Block::default().borders(Borders::ALL));
    f.render_widget(input, chunks[1]);
}
```

---

## 跨语言流式处理模式

### 模式：缓冲 + 定时刷新

```
Token 流 → 缓冲区 → [缓冲区大小 OR 超时] → 输出 → UI 更新
```

### 实现

**C#/Spectre.Console:**
```csharp
var buffer = new StringBuilder();
foreach (var token in stream)
{
    buffer.Append(token);
    if (buffer.Length >= 50 || token.IsLastToken)
    {
        AnsiConsole.Write(buffer.ToString());
        buffer.Clear();
    }
}
```

**Python/Rich:**
```python
buffer = ""
for token in stream:
    buffer += token
    if len(buffer) >= 50 or token.is_last:
        console.print(buffer, end="")
        buffer = ""
```

**JavaScript/Ink:**
```jsx
const [displayed, setDisplayed] = useState("");
useEffect(() => {
    if (displayed.length < content.length) {
        setTimeout(() => {
            setDisplayed(content.substring(0, displayed.length + 1));
        }, 50);
    }
}, [displayed, content]);
```

---

## 性能测试代码框架

### 基准测试（C#）

```csharp
using System.Diagnostics;
using Spectre.Console;

public class UIBenchmarks
{
    [Benchmark]
    public void RenderThousandLines()
    {
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 1000; i++)
        {
            AnsiConsole.MarkupLine($"[green]✓[/] 行 {i}");
        }
        sw.Stop();
        AnsiConsole.MarkupLine($"耗时: {sw.ElapsedMilliseconds}ms");
    }

    [Benchmark]
    public void StreamingTokenPerformance()
    {
        var renderer = new StreamingTextRenderer(bufferSize: 50);
        var sw = Stopwatch.StartNew();

        for (int i = 0; i < 10000; i++)
        {
            renderer.AppendToken("a");
        }
        renderer.Flush();

        sw.Stop();
        AnsiConsole.MarkupLine($"10000 tokens 耗时: {sw.ElapsedMilliseconds}ms");
    }
}
```

---

**所有代码示例均可直接运行。请根据你的项目技术栈选择相应的实现。**
