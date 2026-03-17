# WebSearch 功能 — 任务清单

> v2 — 基于 PM 评审 + 技术评审反馈更新
> 基于 [plan.md](./plan.md) v2 创建 | 状态标记：⬜ 待开始 | 🔄 进行中 | ✅ 已完成 | ❌ 已取消

## 总览

| 阶段 | 任务数 | 状态 | 说明 |
|------|--------|------|------|
| Phase 0: 前置验证 | 2 | ✅ | API 验证 + 环境准备 |
| Phase 1: 基础设施 | 4 | ✅ | 配置类 + API 客户端 |
| Phase 1.5: DTO 预定义 | 1 | ✅ | 基于真实 API 响应定义 DTO |
| Phase 2: 工具实现 | 4 | ✅ | 4 个 ITool 实现 |
| Phase 3: 集成注册 | 2 | ✅ | 配置 + Program.cs |
| Phase 4: 单元测试 | 7 | ✅ | 分层 mock 测试 |
| Phase 5: 集成测试 | 1 | ✅ | 工具链路由测试 |
| Phase 6: 端到端验证 | 2 | ✅ | 启动验证（含/不含 FELO_API_KEY） |

**总估时：约 27h | 关键路径：约 16h（含并行优化）**

### 并行化说明

- Phase 1 的 1.1、1.2 可并行，1.4 依赖 1.2+1.3
- Phase 2 的 2.1～2.4 可全部并行（均依赖 Phase 1 + 1.5）
- Phase 4 的 4.0～4.5 可全部并行（各自仅依赖对应 Phase 2 任务）
- Phase 4.1（FeloApiClientTests）可与 Phase 2 并行（仅依赖 1.4）
- Phase 5 不依赖 Phase 3（使用 FakeLlmClient + 手写 FakeFeloApiClient）

### Mock 策略说明

- **单元测试（StarAgent.Tests）**: NSubstitute 已在 csproj 中配置，工具层 mock `IFeloApiClient`
- **集成测试（StarAgent.IntegrationTests）**: 使用 FakeLlmClient + 手写 `FakeFeloApiClient`，不依赖 NSubstitute

### Git 提交策略

每个 Phase 完成后创建一个提交检查点：
- Phase 1+1.5: `feat: add Felo API client infrastructure and DTOs`
- Phase 2: `feat: implement web search tool suite`
- Phase 3: `feat: register Felo tools in Program.cs`
- Phase 4+5: `test: add unit and integration tests for web tools`

### 前置说明

- git status 中 `AgentLoop.cs`、`ToolRegistry.cs` 的现有改动与本次 WebSearch 功能无关（来自上次 streaming 功能提交），不影响本次实施
- `appsettings.json` 中存在明文 Anthropic API Key，属于已有安全隐患，本次在 3.1 中一并处理

---

## Phase 0: 前置验证（阻塞全部后续阶段）

### 0.1 ✅ 验证 Felo API Key 和端点可用性

- **内容**: 用 curl 调用所有 Felo API 端点，确认：
  - [ ] API Key 有效（不返回 401）
  - [ ] `/v2/chat` 返回 JSON（非 SSE 流式），确认字段名（`answer`、`query_analysis`）
  - [ ] `/v2/x/tweet/search` 返回 JSON，确认推文数据结构
  - [ ] `/v2/x/user/info` 返回 JSON，确认用户资料字段
  - [ ] `/v2/x/user/tweets` 返回 JSON，确认推文列表结构
  - [ ] `/v2/x/tweet/replies` 返回 JSON，确认回复数据结构
  - [ ] `/v2/web/extract` 返回 JSON，确认 `data.content` 字段和嵌套结构
- **输出**: 将所有真实响应保存到 `docs/websearch/api_samples/` 目录，作为 DTO 定义的依据
- **风险**: 如果 `/v2/chat` 是 SSE 流式响应，需重新设计 `IFeloApiClient` 接口
- **依赖**: 无（需要已配置的 FELO_API_KEY）
- **预计**: 1h

### 0.2 ✅ 创建目录结构

- **内容**: 创建以下新目录：
  - `src/StarAgent/Tools/Web/`
  - `tests/StarAgent.Tests/Tools/Web/`
  - `tests/StarAgent.IntegrationTests/Tools/`（如不存在）
  - `docs/websearch/api_samples/`
