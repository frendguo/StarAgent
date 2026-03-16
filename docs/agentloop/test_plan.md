# StarAgent - 集成测试方案

## 概述

本文档定义 StarAgent Agent Loop 的集成测试策略。与 `plan.md` Phase 6 中的单元测试不同，集成测试关注**模块间协作**的正确性，验证多个组件组合后的端到端行为。

### 测试层次划分

| 层次 | 范围 | 外部依赖 | 对应文档 |
|------|------|----------|----------|
| 单元测试 | 单个类/方法 | 全部 Mock | plan.md Phase 6 |
| **集成测试** | **多个模块协作** | **部分真实、部分 Mock** | **本文档** |
| 端到端测试 | 完整应用 | 真实 LLM API | 本文档 Section 5 |

### 测试项目结构

集成测试放在独立项目中，与单元测试分离：

```
tests/
├── StarAgent.Tests/                    # 单元测试（plan.md Phase 6）
└── StarAgent.IntegrationTests/         # 集成测试（本文档）
    ├── StarAgent.IntegrationTests.csproj
    ├── Fixtures/
    │   ├── TestUserInterface.cs        # 可编程的 IUserInterface 实现
    │   ├── FakeChatClient.cs           # 可编程的 IChatClient 实现
    │   └── TestFileHelper.cs           # 临时文件/目录管理
    ├── Tools/
    │   ├── ToolRegistryIntegrationTests.cs
    │   └── ToolChainTests.cs
    ├── AgentLoop/
    │   ├── AgentLoopToolExecutionTests.cs
    │   ├── AgentLoopMultiTurnTests.cs
    │   └── AgentLoopEdgeCaseTests.cs
    └── EndToEnd/
        └── LiveLlmTests.cs            # 需要真实 API Key，CI 中可选跳过
```

---

## Section 1：测试基础设施

### 1.1 TestUserInterface

模拟用户输入的 `IUserInterface` 实现，支持预设输入队列和捕获输出：

```csharp
public class TestUserInterface : IUserInterface
{
    private readonly Queue<string?> _inputs;
    private readonly List<string> _outputLines = new();

    public TestUserInterface(params string?[] inputs)
    {
        _inputs = new Queue<string?>(inputs);
    }

    public string? ReadInput(string prompt = "> ")
        => _inputs.Count > 0 ? _inputs.Dequeue() : null;

    public void WriteLine(string message) => _outputLines.Add(message);
    public void Write(string message) => _outputLines.Add(message);

    public IReadOnlyList<string> OutputLines => _outputLines;

    /// <summary>检查输出中是否包含指定文本</summary>
    public bool OutputContains(string text)
        => _outputLines.Any(line => line.Contains(text));
}
```

### 1.2 FakeChatClient

可编程的 `IChatClient`，按调用顺序返回预设响应，支持模拟纯文本和工具调用：

```csharp
public class FakeChatClient : IChatClient
{
    private readonly Queue<ChatResponse> _responses = new();

    /// <summary>入队一个纯文本响应</summary>
    public void EnqueueTextResponse(string text);

    /// <summary>入队一个工具调用响应</summary>
    public void EnqueueToolCallResponse(string toolName, string callId,
        IDictionary<string, object?> arguments);

    /// <summary>入队一个包含多个工具调用的响应</summary>
    public void EnqueueMultiToolCallResponse(
        params (string toolName, string callId, IDictionary<string, object?> arguments)[] calls);

    public Task<ChatResponse> GetResponseAsync(
        IList<ChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken ct = default)
    {
        // 记录收到的消息（供断言使用）
        ReceivedCalls.Add(chatMessages.ToList());
        return Task.FromResult(_responses.Dequeue());
    }

    /// <summary>记录每次 LLM 调用收到的消息列表</summary>
    public List<List<ChatMessage>> ReceivedCalls { get; } = new();
}
```

### 1.3 TestFileHelper

管理临时文件和目录的辅助类，测试结束自动清理：

