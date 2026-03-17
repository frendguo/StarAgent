# WebSearch 功能实施计划

> v2 — 基于架构评审、代码质量评审、测试策略评审的反馈更新

## Context

StarAgent 目前有完整的 Agent Loop + Tool 系统（ITool 接口、ToolRegistry、4 个现有工具），但缺少 Web 搜索能力。基于调研报告（docs/websearch/research.md），选择 Felo 平台作为搜索后端，实现以下工具：

- **WebSearchTool** — 基于 Felo Search API (`/v2/chat`)，AI 搜索问答
- **XSearchTweetsTool** — 基于 Felo X Search API，搜索推文
- **XUserInfoTool** — 基于 Felo X Search API，获取用户资料和推文
- **WebFetchTool** — 基于 Felo Web Fetch API (`/v2/web/extract`)，网页内容提取

## 设计原则

1. **遵循现有模式**：所有新工具实现 `ITool` 接口，保持 `static readonly s_parameterSchema`、手动参数验证、`ToolResult(IsError: true)` 错误返回等既有模式
2. **接口抽象**：抽取 `IFeloApiClient` 接口，与项目中 `ILlmClient` 模式一致，方便 mock 测试
3. **配置驱动**：API Key 通过 appsettings.json + 环境变量 `FELO_API_KEY` 配置，优先级与 Anthropic Key 一致
4. **可选注册**：无 API Key 时跳过注册，不影响其他功能
5. **不修改 AgentLoop**：AgentLoop 无需改动，新工具只需在 Program.cs 中注册
6. **工具名不绑定供应商**：使用 `web_search` / `web_fetch` 而非 `felo_search`，未来切换后端对 LLM 透明

## 文件结构

```
src/StarAgent/
├── Tools/
│   ├── ParameterConverter.cs         # 修改：新增 ToString 方法
│   └── Web/                          # 新增目录
│       ├── IFeloApiClient.cs         # Felo API 客户端接口
│       ├── FeloApiClient.cs          # Felo API HTTP 客户端实现
│       ├── FeloOptions.cs            # 配置选项类
│       ├── WebSearchTool.cs          # Felo Search 工具
│       ├── XSearchTweetsTool.cs      # X 推文搜索工具
│       ├── XUserInfoTool.cs          # X 用户信息+推文工具
│       └── WebFetchTool.cs           # 网页内容提取工具
├── appsettings.json                  # 修改：新增 Felo 配置节
└── Program.cs                        # 修改：注册 Felo 工具

tests/StarAgent.Tests/
└── Tools/
    └── Web/                          # 新增目录
        ├── FeloApiClientTests.cs     # API 客户端单元测试（mock HttpMessageHandler）
        ├── WebSearchToolTests.cs     # 搜索工具单元测试（mock IFeloApiClient）
        ├── XSearchTweetsToolTests.cs # X 推文搜索单元测试
        ├── XUserInfoToolTests.cs     # X 用户信息单元测试
        └── WebFetchToolTests.cs      # 网页提取工具单元测试

tests/StarAgent.IntegrationTests/
└── Tools/
    └── WebToolChainTests.cs          # 新增：工具链集成测试
```

## 实施步骤

### Step 1: ParameterConverter 扩展

**文件**: `src/StarAgent/Tools/ParameterConverter.cs`

新增 `ToString` 方法，处理 `JsonElement.String` 情况（现有 `as string` 模式在 LLM 传入 JsonElement 时会静默返回 null）：

```csharp
public static string? ToString(object? value, string? defaultValue = null)
{
    return value switch
    {
        string s => s,
        JsonElement { ValueKind: JsonValueKind.String } je => je.GetString(),
        JsonElement je => je.GetRawText(),
        null => defaultValue,
        _ => value.ToString() ?? defaultValue
    };
}
```

### Step 2: FeloOptions 配置类

**文件**: `src/StarAgent/Tools/Web/FeloOptions.cs`

```csharp
namespace StarAgent.Tools.Web;

public class FeloOptions
{
    public string? ApiKey { get; set; }
    public string BaseUrl { get; set; } = "https://openapi.felo.ai";
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxResponseLength { get; set; } = 100_000; // 响应截断阈值（字符数）
}
```

### Step 3: IFeloApiClient 接口 + FeloApiClient 实现

**文件**: `src/StarAgent/Tools/Web/IFeloApiClient.cs`

```csharp
namespace StarAgent.Tools.Web;

public interface IFeloApiClient
{
    Task<TResponse> PostAsync<TRequest, TResponse>(
        string endpoint, TRequest body, CancellationToken ct = default);
}
```

**文件**: `src/StarAgent/Tools/Web/FeloApiClient.cs`