- **依赖**: 无
- **预计**: 5min

---

## Phase 1: 基础设施

### 1.1 ✅ ParameterConverter 扩展 ToString 方法

- **文件**: `src/StarAgent/Tools/ParameterConverter.cs`
- **内容**:
  - 新增 `ToString(object? value, string? defaultValue)` 方法
  - 注意：`ParameterConverter` 是 `internal static class`，同程序集内 `Tools.Web` 命名空间可访问
  - **前置验证**: 检查 `AgentLoop.DeserializeToolArgs` 的输出类型——如果字符串参数已被转为 `string` 类型（非 `JsonElement`），则 `JsonElement` 分支仅用于测试中直接构造参数字典的场景，在方法注释中说明
- **验证**: 编译通过，现有测试不受影响
- **依赖**: 无
- **预计**: 0.5h

### 1.2 ✅ 创建 FeloOptions + IFeloApiClient

- **文件**: `src/StarAgent/Tools/Web/FeloOptions.cs`（新建）
- **文件**: `src/StarAgent/Tools/Web/IFeloApiClient.cs`（新建）
- **内容**:
  - `FeloOptions`: `ApiKey`、`BaseUrl`、`TimeoutSeconds`、`MaxResponseLength` 属性
  - `IFeloApiClient`: `PostAsync<TRequest, TResponse>` 方法签名
- **验证**: 编译通过
- **依赖**: 无
- **预计**: 0.5h

### 1.3 ✅ 实现 FeloApiClient + FeloApiException

- **文件**: `src/StarAgent/Tools/Web/FeloApiClient.cs`（新建）
- **内容**:
  - 实现 `IFeloApiClient` + `IDisposable`
  - `FeloApiException` 自定义异常，包含 `int? StatusCode` 属性（用于测试精确断言）
  - 静态 `JsonSerializerOptions`（SnakeCaseLower, PropertyNameCaseInsensitive, WhenWritingNull）
  - 构造函数：校验 ApiKey 非空（否则抛 `ArgumentException`），设置 BaseAddress / Authorization / Timeout，之后不再修改 `DefaultRequestHeaders`
  - `PostAsync` 四层错误分离：
    - `OperationCanceledException` → 穿透（与 ToolRegistry 模式一致）
    - `HttpRequestException` / 超时 → `FeloApiException(message, statusCode, inner)`
    - HTTP 非 2xx → `EnsureSuccessStatusCode()` → `FeloApiException`
    - `JsonException` → `FeloApiException` 附带截断的原始响应文本
  - 标准幂等 `Dispose` 模式（`_disposed` 字段）
- **验证**: 编译通过
- **依赖**: 1.2（FeloOptions + IFeloApiClient）
- **预计**: 2h

### 1.4 ✅ 更新 appsettings.json

- **文件**: `src/StarAgent/appsettings.json`
- **内容**:
  - 新增 `Felo` 配置节（ApiKey 留空）
  - **同步处理**: 清空现有 `LLM.ApiKey` 明文值（改为空字符串，依赖环境变量 `ANTHROPIC_API_KEY`）
- **验证**:
  - JSON 格式正确
  - `git diff appsettings.json` 确认 Felo.ApiKey 和 LLM.ApiKey 均为空字符串
- **依赖**: 无（可与 1.1、1.2 并行）
- **预计**: 0.5h

---

## Phase 1.5: DTO 预定义（依赖 Phase 0 的 API 响应样本）

### 1.5.1 ✅ 基于真实 API 响应定义所有 DTO 类

- **文件**: 各工具源文件中定义内部 DTO，或集中在 `src/StarAgent/Tools/Web/` 中
- **内容**: 基于 `docs/websearch/api_samples/` 中的真实响应，定义以下 DTO：
  - [ ] `/v2/chat` 请求/响应 DTO（`answer`、`query_analysis` 字段）
  - [ ] `/v2/x/tweet/search` 请求/响应 DTO
  - [ ] `/v2/x/user/info` 请求/响应 DTO
  - [ ] `/v2/x/user/tweets` 请求/响应 DTO
  - [ ] `/v2/x/tweet/replies` 请求/响应 DTO
  - [ ] `/v2/web/extract` 请求/响应 DTO（注意 `data.content` 嵌套结构）
  - 所有 DTO 属性加 `[JsonPropertyName("actual_field_name")]` 做保险