```csharp
public class TestFileHelper : IDisposable
{
    private readonly string _baseDir;

    public TestFileHelper()
    {
        _baseDir = Path.Combine(Path.GetTempPath(), $"StarAgent_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_baseDir);
    }

    public string BasePath => _baseDir;

    public string CreateFile(string relativePath, string content);
    public string CreateDirectory(string relativePath);

    public void Dispose()
    {
        if (Directory.Exists(_baseDir))
            Directory.Delete(_baseDir, recursive: true);
    }
}
```

---

## Section 2：工具系统集成测试

验证 **真实工具** 通过 **真实 ToolRegistry** 协作的正确性。

### 2.1 ToolRegistry 集成测试 (ToolRegistryIntegrationTests)

| 测试用例 | 描述 | 验证点 |
|----------|------|--------|
| `Should_Register_All_Tools_And_Execute_By_Name` | 注册全部 4 个工具后，按名称逐个调用 | 每个工具能通过 Registry 被正确找到并执行 |
| `Should_Generate_Valid_AITools_For_All_Tools` | 调用 `GetAITools()` 获取全部工具的 AITool 定义 | 返回数量 = 4，每个 AITool 的 Name/Description/Parameters 非空 |
| `Should_Return_Error_Result_For_Unknown_Tool` | 通过 Registry 调用不存在的工具名 | 返回 `ToolResult` 且 `IsError = true`，不抛异常 |

### 2.2 工具链测试 (ToolChainTests)

模拟 Agent 的典型工具使用模式——多个工具按序协作完成任务：

| 测试用例 | 描述 | 工具调用链 |
|----------|------|-----------|
| `Should_Write_Then_Read_File` | 写入文件后读回，验证内容一致 | WriteFileTool → ReadFileTool |
| `Should_Write_Then_List_Directory` | 写入文件后列举目录，验证文件出现 | WriteFileTool → ListFilesTool |
| `Should_Execute_PowerShell_And_Read_Output_File` | PowerShell 生成文件，然后读取 | ExecutePowerShellTool → ReadFileTool |
| `Should_List_Then_Read_Each_File` | 列举目录获取文件列表，逐一读取 | ListFilesTool → ReadFileTool × N |
| `Should_Handle_Write_Read_With_Chinese_Content` | 写入包含中文的内容后读回 | WriteFileTool → ReadFileTool，验证 UTF-8 编码正确 |
| `Should_Handle_Write_To_Nested_Directory` | 写入多层嵌套路径后通过 ListFiles 验证 | WriteFileTool（自动创建父目录）→ ListFilesTool（递归） |

**关键实现细节：**
- 所有文件操作在 `TestFileHelper` 管理的临时目录中进行
- 测试结束自动清理，不污染文件系统
- 验证跨工具的数据一致性（写入内容 = 读取内容）

---

## Section 3：Agent Loop 集成测试

使用 **FakeChatClient**（Mock LLM）+ **真实工具** + **真实 ToolRegistry** 测试 Agent Loop 的完整工作流。

### 3.1 Agent Loop 工具执行测试 (AgentLoopToolExecutionTests)

| 测试用例 | 描述 | FakeChatClient 行为 | 验证点 |
|----------|------|---------------------|--------|
| `Should_Execute_ReadFile_And_Return_Content` | Agent 调用 ReadFileTool 读取预创建的文件 | 第 1 次返回工具调用，第 2 次返回包含文件内容摘要的文本 | 1. 工具被实际执行 2. 第 2 次 LLM 调用的消息中包含 FunctionResultContent 3. 结果内容与文件一致 |
| `Should_Execute_WriteFile_And_Confirm` | Agent 调用 WriteFileTool 创建文件 | 第 1 次返回工具调用，第 2 次返回确认文本 | 1. 文件实际被创建 2. 文件内容正确 |
| `Should_Execute_ListFiles_On_Real_Directory` | Agent 调用 ListFilesTool 列举临时目录 | 第 1 次返回工具调用，第 2 次返回文本 | 工具结果中包含预创建的文件名 |
| `Should_Execute_PowerShell_Command` | Agent 调用 ExecutePowerShellTool | 第 1 次返回 `Write-Output "test"` 的工具调用，第 2 次返回文本 | 工具结果包含 "test"，退出码为 0 |
| `Should_Handle_Tool_Execution_Error` | Agent 调用 ReadFileTool 读取不存在的文件 | 第 1 次返回工具调用（路径不存在），第 2 次返回错误说明文本 | 1. 工具返回 `IsError = true` 2. 错误信息被传回 LLM 3. Agent 不崩溃 |
| `Should_Execute_Multiple_Tools_In_Sequence` | Agent 先写文件再读文件 | 第 1 次返回 WriteFile 调用，第 2 次返回 ReadFile 调用，第 3 次返回文本 | 1. 两个工具都被执行 2. 读取结果与写入内容一致 |