核心设计要点：

1. **接口实现**：实现 `IFeloApiClient` + `IDisposable`
2. **JSON 序列化**：静态 `JsonSerializerOptions`，配置 `SnakeCaseLower` + `PropertyNameCaseInsensitive` + `WhenWritingNull`
3. **错误处理**：失败时抛出 `FeloApiException`（自定义异常），由 Tool 层 catch 转为 `ToolResult(IsError: true)`
4. **四层错误分离**：
   - `OperationCanceledException` → 穿透，不捕获（与 ToolRegistry 模式一致）
   - `HttpRequestException` / 超时 → 包装为 `FeloApiException`
   - HTTP 非 2xx → `response.EnsureSuccessStatusCode()`
   - `JsonException` → 包装为 `FeloApiException`，附带截断的原始响应文本
5. **构造函数**：设置 `BaseAddress`、`Authorization` header、`Timeout`，之后不再修改 `DefaultRequestHeaders`
6. **IDisposable**：标准 `_disposed` 字段模式，幂等 Dispose

```csharp
namespace StarAgent.Tools.Web;

public class FeloApiException : Exception
{
    public FeloApiException(string message, Exception? inner = null) : base(message, inner) { }
}

public class FeloApiClient : IFeloApiClient, IDisposable
{
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private bool _disposed;

    public FeloApiClient(FeloOptions options) { /* ... */ }

    public async Task<TResponse> PostAsync<TRequest, TResponse>(
        string endpoint, TRequest body, CancellationToken ct = default)
    {
        // 序列化 → POST → 反序列化
        // OperationCanceledException 穿透
        // 其他异常包装为 FeloApiException
    }

    public void Dispose() { /* 标准幂等 Dispose */ }
}
```

### Step 4: WebSearchTool

**文件**: `src/StarAgent/Tools/Web/WebSearchTool.cs`

- **Name**: `web_search`
- **Description**: "Search the web for current information. Returns an AI-generated answer with source analysis."
- **Parameters**:
  - `query` (string, 必需)
- **API**: `POST /v2/chat` → `{"query": "..."}`
- **响应处理**: 提取 `answer` 和 `query_analysis`，格式化为结构化纯文本

输出格式（LLM 友好的纯文本，非 JSON）：
```
Search results for "query term":

{answer 内容}

Optimized queries: query1, query2, ...
```

错误处理：catch `FeloApiException` → `ToolResult(message, IsError: true)`

### Step 5: X Search 工具（拆分为 2 个独立工具）

原 XSearchTool 5 合 1 设计存在问题（LLM 决策负担大、参数 schema 冲突），拆分为：

#### 5a. XSearchTweetsTool — 搜索推文

**文件**: `src/StarAgent/Tools/Web/XSearchTweetsTool.cs`

- **Name**: `x_search_tweets`
- **Description**: "Search tweets on X (Twitter) by keyword."
- **Parameters**:
  - `query` (string, 必需)
  - `limit` (integer, 可选, 默认 10)
- **API**: `POST /v2/x/tweet/search`

#### 5b. XUserInfoTool — 用户信息 + 用户推文 + 推文回复

将 `user_info`、`user_tweets`、`tweet_replies` 合并为一个工具（功能相关性高，都围绕"查看特定用户/推文的详情"）：

**文件**: `src/StarAgent/Tools/Web/XUserInfoTool.cs`

- **Name**: `x_user_info`
- **Description**: "Get X (Twitter) user profile, user tweets, or tweet replies. Use action parameter to specify: 'user_info' for profile, 'user_tweets' for recent tweets, 'tweet_replies' for replies to a tweet."
- **Parameters**:
  - `action` (string, 必需) — `user_info` | `user_tweets` | `tweet_replies`
  - `username` (string, 可选) — user_info/user_tweets 时必需
  - `tweet_id` (string, 可选) — tweet_replies 时必需
  - `limit` (integer, 可选, 默认 10)
- **API**: 根据 action 路由到 `/v2/x/user/info`、`/v2/x/user/tweets`、`/v2/x/tweet/replies`

这样拆分后，LLM 面对"搜索推文"和"查看用户/推文详情"两种明确不同的意图时，选择更精准。

### Step 6: WebFetchTool

**文件**: `src/StarAgent/Tools/Web/WebFetchTool.cs`

- **Name**: `web_fetch`
- **Description**: "Fetch and extract content from a webpage URL. Converts HTML to clean markdown or text."
- **Parameters**:
  - `url` (string, 必需)
  - `output_format` (string, 可选, 默认 "markdown") — `html` | `markdown` | `text`
  - `target_selector` (string, 可选) — CSS 选择器
  - `with_readability` (boolean, 可选, 默认 true)