- **验证**: 编译通过，DTO 字段名与 API 真实响应一致
- **依赖**: 0.1（API 响应样本）、1.3（JsonSerializerOptions 确认序列化策略）
- **预计**: 1.5h

---

## Phase 2: 工具实现（依赖 Phase 1 + 1.5，2.1～2.4 可全部并行）

### 2.1 ✅ 实现 WebSearchTool

- **文件**: `src/StarAgent/Tools/Web/WebSearchTool.cs`（新建）
- **内容**:
  - Name: `web_search`，实现 ITool 接口
  - static readonly ParameterSchema（query 必填）
  - 构造注入 `IFeloApiClient`
  - 调用 `POST /v2/chat`，使用 Phase 1.5 定义的 DTO
  - 格式化为结构化纯文本（非 JSON），格式：
    ```
    Search results for "query term":

    {answer 内容}

    Optimized queries: query1, query2, ...
    ```
  - catch `FeloApiException` → `ToolResult(message, IsError: true)`
  - 使用 `ParameterConverter.ToString` 提取参数
- **验证**: 编译通过
- **依赖**: 1.1、1.2、1.3、1.5.1
- **预计**: 1.5h

### 2.2 ✅ 实现 XSearchTweetsTool

- **文件**: `src/StarAgent/Tools/Web/XSearchTweetsTool.cs`（新建）
- **内容**:
  - Name: `x_search_tweets`，实现 ITool 接口
  - ParameterSchema（query 必填, limit 可选）
  - 调用 `POST /v2/x/tweet/search`
  - 格式化推文列表为结构化纯文本
- **验证**: 编译通过
- **依赖**: 1.1、1.2、1.3、1.5.1
- **预计**: 1.5h

### 2.3 ✅ 实现 XUserInfoTool

- **文件**: `src/StarAgent/Tools/Web/XUserInfoTool.cs`（新建）
- **内容**:
  - Name: `x_user_info`，实现 ITool 接口
  - ParameterSchema（action 必填, username/tweet_id/limit 可选）
  - action 路由到 3 个端点（`/v2/x/user/info`、`/v2/x/user/tweets`、`/v2/x/tweet/replies`）
  - 参数组合验证，错误消息模板明确：
    - `"Parameter 'username' is required when action is 'user_info' or 'user_tweets'"`
    - `"Parameter 'tweet_id' is required when action is 'tweet_replies'"`
    - `"Invalid action '{value}'. Supported: user_info, user_tweets, tweet_replies"`
  - 格式化为结构化纯文本
- **验证**: 编译通过
- **依赖**: 1.1、1.2、1.3、1.5.1
- **预计**: 2.5h

### 2.4 ✅ 实现 WebFetchTool

- **文件**: `src/StarAgent/Tools/Web/WebFetchTool.cs`（新建）
- **内容**:
  - Name: `web_fetch`，实现 ITool 接口
  - ParameterSchema（url 必填, output_format/target_selector/with_readability 可选）
  - 构造注入 `IFeloApiClient` + `FeloOptions`（用于 MaxResponseLength）
  - 调用 `POST /v2/web/extract`
  - 响应截断逻辑：超过 MaxResponseLength 时截断，不截断 Unicode 多字节字符（使用 `StringInfo`），末尾附加 `\n[Content truncated at {limit} characters]`
  - 提取 `data.content` 字段
- **验证**: 编译通过
- **依赖**: 1.1、1.2、1.3、1.5.1
- **预计**: 2h

---

## Phase 3: 集成注册（依赖 Phase 2）

### 3.1 ✅ 更新 Program.cs 注册 Felo 工具

