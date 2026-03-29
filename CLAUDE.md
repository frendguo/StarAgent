# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## 项目概述

StarAgent 是一个从零构建的 Windows 原生 AI Agent 控制台应用，使用 C# / .NET 10.0 实现。
核心功能：通过 Agent Loop 实现多轮对话 + 工具调用循环，配备 PowerShell 执行、文件读写等基础工具。

## 常用命令

```bash
# 构建
dotnet build

# 运行
dotnet run --project src/StarAgent

# 运行全部测试
dotnet test

# 运行单元测试
dotnet test tests/StarAgent.Tests

# 运行集成测试
dotnet test tests/StarAgent.IntegrationTests

# 运行单个测试
dotnet test --filter "FullyQualifiedName~TestClassName.TestMethodName"
```

## 技术栈

- **.NET 10.0** (SDK 10.0.100, `global.json` 锁定)
- **Anthropic SDK** (`Anthropic` NuGet v12.8.0) — Claude 接入，直接使用原生 `client.Messages.CreateStreaming()` API
- **xUnit v3** + **NSubstitute** — 测试框架 + Mock 库
- **解决方案格式**：`.slnx`（新版 XML 格式，非传统 `.sln`）

## 架构

### Agent Loop（核心循环）

`AgentLoop.RunAsync()` 实现 Read-Eval-Tool-Loop 模式：

1. 读取用户输入 → 2. 调用 LLM（流式） → 3. 检查响应中的工具调用
   - 有工具调用 → 执行工具 → 将结果反馈给 LLM → 回到步骤 2
   - 无工具调用（纯文本） → 输出给用户 → 回到步骤 1
- `MaxIterations` 防止无限工具调用循环（默认 50）

### LLM 抽象层

自定义 LLM 抽象类型（位于 `src/StarAgent/LLM/`），不依赖 Microsoft.Extensions.AI：

- `ILlmClient` — LLM 客户端接口，`StreamAsync()` 返回 `IAsyncEnumerable<LlmStreamEvent>`
- `LlmStreamEvent` — 流式事件（TextDelta, ThinkingDelta, ToolUseStart, InputJsonDelta, ContentBlockStop, MessageComplete）
- `LlmContentBlock` — 内容块（TextBlock, ThinkingBlock, ToolCallBlock, ToolResultBlock）
- `LlmMessage` / `LlmResponse` — 消息和响应模型
- `LlmRequestOptions` / `LlmToolDefinition` — 请求选项和工具定义
- `AnthropicLlmClient` — 原生 Anthropic SDK 实现，解析所有 SSE 事件，支持 extended thinking + tool_use 共存

### 工具系统

所有工具实现 `ITool` 接口，通过 `ToolRegistry` 统一注册和调度：

- `ITool` 定义：Name, Description, ParameterSchema (JSON Schema), ExecuteAsync
- `ToolRegistry` 管理注册、查询和执行
- `ParameterConverter` 处理 LLM 返回参数的类型转换（long → int, JsonElement → bool 等）
- AgentLoop 中的 `DeserializeToolArgs` 将 JSON 参数转为原生 C# 类型（string, long, bool 等）

### LLM 客户端

`LlmClientFactory` 通过 Provider 配置创建 `ILlmClient`，当前仅支持 Anthropic，可通过添加 switch 分支扩展。

### 配置

`appsettings.json` 管理所有配置，API Key 优先级：appsettings.json > 环境变量 `ANTHROPIC_API_KEY`。PowerShell 路径自动发现（pwsh → powershell fallback）。

## 测试结构

- **StarAgent.Tests** — 单元测试，使用 NSubstitute mock `ILlmClient` / `IUserInterface`
- **StarAgent.IntegrationTests** — 集成测试，使用 `FakeLlmClient`（内存队列模拟 LLM 响应）和 `TestUserInterface`（预设输入/捕获输出），不需要真实 API Key

## 添加新工具

1. 创建类实现 `ITool` 接口（参考 `ReadFileTool.cs`）
2. 用 `JsonDocument.Parse()` 定义参数的 JSON Schema
3. 在 `Program.cs` 中 `toolRegistry.Register(new YourTool())`

## Git 约定

- 提交信息使用 Conventional Commit 格式 + 中文描述：`feat: 添加用户认证功能`、`fix: 修复空指针异常`、`refactor: 重构工具注册逻辑`
- 常用前缀：`feat` / `fix` / `refactor` / `docs` / `test` / `chore`

## 代码格式化

- 使用 `dotnet format` 格式化代码，规则定义在 `.editorconfig`
- 格式化单个文件：`dotnet format --include <file-path>`
- 格式化整个项目：`dotnet format`

## 注意事项

- `appsettings.json` 中包含 API Key 和自定义 BaseUrl，修改时注意不要覆盖用户配置
- PowerShell 命令通过 `-EncodedCommand`（Base64）传递，避免特殊字符转义问题
- 工具执行结果通过 `ToolResult` record 返回，`IsError` 标记错误状态，不抛异常
- ThinkingBlock 的 signature 必须保存并在后续请求中回传给 API
- 日志在 %appdata%\StarAgent\logs