### 3.2 Agent Loop 多轮对话测试 (AgentLoopMultiTurnTests)

| 测试用例 | 描述 | 用户输入序列 | 验证点 |
|----------|------|-------------|--------|
| `Should_Maintain_Context_Across_Turns` | 两轮对话，第二轮引用第一轮的信息 | `["第一个问题", "第二个问题", "exit"]` | 第 2 次 LLM 调用的消息列表包含第 1 轮的完整对话（user + assistant） |
| `Should_Maintain_Tool_Results_In_History` | 第一轮触发工具调用，第二轮 LLM 应能看到工具结果 | `["触发工具的问题", "后续问题", "exit"]` | 第 2 轮的 LLM 调用消息中包含前一轮的 FunctionCallContent 和 FunctionResultContent |
| `Should_Handle_Multiple_Tool_Calls_In_One_Response` | LLM 一次返回多个工具调用 | `["同时执行多个工具", "exit"]` | 1. 所有工具都被执行 2. 所有结果都被添加到历史 3. LLM 收到所有结果 |
| `Should_Handle_Chained_Tool_Calls_Across_Iterations` | LLM 第 1 次工具调用后根据结果发起第 2 次 | `["需要链式调用的请求", "exit"]` | 内循环执行 2 次工具调用迭代，最终输出文本 |

### 3.3 Agent Loop 边界与异常测试 (AgentLoopEdgeCaseTests)

| 测试用例 | 描述 | 验证点 |
|----------|------|--------|
| `Should_Stop_At_MaxIterations_With_Real_Tools` | FakeChatClient 始终返回工具调用 | 1. 达到 MaxIterations 后停止 2. 输出包含最大迭代警告 3. 不抛异常 |
| `Should_Handle_Cancellation_During_Tool_Execution` | 在工具执行中触发 CancellationToken | Agent Loop 能被取消，不挂起 |
| `Should_Handle_Empty_Input_Between_Valid_Inputs` | 输入序列包含空字符串 | 空输入被跳过，后续有效输入正常处理 |
| `Should_Handle_PowerShell_Timeout_Gracefully` | PowerShell 执行超时 | 1. 超时被捕获 2. 错误信息传回 LLM 3. Agent Loop 继续运行 |
| `Should_Exit_On_Null_Input` | `ReadInput` 返回 null（模拟 EOF） | Agent Loop 正常退出 |

---

## Section 4：ToolAIFunction 适配器集成测试

验证 ITool → AIFunction → MEAI ChatOptions 的完整转换链路。

| 测试用例 | 描述 | 验证点 |
|----------|------|--------|
| `Should_Convert_All_Tools_To_Valid_AIFunctions` | 全部 4 个工具转换为 AIFunction | 每个 AIFunction 的 Metadata（Name、Description、Parameters）与原始 ITool 一致 |
| `Should_Invoke_Tool_Through_AIFunction` | 通过 AIFunction.InvokeAsync 调用真实工具 | 返回结果与直接调用 ITool.ExecuteAsync 一致 |
| `Should_Pass_Parameters_Correctly_Through_Adapter` | 传递复杂参数（含可选参数）通过适配器 | 工具收到的参数值与传入的完全一致 |
| `Should_Handle_Tool_Error_Through_AIFunction` | 工具返回 IsError=true 时的适配行为 | AIFunction 不抛异常，返回错误信息字符串 |
| `Should_Be_Accepted_By_ChatOptions_Tools` | 将 GetAITools() 结果赋给 ChatOptions.Tools | 不抛异常，Tools 列表非空 |