- **文件**: `src/StarAgent/Program.cs`
- **内容**:
  - 绑定 `FeloOptions` 配置
  - API Key 优先级：config > env var `FELO_API_KEY`
  - **采用方案 A 解决 using var 作用域问题**：将 `FeloApiClient` 声明提升到 Main 方法顶层，`if` 块内只做条件注册，确保 `using var` 作用域覆盖 `agent.RunAsync()`：
    ```csharp
    // 顶层声明，作用域覆盖整个 Main
    FeloApiClient? feloClient = null;
    try
    {
        // ... 配置绑定 ...
        if (!string.IsNullOrEmpty(feloOptions.ApiKey))
        {
            feloClient = new FeloApiClient(feloOptions);
            toolRegistry.Register(new WebSearchTool(feloClient));
            // ... 注册其他工具 ...
        }
        // ... agent.RunAsync() ...
    }
    finally
    {
        feloClient?.Dispose();
    }
    ```
  - 有 Key 时启动日志 `"Felo web tools registered"`
  - 无 Key 时启动日志 `"Felo API Key not configured, web search tools disabled"`
- **验证**: `dotnet build` 通过，启动时 Available tools 列表正确
- **依赖**: 2.1、2.2、2.3、2.4、1.4
- **预计**: 0.5h

### 3.2 ✅ 编译全量验证

- **命令**: `dotnet build`
- **验证**: 无错误、无新增警告
- **依赖**: 3.1
- **预计**: 5min

---

## Phase 4: 单元测试（可与 Phase 3 并行，4.0～4.5 可全部并行）

### 4.0 ✅ ParameterConverterTests — ToString 回归测试

- **文件**: `tests/StarAgent.Tests/Tools/ParameterConverterTests.cs`（新建）
- **测试用例**:
  - [ ] string 输入 → 原样返回
  - [ ] JsonElement(String) → GetString() 返回
  - [ ] JsonElement(Number) → GetRawText() 返回
  - [ ] null → 返回 defaultValue
  - [ ] 其他对象 → ToString() 返回
  - [ ] 现有 ToInt、ToBool 方法的回归（确认未受影响）
- **依赖**: 1.1
- **预计**: 0.5h

### 4.1 ✅ FeloApiClientTests（可与 Phase 2 并行，仅依赖 1.3）

- **文件**: `tests/StarAgent.Tests/Tools/Web/FeloApiClientTests.cs`（新建）
- **Mock 方式**: 自定义 `HttpMessageHandler`
- **测试用例**:
  - [ ] 成功 POST 返回反序列化结果
  - [ ] 缺少 ApiKey 构造时抛 `ArgumentException`
  - [ ] HTTP 401 → `FeloApiException`，断言 `StatusCode == 401`
  - [ ] HTTP 429 → `FeloApiException`，断言 `StatusCode == 429`
  - [ ] HTTP 500 → `FeloApiException`，断言 `StatusCode == 500`
  - [ ] JSON 反序列化失败 → `FeloApiException`，Message 包含原始响应文本片段
  - [ ] `HttpRequestException` → `FeloApiException`
  - [ ] `CancellationToken` 取消 → `OperationCanceledException` 穿透（不被包装）
  - [ ] 验证请求 Header（Authorization Bearer, Content-Type application/json）
  - [ ] 验证请求体 snake_case 序列化（属性名转换正确）
- **依赖**: 1.3（FeloApiClient 实现）
- **预计**: 3h

### 4.2 ✅ WebSearchToolTests

- **文件**: `tests/StarAgent.Tests/Tools/Web/WebSearchToolTests.cs`（新建）
- **Mock 方式**: NSubstitute mock `IFeloApiClient`
- **测试用例**:
  - [ ] 正常搜索 → `ToolResult.Content` 包含 `"Search results for"` 前缀和答案内容
  - [ ] 缺少 query 参数 → `ToolResult(IsError: true)`，Content 包含 "'query' is required"
  - [ ] `FeloApiException` → `ToolResult(IsError: true)`
  - [ ] `ToolResult.Content` 精确格式断言（参照 ReadFileToolTests 风格）
  - [ ] `ParameterSchema` 包含 required=["query"] 且 properties 含 query 字段
- **依赖**: 2.1
- **预计**: 1.5h

### 4.3 ✅ XSearchTweetsToolTests

- **文件**: `tests/StarAgent.Tests/Tools/Web/XSearchTweetsToolTests.cs`（新建）
- **Mock 方式**: NSubstitute mock `IFeloApiClient`
- **测试用例**:
  - [ ] 正常搜索返回格式化推文
  - [ ] 缺少 query → `ToolResult(IsError: true)`
  - [ ] limit 参数正确传递给 API
  - [ ] 验证调用端点为 `/v2/x/tweet/search`
  - [ ] `ParameterSchema` 有效性