- **API**: `POST /v2/web/extract`
- **响应截断**：内容超过 `FeloOptions.MaxResponseLength` 时截断，末尾附加 `\n[Content truncated at {limit} characters]`
- 截断时不截断 Unicode 多字节字符中间

### Step 7: 注册工具到 Program.cs

**文件**: `src/StarAgent/Program.cs`

```csharp
// Felo Web 工具（可选，需要 FELO_API_KEY）
var feloOptions = config.GetSection("Felo").Get<FeloOptions>() ?? new FeloOptions();
if (string.IsNullOrEmpty(feloOptions.ApiKey))
{
    feloOptions.ApiKey = Environment.GetEnvironmentVariable("FELO_API_KEY");
}

if (!string.IsNullOrEmpty(feloOptions.ApiKey))
{
    using var feloClient = new FeloApiClient(feloOptions);  // using var 管理生命周期
    toolRegistry.Register(new WebSearchTool(feloClient));
    toolRegistry.Register(new XSearchTweetsTool(feloClient));
    toolRegistry.Register(new XUserInfoTool(feloClient));
    toolRegistry.Register(new WebFetchTool(feloClient, feloOptions));
    startupLogger.LogInformation("Felo web tools registered (API Key configured)");
}
else
{
    startupLogger.LogWarning("Felo API Key not configured, web search tools disabled");
}
```

> **注意**：`using var` 的作用域需要覆盖 `agent.RunAsync()` 的整个生命周期，实际实现时需要调整声明位置确保不会提前 Dispose。

### Step 8: 更新 appsettings.json

新增 `Felo` 配置节（**不在此文件中存放 API Key**，仅作为结构声明）：
```json
{
  "Felo": {
    "ApiKey": "",
    "BaseUrl": "https://openapi.felo.ai",
    "TimeoutSeconds": 30,
    "MaxResponseLength": 100000
  }
}
```

### Step 9: 单元测试

分层 mock 策略：
- **FeloApiClientTests** → mock `HttpMessageHandler`（测试 HTTP 序列化/反序列化/错误处理）
- **工具 Tests** → mock `IFeloApiClient`（NSubstitute，测试参数验证和响应格式化）

#### FeloApiClientTests（mock HttpMessageHandler）

- 成功 POST 返回反序列化结果
- 缺少 API Key 构造时抛出 `ArgumentException`
- HTTP 401 → `FeloApiException` 包含 "Unauthorized"
- HTTP 429 → `FeloApiException` 包含 "Too Many Requests"
- HTTP 500 → `FeloApiException`
- JSON 反序列化失败 → `FeloApiException` 附带原始响应文本
- 网络异常 (`HttpRequestException`) → `FeloApiException`
- `CancellationToken` 取消 → `OperationCanceledException` 穿透
- 验证请求 Header（Authorization Bearer、Content-Type）
- 验证请求体 snake_case 序列化

#### WebSearchToolTests（mock IFeloApiClient）

- 正常搜索返回格式化纯文本结果
- 缺少 `query` 参数 → `ToolResult(IsError: true)`
- `FeloApiException` → `ToolResult(IsError: true)`
- 验证 `ToolResult.Content` 的精确格式（参照 ReadFileToolTests 风格）
- 验证 `ParameterSchema` 的 JSON Schema 有效性

#### XSearchTweetsToolTests（mock IFeloApiClient）

- 正常搜索返回格式化推文列表
- 缺少 `query` 参数 → 错误
- `limit` 参数正确传递
- 验证调用了正确的端点 `/v2/x/tweet/search`

#### XUserInfoToolTests（mock IFeloApiClient）

- `action=user_info` + username → 调用 `/v2/x/user/info`
- `action=user_tweets` + username → 调用 `/v2/x/user/tweets`
- `action=tweet_replies` + tweet_id → 调用 `/v2/x/tweet/replies`
- 无效 action → 错误
- action 需要 username 但未提供 → 错误
- action 需要 tweet_id 但未提供 → 错误

#### WebFetchToolTests（mock IFeloApiClient）

- 正常抓取返回 markdown 内容
- 缺少 `url` 参数 → 错误
- 不同 `output_format` 正确传递给 API
- 超长响应被截断 + 截断标记
- `target_selector` 和 `with_readability` 正确传递

### Step 10: 集成测试

**文件**: `tests/StarAgent.IntegrationTests/Tools/WebToolChainTests.cs`

使用 FakeLlmClient + mock IFeloApiClient，测试完整工具链路由：

