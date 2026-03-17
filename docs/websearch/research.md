# StarAgent WebSearch 功能调研报告

> 调研日期：2026-03-16
> 目标：为 StarAgent（C# Agent 框架）新增 WebSearch 功能提供技术选型依据

---

## 目录

- [一、执行摘要](#一执行摘要)
- [二、主流 AI Coding 工具的 WebSearch 实现](#二主流-ai-coding-工具的-websearch-实现)
- [三、第三方 Search API 服务对比](#三第三方-search-api-服务对比)
- [四、开源框架中的 WebSearch 集成方案](#四开源框架中的-websearch-集成方案)
- [五、架构设计模式总结](#五架构设计模式总结)
- [六、针对 StarAgent 的建议](#六针对-staragent-的建议)
- [七、参考资源](#七参考资源)

---

## 一、执行摘要

### 核心发现

1. **架构趋势**：从单一 API 调用演进到 Agentic RAG（自主决策的检索增强生成），MCP（Model Context Protocol）已成为工具集成的行业标准
2. **搜索后端**：Brave Search、Tavily、Exa 是 AI Agent 场景的三大首选方案，Bing Search API 将于 2026 年 8 月停用
3. **工具接口**：Function Calling + JSON Schema 是主流范式，Semantic Kernel 的 `[KernelFunction]` 是 C# 生态的最佳实践
4. **两阶段搜索**：搜索（Search）和抓取（Fetch/Scrape）分离是主流设计，Claude Code 的 WebSearch + WebFetch 双工具模式被广泛认可

### 推荐方案概要

| 维度 | 推荐 | 理由 |
|------|------|------|
| 搜索后端（首选） | **Brave Search API** | 速度快(669ms)、独立索引、隐私优先、Agent 评分最高(14.89/15) |
| 搜索后端（备选） | **Tavily** | AI 原生设计、免费额度慷慨(1000/月)、RAG 优化 |
| 架构模式 | **搜索+抓取双工具** | 参考 Claude Code 的 WebSearch + WebFetch 分离设计 |
| 工具接口 | **ISearchProvider 抽象** | 支持多后端切换，参考 Semantic Kernel Plugin 模式 |
| 协议标准 | **MCP 兼容** | 已成为行业标准，支持跨工具互操作 |

---

## 二、主流 AI Coding 工具的 WebSearch 实现

### 2.1 工具对比总览

| 工具 | 搜索后端 | 触发方式 | 网页抓取 | MCP 支持 |
|------|---------|---------|---------|---------|
| **Claude Code** | Anthropic 自建 (web_search_20250305) | 手动触发 | WebFetch 工具 | ⭐⭐⭐⭐⭐ |
| **Cursor** | 私有后端 | @Web 手动 / Always Search 自动 | 隐含支持 | ⭐⭐ |
| **GitHub Copilot** | 模型原生搜索 / Bing 回退 | 自动触发 | 未确认 | ⭐ |
| **Windsurf** | 私有 + @URL 指定 | Flow 实时感知 | Cascade 集成 | ⭐⭐⭐ |
| **Augment Code** | search_engine API | 自动触发 | scrape_as_markdown | ⭐⭐⭐ |
| **Cline / Roo Code** | MCP 生态 (Brave/Tavily/Exa 等) | 工具依赖 | MCP 依赖 | ⭐⭐⭐⭐⭐ |
| **Aider** | 直接网页集成 | 链接粘贴 | 自动抓取 | ⭐ |

### 2.2 Claude Code — 参考标杆

**双工具架构**：
- **WebSearch** (`web_search_20250305`)：返回标题 + URL，支持 `allowed_domains` / `blocked_domains` 过滤
- **WebFetch** (`web_fetch_20250910`)：接收 URL + prompt，用 Haiku 模型摘要页面内容，HTML→Markdown，大页面截断至 100KB

**设计理念**：两工具分离保持主 Agent 精简，限制注入面，在成本/安全性/体验间取得平衡。WebFetch 强制 125 字符引用限制，防止过度引用和注入攻击。

**2026 年新功能 — Dynamic Filtering**：
- 使用 `web_search_20260209` / `web_fetch_20260209` 工具版本
- Claude 自动编写并执行 Python 代码过滤搜索/抓取内容
- 精准度提升 11%（Sonnet: 33.3%→46.6%，Opus: 45.3%→61.6%），Token 成本降低 24%

**15 分钟缓存机制**：WebFetch 内置缓存，相同 URL 重复请求直接返回缓存结果。

### 2.3 Cursor — 手动+自动混合模式

- `@Web` 标记：显式手动触发
- `Always search the web` 设置：Settings > Features > Chat 启用，每次查询自动联网
- 私有搜索后端，根据查询和上下文动态构建搜索请求

### 2.4 Cline / Roo Code — MCP 生态最成熟

MCP 配置层级：
- **全局配置**：`mcp_settings.json`（跨工作区）
- **项目配置**：`.roo/mcp.json`（项目级）

热门搜索 MCP 服务器：Tavily（搜索+提取+地图+爬取）、Google Search（搜索+链接追踪）、Brave Search（6 种工具）、Exa（神经/语义搜索）、Firecrawl（网页抓取+搜索）

### 2.5 搜索架构模式分类

**模式 1：内置原生搜索**（Claude Code、Cursor、Windsurf、Copilot）
- 优点：集成度高、响应快、用户体验一致
- 缺点：定制性低、功能受限

**模式 2：MCP 模块化生态**（Cline、Claude Code MCP、Roo Code）
- 优点：高度定制、功能丰富、社区驱动
- 缺点：需要配置、学习曲线陡

**模式 3：集成第三方 API**（Augment Code、Aider）
- 优点：精简架构、集中维护
- 缺点：需要 API 密钥、成本可见

### 2.6 自动搜索 vs 手动触发设计哲学

| 学派 | 代表工具 | 理念 |
|------|---------|------|
| **手动驱动** | Claude Code, Cline | 开发者是决策中心，避免中断 deep focus 状态，成本和上下文可控 |
| **自动感知** | Windsurf, Copilot | 减少认知负担，实时响应无感增强 |
| **混合模式** | Cursor | 提供选择，用户自行权衡 |

---

## 三、第三方 Search API 服务对比

### 3.1 综合评分排名

基于 2025-2026 年实测的 Agent 评分（满分 15）：

| 排名 | API | Agent 评分 | 延迟 | SimpleQA 准确率 | 价格 |
|------|-----|----------|------|----------------|------|
| 🥇 | **Brave Search** | 14.89 | 669ms | 高 | $5/1k queries |
| 🥈 | **Firecrawl** | 14.58 | 中等 | 14.58/15 | $16/月起 |
| 🥉 | **Exa** | 14.39 | 2.5s | 94.9% | $1.50/1k |
| 4 | **Perplexity** | - | 358ms | 93.9% | $0.005/搜索 + tokens |
| 5 | **Tavily** | ~11.5 | 1.9s | 93.3% | 免费1k/月, $30/月起 |
| 6 | **You.com** | - | 445ms | 93% | $5/1k |
| 7 | **Serper.dev** | - | 1.83s | 中 | $0.30-1.00/1k |
| 8 | **SerpAPI** | - | 5.49s | 中 | $75/5k起 |
| 9 | **Google CSE** | - | - | 中 | 免费100/天 + $5/1k |
| ⚠️ | **Bing Search (Azure)** | - | - | - | **2026年8月停用** |

### 3.2 详细服务分析

#### Brave Search API — 速度与隐私标杆

- **独立 Web 索引**：不依赖 Google/Bing，30+ 亿页
- **LLM Context 端点**：专为 AI 优化的紧凑输出格式
- **隐私优先**：SOC 2 Type II 认证，不追踪用户数据
- **定价**：$5/1k queries，LLM Context $5/1k
- **MCP**：✅ 官方 MCP Server + 多个社区实现
- **适用**：隐私敏感应用、速度关键的交互式 Agent、企业级环境

#### Tavily — AI Agent 最友好

- **RAG 场景优化**：搜索+抓取+过滤+提取一站式
- **LLM-ready 输出**：已预处理为 LLM 上下文，减少后处理
- **免费慷慨**：1,000 credits/月免费
- **定价**：Project $30/月（4,000 credits），追加 $100（8,000 credits 永不过期）
- **端点**：`/research`（多角度分析+综合报告）、Extract API、Map API
- **MCP**：✅ 官方 Tavily MCP Server
- **适用**：RAG 管道、初创企业快速原型、引文质量要求高的应用

#### Exa (formerly Metaphor) — 语义搜索之王

- **神经网络搜索**：链接预测训练的嵌入模型，基于含义而非关键词
- **SimpleQA 准确率最高**：94.9%
- **Find Similar**：根据 URL 发现相似内容
- **定价**：$1.50/1k searches
- **MCP**：⚠️ 社区集成（mcp-omnisearch）
- **适用**：学术研究、内容发现、复杂语义查询

#### Serper.dev — 性价比之王

- **Google SERP 代理**：返回原始搜索结果
- **极低成本**：$0.30-1.00/1k（比 SerpAPI 便宜 10-100 倍）
- **免费额度**：注册时 2,500 查询
- **缺点**：输出"原始"，需要额外 LLM 后处理
- **MCP**：⚠️ 社区实现

#### Firecrawl — 网页数据全能工具

- **能力全面**：Scrape（单页）、Crawl（整域）、Extract（AI 字段提取）、Agent（多步骤研究）
- **LLM-ready Markdown**：去除广告/导航/页脚
- **Browser Sandbox**：JavaScript 处理和自动化
- **定价**：免费 500 credits，Hobby $16/月（3k），Standard $83/月（100k）
- **GitHub Stars**：85,000+

#### Jina AI Reader — 网页提取专家

- **极简使用**：URL 前加 `https://r.jina.ai/` 即可
- **免费**：新用户 10M tokens，基础功能完全免费
- **定位**：网页→Markdown 转换，与搜索 API 配合使用

### 3.3 重要趋势警告

**⚠️ Bing Search API 停用**：Microsoft 将于 2026 年 8 月 11 日完全停用 Bing Search API，新部署已不可能。替代方案"Grounding with Bing Search"成本上升 40-483%。**不建议新项目使用 Bing Search API。**

### 3.4 定价速查表（月度 10,000 查询场景）

| API | 月成本 | 备注 |
|-----|--------|------|
| Serper | $3-10 | 最便宜，需自行处理结果 |
| Tavily | $30 | 4k credits 含在内，超出另购 |
| Exa | $15 | 质量最高 |
| Brave | $50 | 速度+隐私最佳 |
| You.com | $50 | 企业级+行业垂直 |
| SerpAPI | $75+ | 最贵，不推荐新项目 |

### 3.5 MCP Server 支持情况

| API | MCP 支持 | 状态 |
|-----|---------|------|
| Tavily | ✅ 官方 | 活跃维护 |
| Brave Search | ✅ 官方 + 社区 | 活跃 |
| You.com | ✅ 官方 | 2025年10月发布 |
| Serper | ⚠️ 社区 | muka-web-search-serper |
| Jina AI | ✅ 社区集成 | 多个 MCP 工具 |
| Firecrawl | ⚠️ 社区 | 非官方 |
| Exa | ⚠️ 社区 | mcp-omnisearch |
| Perplexity | ❌ 无官方 | 仅 API |
| Google CSE | ❌ | 不推荐 |

### 3.6 Felo 平台全套工具链分析

Felo（felo.ai）提供了一套完整的 AI 搜索和内容提取工具链，已有 Claude Code Skill 实现可供参考。

#### 3.6.1 Felo Search — AI 搜索问答

- **端点**：`POST https://openapi.felo.ai/v2/chat`
- **认证**：Bearer token（`FELO_API_KEY`）
- **请求**：`{"query": "用户查询"}`
- **响应**：`{"answer": "AI 生成的综合答案", "query_analysis": ["优化查询词1", "优化查询词2"]}`
- **特点**：
  - 返回的是 **AI 总结后的答案**，不是原始搜索结果列表（无 title/url/snippet）
  - 多语言支持（中文、日文、英文）
  - 响应语言跟随查询语言
- **局限**：没有原始搜索结果，Agent 无法自行判断信息来源和可靠性

#### 3.6.2 Felo X Search — X/Twitter 数据搜索

提供 5 个 X/Twitter 相关 API 端点：

| 端点 | 功能 | 请求示例 |
|------|------|---------|
| `POST /v2/x/user/info` | 批量获取用户资料 | `{"usernames": ["elonmusk"]}` |
| `POST /v2/x/user/search` | 搜索用户 | `{"query": "artificial intelligence"}` |
| `POST /v2/x/user/tweets` | 获取用户推文 | `{"username": "elonmusk", "limit": 20}` |
| `POST /v2/x/tweet/search` | 搜索推文 | `{"query": "AI news", "limit": 20}` |
| `POST /v2/x/tweet/replies` | 获取推文回复 | `{"tweet_ids": ["1234567890"]}` |

- **特点**：支持高级搜索语法、时间范围过滤、分页游标
- **输出**：格式化的 Markdown（用户资料、推文内容、互动数据）或原始 JSON

#### 3.6.3 Felo Web Fetch — 网页内容提取

- **端点**：`POST https://openapi.felo.ai/v2/web/extract`
- **功能**：将网页 URL 转换为 HTML/Markdown/Text
- **核心参数**：

| 参数 | 说明 |
|------|------|
| `url` | 目标网页 URL（必填） |
| `output_format` | `html` / `markdown` / `text` |
| `crawl_mode` | `fast`（快速）/ `fine`（精细） |
| `target_selector` | CSS 选择器，提取页面特定区域 |
| `with_readability` | 可读性模式（提取正文） |
| `set_cookies` | 自定义 Cookie |
| `user_agent` | 自定义 UA |

- **特点**：类似 Jina Reader + Firecrawl 的功能，支持 CSS 选择器精确提取

#### 3.6.4 Felo SuperAgent — 深度 AI 对话

- **端点**：`POST /v2/conversations` → SSE 流式响应
- **功能**：SuperAgent 模式的 AI 对话，支持 LiveDoc 关联和连续对话
- **特点**：SSE 实时流式输出，支持多轮对话上下文

#### 3.6.5 Felo 平台综合评价

| 维度 | 评价 |
|------|------|
| **API 覆盖** | ⭐⭐⭐⭐ 搜索+抓取+社交+对话，功能全面 |
| **搜索质量** | ⭐⭐⭐ 返回 AI 总结答案，缺少原始搜索结果 |
| **定价** | 免费计划 + Pro $14.99/月，统一信用系统 |
| **适用场景** | 快速问答、X/Twitter 数据、网页提取 |
| **Agent 友好** | ⚠️ 搜索结果无 URL/snippet，不利于 Agent 自主判断 |
| **MCP 支持** | ❌ 无 MCP Server 实现 |

**对 StarAgent 的参考价值**：
- Web Fetch（`/v2/web/extract`）的 CSS 选择器 + 输出格式设计值得参考
- X/Twitter 搜索的多端点设计（用户/推文/回复分离）是社交搜索的好范例
- 但搜索 API 返回 AI 总结而非原始结果，不适合作为 Agent 的搜索后端

### 3.7 Google / Bing 传统搜索引擎接入路径补充

虽然 Google 和 Bing 的传统 API 在变化，但它们仍然是搜索质量的标杆。以下是当前各种接入路径：

#### Google 搜索接入方式

| 方式 | 说明 | 状态 |
|------|------|------|
| **Google Custom Search (CSE)** | 官方 API，免费 100/天 + $5/1k | 可用，但 Site Restricted API 已停用 |
| **Google Vertex AI Search** | Google Cloud 企业级搜索方案 | Google 主推的替代路径 |
| **Gemini API — Grounding with Google Search** | Gemini 模型直接内置 Google Search grounding | 新路线，绑定 Gemini 模型 |
| **Serper.dev（代理）** | 非官方 Google SERP 代理 | ✅ 最便宜的 Google 搜索接入方式 |
| **SerpAPI（代理）** | 非官方多引擎 SERP 代理 | 可用但贵 |

#### Bing 搜索接入方式

| 方式 | 说明 | 状态 |
|------|------|------|
| **Bing Web Search API (Azure)** | 传统官方 API | ⚠️ **2026年8月11日停用** |
| **Azure AI Agent — Grounding with Bing Search** | 新的替代方案 | $35/1k（比旧 API 贵 40-483%） |
| **Semantic Kernel BingConnector** | .NET SDK 内置连接器 | 依赖 Bing API，需关注停用时间线 |

#### Google/Bing vs AI 原生搜索质量对比

| 维度 | Google/Bing | AI 原生（Brave/Tavily/Exa） |
|------|------------|--------------------------|
| 索引覆盖 | 最广（万亿级页面） | 较广但不及 Google |
| 实时性 | 最好 | 好 |
| 搜索意图理解 | 关键词匹配为主 | 语义理解（Exa 尤其突出） |
| AI Agent 友好 | 需要自行处理 SERP | 输出已优化为 LLM 格式 |
| 隐私 | 追踪用户数据 | Brave 不追踪 |
| 成本 | 中等到高 | 低到中等 |

**结论**：Google/Bing 搜索质量仍是标杆，但 API 接入方式在变化。对于 StarAgent：
- 如需 Google 搜索质量，通过 **Serper.dev** 代理接入是最经济的方式
- Bing API 即将停用，**不建议新项目依赖**
- AI 原生搜索 API（Brave/Tavily）在 Agent 场景下综合体验更优

---

## 四、开源框架中的 WebSearch 集成方案

### 4.1 框架对比总览

| 框架 | 语言 | 工具接口 | 搜索后端 | MCP 支持 |
|------|------|---------|---------|---------|
| **Semantic Kernel** | C#/Python | [KernelFunction] + Plugin | Bing、自定义 | ✅ 完整 |
| **LangChain** | Python/JS | @tool / BaseTool | DuckDuckGo, Serper, Tavily, Brave, SerpAPI | ✅ 原生 |
| **AutoGen** | Python | @register_for_llm() | WebSurferAgent (Playwright) | ⚠️ 间接 |
| **CrewAI** | Python | Agent Tools | SerperDev, Weaviate | ❌ |
| **OpenAI Agents SDK** | Python | JSON Schema functions | 内置 WebSearchTool | ⚠️ 通过 Custom Tools |
| **Claude Agent SDK** | TS/JS | MCP Tools | MCP 搜索服务器 | ✅ MCP-First |
| **Dify** | Python | Plugin System | Google, Brave, Tavily, Bing 等 50+ | ✅ |
| **OpenDevin** | Python | Event Stream | Chromium + Playwright | ❌ |

### 4.2 Semantic Kernel（C# 重点关注）

**Plugin 架构**：
```csharp
public class SearchPlugin
{
    [KernelFunction("search_web")]
    [Description("搜索网页获取信息")]
    public async Task<string> SearchAsync(
        [Description("搜索查询")] string query,
        [Description("返回结果数")] int maxResults = 5)
    {
        // 实现逻辑
    }
}

// 注册到 Kernel
kernel.Plugins.AddFromType<SearchPlugin>();
```

**WebSearchEnginePlugin 返回结构**：
```csharp
public class WebPage
{
    public string Title { get; set; }
    public string Snippet { get; set; }
    public string Url { get; set; }
}
```

**ITextSearch 接口**（Preview）：
```csharp
public interface ITextSearch
{
    Task<IAsyncEnumerable<TextSearchResult>> SearchAsync(
        string query,
        TextSearchOptions? options = null,
        CancellationToken cancellationToken = default);
}
```

**ToolCallBehavior 选项**：
- `AutoInvokeKernelFunctions`：自动调用，推荐用于搜索
- `RequireFunction`：强制至少一个函数调用
- `EnableKernelFunctions`：可选函数调用

**MCP 集成**（SK v2.0+）：
```csharp
kernel.Plugins.AddMcpServer(new Uri("stdio://path/to/mcp-server"));
```

### 4.3 LangChain — 生态最丰富

**搜索工具列表**：

| 搜索后端 | 类名 | 特点 |
|---------|------|------|
| DuckDuckGo | DuckDuckGoSearchRun | 隐私优先，无需 API key |
| Google Serper | GoogleSerperAPIWrapper | 快速，成本低 |
| Tavily | TavilySearchResults | AI 专用，支持 RAG |
| SerpAPI | SerpAPIWrapper | 多引擎支持 |
| Brave | BraveSearch | 独立索引，隐私 |

**结果处理**：返回 `List[Dict]`（snippet, title, link），支持 `max_results`、`include_answer`、`include_raw_content` 等参数。

**LangGraph MCP 原生支持**：自动发现 MCP 工具。

### 4.4 OpenAI Agents SDK — 内置 WebSearch

- **WebSearchTool** 是一级公民，与 File Search、Computer Use 并列
- 集成 Responses API，自动引文，SimpleQA 基准 90%+
- 最简单的集成路径，但锁定 OpenAI 生态

### 4.5 搜索结果处理管道（通用模式）

```
搜索 API 调用
    ↓
原始结果格式化
    ├─ URL 去重
    ├─ HTML → Text 清理
    ├─ 针对 context window 截断
    └─ 引文/来源提取
    ↓
结构化格式输出 (JSON/Markdown)
    ├─ 最简：{title, snippet, url}
    ├─ 标准：+ content, date
    └─ 完整：+ confidence, type
    ↓
发送给 LLM
    ├─ 方案A：作为工具结果（tool_result）
    ├─ 方案B：注入到上下文（context injection）
    └─ 方案C：流式处理（边搜边显示）
```

### 4.6 API 搜索 vs 浏览器自动化

| 特性 | API 搜索 | 浏览器自动化 |
|------|---------|------------|
| 速度 | 快（100ms-1s） | 慢（5-30s/页） |
| 成本 | 便宜 | 昂贵（每决策一次 LLM） |
| 灵活性 | 受限于 API | 完全灵活 |
| JavaScript | 无法处理 | 完全支持 |
| 交互 | 不可交互 | 可点击、填表 |
| 推荐 | 快速查询、RAG | 复杂任务、JS 重网站 |

---

## 五、架构设计模式总结

### 5.1 三种工具接口范式

| 范式 | 代表 | JSON Schema | 参数验证 | C# 适用性 |
|------|------|-----------|---------|----------|
| **Decorator** | LangChain @tool | 自动生成 | Pydantic | ❌ Python 专属 |
| **KernelFunction** | Semantic Kernel | 自动生成 | 类型系统 | ✅ 最佳 |
| **JSON Schema** | OpenAI SDK | 手动定义 | LLM 侧 | ✅ 通用 |
| **MCP** | Claude SDK | 标准化 | 统一 | ✅ 跨平台 |

### 5.2 搜索链路对比

```
Claude Code:
  Query → Anthropic Server → WebSearch → Title+URL → WebFetch(可选) → Answer

Cursor:
  Query → Dynamic Query Building → Private Backend → Context → Answer

Cline + MCP:
  Query → MCP Server Router → Brave/Tavily/Exa → Result Processing → Answer

Semantic Kernel:
  Prompt → ToolCallBehavior.Auto → Plugin [KernelFunction] → Search API → Result → LLM
```

### 5.3 MCP 协议现状（2025-2026）

- **采纳方**：Anthropic、OpenAI、Google、Microsoft 官方支持
- **规模**：97M+ 月度 SDK 下载，1000+ 可用服务器
- **协议**：JSON-RPC 2.0，传输支持 stdio / SSE / HTTP
- **2025 新增**：并行工具调用、长运行工作流、OAuth 支持、资源管理
- **治理**：2025.12 捐赠给 Linux Foundation 下的 AAIF

---

## 六、针对 StarAgent 的建议

### 6.1 当前架构评估

**已有优势**：
- ✅ 使用 `Microsoft.Extensions.AI` 框架
- ✅ 已实现 `ITool` 接口和 `ToolRegistry`
- ✅ Function Calling 循环完整
- ✅ 流式输出支持

**需补充**：
- ❌ 尚无搜索工具
- ⚠️ 搜索结果处理和截断机制
- ⚠️ MCP 协议支持

### 6.2 推荐架构方案

采用 **搜索 + 抓取双工具 + 多后端抽象** 的架构：

```
StarAgent Agent Loop
    │
    ├── WebSearchTool (搜索)
    │       │
    │       ├── ISearchProvider (抽象接口)
    │       │   ├── BraveSearchProvider (首选)
    │       │   ├── TavilySearchProvider (备选)
    │       │   ├── SerperSearchProvider (低成本)
    │       │   └── ... (可扩展)
    │       │
    │       └── SearchResultProcessor
    │           ├── 去重 (URL)
    │           ├── 截断 (Token 预算)
    │           └── 格式化 (JSON/Markdown)
    │
    ├── WebFetchTool (抓取，可选)
    │       │
    │       ├── HttpClient 基础抓取
    │       ├── HTML → Markdown 转换
    │       └── 内容摘要 (可选 LLM 摘要)
    │
    └── ToolRegistry (现有)
```

### 6.3 建议的代码结构

```
StarAgent/
├── src/StarAgent/
│   ├── Tools/
│   │   ├── ToolRegistry.cs          (现有)
│   │   ├── ITool.cs                 (现有)
│   │   └── Search/
│   │       ├── ISearchProvider.cs    (搜索后端抽象)
│   │       ├── BraveSearchProvider.cs
│   │       ├── TavilySearchProvider.cs
│   │       ├── WebSearchTool.cs      (搜索工具)
│   │       ├── WebFetchTool.cs       (网页抓取工具)
│   │       ├── SearchResultProcessor.cs
│   │       └── Models/
│   │           └── SearchModels.cs   (SearchResult 等)
│   └── ...
└── tests/StarAgent.Tests/
    └── Tools/
        └── SearchTests.cs
```

### 6.4 核心接口设计参考

```csharp
// 搜索后端抽象
public interface ISearchProvider
{
    string Name { get; }
    Task<List<SearchResult>> SearchAsync(
        string query,
        SearchOptions? options = null,
        CancellationToken ct = default);
}

// 搜索结果模型
public class SearchResult
{
    public string Title { get; set; }
    public string Snippet { get; set; }
    public string Url { get; set; }
    public int Rank { get; set; }
}

public class SearchOptions
{
    public int MaxResults { get; set; } = 5;
    public List<string>? AllowedDomains { get; set; }
    public List<string>? BlockedDomains { get; set; }
}
```

### 6.5 搜索后端选型建议

| 场景 | 首选 | 理由 |
|------|------|------|
| 日常开发使用 | Brave Search | 速度快、质量高、隐私好 |
| 免费/低成本 | Tavily (免费层) 或 Serper | 慷慨的免费额度 |
| 高精度研究 | Exa | 94.9% 准确率，语义搜索 |
| 企业部署 | Brave 或 You.com | 合规认证、企业支持 |
| 网页深度抓取 | Firecrawl 或 Jina Reader | 专业的网页内容提取 |

### 6.6 实施路线图

| 阶段 | 内容 | 预计周期 |
|------|------|---------|
| **Phase 1** | 基础 WebSearchTool + 单后端（Brave/Tavily） | 1-2 周 |
| **Phase 2** | 多后端支持 + SearchResultProcessor | 1-2 周 |
| **Phase 3** | WebFetchTool（网页内容抓取+HTML→Markdown） | 1-2 周 |
| **Phase 4** | MCP Server 兼容（可选） | 2-3 周 |

### 6.7 关键 NuGet 包参考

```xml
<!-- HTTP 客户端 -->
<PackageReference Include="System.Net.Http.Json" />
<!-- HTML 解析 -->
<PackageReference Include="HtmlAgilityPack" />
<!-- HTML → Markdown -->
<PackageReference Include="ReverseMarkdown" />
<!-- JSON -->
<PackageReference Include="System.Text.Json" />
```

---

## 七、参考资源

### 官方文档
- [Claude API - WebSearch/WebFetch](https://docs.anthropic.com/en/docs/agents-and-tools/tool-use/web-search-tool)
- [Brave Search API](https://brave.com/search/api/)
- [Tavily API](https://docs.tavily.com/)
- [Exa API](https://docs.exa.ai/)
- [Semantic Kernel - Web Search Plugin](https://learn.microsoft.com/en-us/semantic-kernel/concepts/plugins/)
- [Model Context Protocol Spec](https://modelcontextprotocol.io/specification/2025-11-25)
- [Firecrawl Docs](https://docs.firecrawl.dev/)

### 技术分析
- [Inside Claude Code's Web Tools: WebFetch vs WebSearch](https://mikhail.io/2025/10/claude-code-web-tools/)
- [The Brave Search MCP Server — The Best Search Option for Agents](https://dev.to/grove_chatforest/the-brave-search-mcp-server-the-best-search-option-for-agents-59ep)
- [How Exa Search Works](https://docs.exa.ai/reference/how-exa-search-works)

### MCP 生态
- [Cline MCP Marketplace](https://github.com/cline/mcp-marketplace)
- [50+ Best MCP Servers for Claude Code](https://claudefa.st/blog/tools/mcp-extensions/best-addons)
- [MCP 在 2025 年的影响](https://www.thoughtworks.com/en-us/insights/blog/generative-ai/model-context-protocol-mcp-impact-2025)

### 基准测试
- [Firecrawl Web Search API Benchmark 2026](https://docs.firecrawl.dev/)
- [Brave Search vs Competitors Performance Data](https://brave.com/search/api/)