- **依赖**: 2.2
- **预计**: 1h

### 4.4 ✅ XUserInfoToolTests

- **文件**: `tests/StarAgent.Tests/Tools/Web/XUserInfoToolTests.cs`（新建）
- **Mock 方式**: NSubstitute mock `IFeloApiClient`
- **测试用例**:
  - [ ] action=user_info + username → 调用 `/v2/x/user/info`，返回格式化用户资料
  - [ ] action=user_tweets + username → 调用 `/v2/x/user/tweets`
  - [ ] action=tweet_replies + tweet_id → 调用 `/v2/x/tweet/replies`
  - [ ] 无效 action → `ToolResult(IsError: true)`，Content 包含 "Invalid action"
  - [ ] action=user_info 但未提供 username → Content 包含 "'username' is required"
  - [ ] action=tweet_replies 但未提供 tweet_id → Content 包含 "'tweet_id' is required"
  - [ ] `ParameterSchema` 有效性
- **依赖**: 2.3
- **预计**: 2h

### 4.5 ✅ WebFetchToolTests

- **文件**: `tests/StarAgent.Tests/Tools/Web/WebFetchToolTests.cs`（新建）
- **Mock 方式**: NSubstitute mock `IFeloApiClient`
- **测试用例**:
  - [ ] 正常抓取返回 markdown 内容
  - [ ] 缺少 url 参数 → `ToolResult(IsError: true)`
  - [ ] output_format="text" 正确传递给 API
  - [ ] 超长响应被截断 + 包含截断标记 `"[Content truncated at"`
  - [ ] Unicode 字符截断安全（不截断多字节字符中间）
  - [ ] target_selector 和 with_readability 正确传递
  - [ ] `ParameterSchema` 有效性
- **依赖**: 2.4
- **预计**: 2h

### 4.6 ✅ 运行全部单元测试

- **命令**: `dotnet test --filter "FullyQualifiedName~StarAgent.Tests"`
- **验证**: 全部通过，无新增警告
- **依赖**: 4.0～4.5
- **预计**: 5min

---

## Phase 5: 集成测试（依赖 Phase 2 + Phase 4 通过，不依赖 Phase 3）

### 5.1 ✅ WebToolChainTests 工具链集成测试

- **文件**: `tests/StarAgent.IntegrationTests/Tools/WebToolChainTests.cs`（新建）
- **测试方式**: FakeLlmClient + 手写 `FakeFeloApiClient`（实现 `IFeloApiClient`，不使用 NSubstitute）
- **测试用例**:
  - [ ] FakeLlmClient 发出 `web_search` 工具调用 → ToolRegistry 路由 → WebSearchTool 执行 → 结果返回 LLM
  - [ ] FakeLlmClient 发出 `x_search_tweets` 工具调用 → 路由正确
  - [ ] API 错误（FakeFeloApiClient 抛 FeloApiException）时 `IsError: true` 正确传回 LLM 下一轮对话
  - [ ] 无 Felo 工具注册时，工具调用返回 "Tool 'web_search' not found"（确认与 ToolRegistry 第 37 行消息一致）
- **验证**: `dotnet test --filter "FullyQualifiedName~StarAgent.IntegrationTests"` 全部通过
- **依赖**: Phase 2（工具实现）、4.6（单元测试通过）
- **预计**: 2h

---

## Phase 6: 端到端验证（依赖 Phase 3 + Phase 5）

### 6.1 ✅ 功能验证（需 FELO_API_KEY）

- **步骤**:
  1. 设置环境变量 `FELO_API_KEY`
  2. `dotnet run --project src/StarAgent`
  3. 确认启动日志显示 `"Felo web tools registered"`
  4. 确认 `Available tools` 列表包含 `web_search, x_search_tweets, x_user_info, web_fetch`
  5. 测试交互及通过标准：
     - [ ] "搜索最近的 AI 新闻" → `web_search` 被调用，响应包含 `"Search results for"` 前缀和非空答案文本
     - [ ] "搜索关于 OpenAI 的推文" → `x_search_tweets` 被调用，响应包含至少 1 条推文信息
     - [ ] "查看 @elonmusk 的最新推文" → `x_user_info(action=user_tweets)` 被调用，响应包含推文列表
     - [ ] "提取这个网页的内容: https://example.com" → `web_fetch` 被调用，响应包含 HTML 页面文本内容