---

## Section 5：端到端测试（需要真实 LLM API Key）

这些测试调用**真实 LLM API**，验证完整的 Agent 工作流。在 CI 中通过环境变量控制是否运行。

### 5.1 运行条件

```csharp
// 自定义 Trait，CI 中可通过 filter 跳过
public sealed class RequiresApiKeyFact : FactAttribute
{
    public RequiresApiKeyFact()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
        {
            Skip = "需要 ANTHROPIC_API_KEY 环境变量";
        }
    }
}
```

### 5.2 端到端测试用例 (LiveLlmTests)

| 测试用例 | 描述 | 验证点 |
|----------|------|--------|
| `Should_Answer_Simple_Question` | 发送简单问题（如"1+1等于几"），不触发工具 | 收到非空文本响应 |
| `Should_Call_PowerShell_When_Asked` | 要求获取当前日期（LLM 应调用 PowerShell） | 1. ExecutePowerShellTool 被调用 2. 最终响应包含日期信息 |
| `Should_Read_File_When_Asked` | 预创建文件，要求读取其内容 | 1. ReadFileTool 被调用 2. 响应包含文件内容 |
| `Should_Create_File_When_Asked` | 要求创建一个包含特定内容的文件 | 1. WriteFileTool 被调用 2. 文件实际存在且内容正确 |
| `Should_Chain_Multiple_Tools` | 要求执行需要多步工具调用的任务（如"列出目录并读取第一个文件"） | 至少 2 个工具被调用，最终给出合理响应 |
| `Should_Handle_Tool_Error_And_Recover` | 要求读取一个不存在的文件 | LLM 收到错误后给出合理的错误说明，不崩溃 |

### 5.3 端到端测试注意事项

- 超时设置：每个测试设置 60 秒超时（`[Timeout(60000)]`）
- 费用控制：使用最小 MaxTokens（如 1024）限制响应长度
- 幂等性：每次测试在独立的临时目录中运行
- 断言宽松：不精确匹配 LLM 输出文本，仅验证关键行为（工具是否被调用、文件是否被创建）

---

## Section 6：测试项目配置

### 6.1 项目文件 (StarAgent.IntegrationTests.csproj)

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="xunit.v3" Version="3.2.2" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\src\StarAgent\StarAgent.csproj" />
  </ItemGroup>

</Project>
```

### 6.2 运行方式

```powershell
# 运行全部集成测试（不含端到端）
dotnet test tests/StarAgent.IntegrationTests --filter "Category!=EndToEnd"

# 运行端到端测试（需要 API Key）
$env:ANTHROPIC_API_KEY = "sk-ant-..."
dotnet test tests/StarAgent.IntegrationTests --filter "Category=EndToEnd"

# 运行全部测试（单元 + 集成）
dotnet test
```

---

## Section 7：CI 集成建议

| 阶段 | 运行内容 | 触发条件 |
|------|---------|---------|
| PR 检查 | 单元测试 + 集成测试（不含 EndToEnd） | 每次 PR |
| 定时构建 | 全部测试（含 EndToEnd） | 每日定时，需配置 API Key Secret |

---

## 验收标准

### 集成测试验收

- [ ] 测试项目 `dotnet build` 编译通过
- [ ] 所有工具链测试通过（Section 2）
- [ ] Agent Loop 工具执行测试通过（Section 3.1）
- [ ] Agent Loop 多轮对话测试通过（Section 3.2）
- [ ] Agent Loop 边界测试通过（Section 3.3）
- [ ] ToolAIFunction 适配器测试通过（Section 4）
- [ ] 集成测试不依赖真实 LLM API Key（Section 2-4）
- [ ] 集成测试不污染文件系统（临时目录自动清理）

### 端到端测试验收

- [ ] 配置 API Key 后端到端测试通过（Section 5）
- [ ] 无 API Key 时端到端测试被正确跳过
- [ ] 端到端测试在 60 秒内完成