- FakeLlmClient 发出 `web_search` 工具调用 → ToolRegistry 路由 → WebSearchTool 执行 → 结果返回
- FakeLlmClient 发出 `x_search_tweets` 工具调用 → 路由正确
- API 错误时 `IsError: true` 正确传回 LLM 的下一轮对话
- 无 API Key 注册时，工具调用返回 "Tool not found"

## 关键文件修改清单

| 文件 | 操作 | 说明 |
|------|------|------|
| `src/StarAgent/Tools/ParameterConverter.cs` | **修改** | 新增 ToString 方法 |
| `src/StarAgent/Tools/Web/IFeloApiClient.cs` | 新增 | API 客户端接口 |
| `src/StarAgent/Tools/Web/FeloApiClient.cs` | 新增 | API 客户端实现 + FeloApiException |
| `src/StarAgent/Tools/Web/FeloOptions.cs` | 新增 | 配置选项类 |
| `src/StarAgent/Tools/Web/WebSearchTool.cs` | 新增 | 搜索工具 |
| `src/StarAgent/Tools/Web/XSearchTweetsTool.cs` | 新增 | X 推文搜索工具 |
| `src/StarAgent/Tools/Web/XUserInfoTool.cs` | 新增 | X 用户信息工具 |
| `src/StarAgent/Tools/Web/WebFetchTool.cs` | 新增 | 网页提取工具 |
| `src/StarAgent/appsettings.json` | **修改** | 新增 Felo 配置节 |
| `src/StarAgent/Program.cs` | **修改** | 注册 Felo 工具 |
| `tests/StarAgent.Tests/Tools/Web/FeloApiClientTests.cs` | 新增 | API 客户端测试 |
| `tests/StarAgent.Tests/Tools/Web/WebSearchToolTests.cs` | 新增 | 搜索工具测试 |
| `tests/StarAgent.Tests/Tools/Web/XSearchTweetsToolTests.cs` | 新增 | X 推文搜索测试 |
| `tests/StarAgent.Tests/Tools/Web/XUserInfoToolTests.cs` | 新增 | X 用户信息测试 |
| `tests/StarAgent.Tests/Tools/Web/WebFetchToolTests.cs` | 新增 | 网页提取测试 |
| `tests/StarAgent.IntegrationTests/Tools/WebToolChainTests.cs` | 新增 | 工具链集成测试 |

## 评审意见采纳记录

| 评审意见 | 采纳 | 处理方式 |
|---------|------|---------|
| 抽取 IFeloApiClient 接口 | ✅ | Step 3 新增接口 |
| using var 管理 FeloApiClient 生命周期 | ✅ | Step 7 Program.cs |
| XSearchTool 拆分 | ✅ | 拆为 XSearchTweetsTool + XUserInfoTool（2 个工具） |
| JSON SnakeCaseLower 配置 | ✅ | Step 3 静态 JsonSerializerOptions |
| 失败抛 FeloApiException | ✅ | Step 3 替代元组返回值 |
| OperationCanceledException 穿透 | ✅ | Step 3 四层错误分离 |
| WebFetchTool 响应截断 | ✅ | Step 6 MaxResponseLength |
| ParameterConverter.ToString | ✅ | Step 1 处理 JsonElement.String |
| 分层 mock 测试策略 | ✅ | Step 9 HttpMessageHandler + IFeloApiClient |
| 集成测试工具链路由 | ✅ | Step 10 WebToolChainTests |
| 返回结构化纯文本而非 JSON | ✅ | Step 4/5/6 输出格式 |
| appsettings.json 不存明文 Key | ✅ | Step 8 空字符串 |
| ISearchProvider 抽象 | ❌ 暂不采纳 | YAGNI，当前阶段不需要 |
| HTTP 429/503 重试 | ❌ 暂不采纳 | 首版保持简单，后续按需添加 |

## 验证方案

1. **编译验证**: `dotnet build` 无错误无警告
2. **单元测试**: `dotnet test --filter "FullyQualifiedName~StarAgent.Tests"` 全部通过
3. **集成测试**: `dotnet test --filter "FullyQualifiedName~StarAgent.IntegrationTests"` 全部通过
4. **端到端测试**: 设置 `FELO_API_KEY` 环境变量，运行 StarAgent，测试：
   - "搜索最近的 AI 新闻" → 触发 `web_search`
   - "搜索关于 OpenAI 的推文" → 触发 `x_search_tweets`
   - "查看 @elonmusk 的最新推文" → 触发 `x_user_info` (action=user_tweets)
   - "提取这个网页的内容: https://example.com" → 触发 `web_fetch`
5. **无 API Key 验证**: 不设置 FELO_API_KEY，确认启动日志显示警告但不报错，其他工具正常工作