- **依赖**: 3.2、5.1
- **预计**: 1h

### 6.2 ✅ 降级验证（无 FELO_API_KEY）

- **步骤**:
  1. 确保 `FELO_API_KEY` 未设置，且 `appsettings.json` 中 `Felo.ApiKey` 为空
  2. `dotnet run --project src/StarAgent`
  3. 通过标准：
     - [ ] 启动日志包含 `"Felo API Key not configured, web search tools disabled"`
     - [ ] `Available tools` 列表不含 `web_search`、`x_search_tweets`、`x_user_info`、`web_fetch`
     - [ ] 现有工具（`read_file`、`write_file`、`list_files`、`execute_powershell`）正常工作
- **依赖**: 3.2、5.1
- **预计**: 0.5h

---

## 依赖关系图

```
Phase 0 (前置验证) ─────────────────────────────────────────────┐
  0.1 验证 Felo API + 保存响应样本                              │
  0.2 创建目录结构                                              │
                                                                │
Phase 1 (基础设施)                    ┌─ 1.4 appsettings.json   │
  1.1 ParameterConverter.ToString ────┤  (可与 1.1~1.3 并行)    │
  1.2 FeloOptions + IFeloApiClient ───┤                         │
  1.3 FeloApiClient (依赖 1.2) ───────┘                         │
                                                                │
Phase 1.5 (DTO 预定义)                                          │
  1.5.1 定义所有 DTO (依赖 0.1 + 1.3) ─────────────────────────┘
                          │
Phase 2 (工具实现)        │ ←── 2.1~2.4 可全部并行
  2.1 WebSearchTool ──────┤
  2.2 XSearchTweetsTool ──┤   ┌── 4.1 FeloApiClientTests (依赖 1.3，可并行)
  2.3 XUserInfoTool ──────┤   │
  2.4 WebFetchTool ───────┘   │
                          │   │
Phase 3 (集成注册)        │   │
  3.1 Program.cs ─────────┤   │  ←── 依赖 Phase 2
  3.2 编译验证            │   │
                          │   │
Phase 4 (单元测试)        │   │ ←── 4.0~4.5 可全部并行
  4.0 ParameterConverterTests ┤
  4.1 FeloApiClientTests ─────┤ ←── 可与 Phase 2 并行
  4.2 WebSearchToolTests ─────┤
  4.3 XSearchTweetsToolTests ─┤
  4.4 XUserInfoToolTests ─────┤
  4.5 WebFetchToolTests ──────┤
  4.6 运行全部单元测试 ───────┘
                          │
Phase 5 (集成测试)        │ ←── 不依赖 Phase 3
  5.1 WebToolChainTests ──┘

Phase 6 (端到端验证) ←── 依赖 Phase 3 + Phase 5
  6.1 功能验证
  6.2 降级验证
```

## 进度追踪

| 日期 | 完成任务 | 备注 |
|------|---------|------|
| 2026-03-16 | Phase 0: 0.1, 0.2 | API 端点验证通过（全部返回 JSON 非 SSE），目录创建完成 |
| 2026-03-16 | Phase 1: 1.1~1.4 | ParameterConverter.ToString、FeloOptions、IFeloApiClient、FeloApiClient、appsettings.json |
| 2026-03-16 | Phase 1.5: 1.5.1 | DTO 内嵌在各工具文件中，基于真实 API 响应定义 |
| 2026-03-16 | Phase 2: 2.1~2.4 | WebSearchTool、XSearchTweetsTool、XUserInfoTool、WebFetchTool |
| 2026-03-16 | Phase 3: 3.1~3.2 | Program.cs 注册 + 编译验证通过 |
| 2026-03-16 | Phase 4: 4.0~4.6 | 136 个单元测试全部通过（含 100 个新增） |
| 2026-03-16 | Phase 5: 5.1 | 28 个集成测试全部通过（含 4 个新增 WebToolChain 测试） |
| 2026-03-16 | Phase 6: 6.1~6.2 | 启动验证：有 Key 时 8 个工具注册，无 Key 时 4 个基础工具，降级正常 |
