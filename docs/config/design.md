# StarAgent 配置体系设计文档

> 版本：1.0
> 日期：2026-03-17
> 状态：设计阶段
> 前置文档：[配置管理研究报告](research.md)

---

## 目录

1. [设计原则](#1-设计原则)
2. [配置分层与目录结构](#2-配置分层与目录结构)
3. [配置文件格式](#3-配置文件格式)
4. [配置内容分类](#4-配置内容分类)
5. [配置优先级链](#5-配置优先级链)
6. [合并策略](#6-合并策略)
7. [环境变量规范](#7-环境变量规范)
8. [密钥管理方案](#8-密钥管理方案)
9. [指令系统](#9-指令系统)
10. [记忆系统](#10-记忆系统)
11. [CLI 参数设计](#11-cli-参数设计)
12. [版本控制策略](#12-版本控制策略)
13. [settings.json 结构定义](#13-settingsjson-结构定义)
14. [配置加载完整流程](#14-配置加载完整流程)
15. [核心抽象](#15-核心抽象)
16. [实现优先级](#16-实现优先级)

---

## 1. 设计原则

### 1.1 三层职责分离

配置体系严格划分为三类内容，各自有独立的存储、加载和消费方式：

| 层 | 职责 | 格式 | 消费者 |
|----|------|------|--------|
| **结构化配置** | 告诉工具怎么运行 | JSON | 程序代码 |
| **Markdown 指令** | 告诉 AI 怎么做事 | Markdown | LLM System Prompt |
| **密钥/凭证** | 谁有权限访问什么 | 环境变量 / credentials.json | 程序代码（敏感） |

```
┌──────────────────────────────────────────────────────┐
│  结构化配置 (settings.json)                           │
│  → 模型、MaxTokens、工具开关、UI 偏好                  │
│  → 程序直接反序列化为 Options 类                       │
├──────────────────────────────────────────────────────┤
│  Markdown 指令 (AGENTS.md)                            │
│  → 系统提示词、编码规范、项目上下文                     │
│  → 拼接后注入 LLM 的 system prompt                    │
├──────────────────────────────────────────────────────┤
│  密钥/凭证 (credentials.json + 环境变量)               │
│  → API Key、Token                                     │
│  → 永不版本控制，通过 env_key 间接引用                  │
└──────────────────────────────────────────────────────┘
```

### 1.2 约定优于配置

- 零配置即可启动：只需设置 `ANTHROPIC_API_KEY` 环境变量
- 所有配置项均有合理默认值
- 目录结构遵循行业约定（`~/.staragent/` 全局、`.staragent/` 项目级）

### 1.3 渐进式发现

用户按需逐步配置，不需要一次性理解所有选项：

```
Level 0 — 环境变量设 API Key → 即可运行
Level 1 — 项目根创建 AGENTS.md → 定制 AI 行为
Level 2 — 创建 .staragent/settings.json → 精细调整工具配置
Level 3 — 全局 ~/.staragent/ 配置 → 跨项目统一偏好
```

### 1.4 安全默认

- 密钥永远不直接存储在配置文件中，使用 `env_key` 引用模式
- `credentials.json` 默认在 `.gitignore` 中
- 敏感操作（如推送代码）默认需要确认

---

## 2. 配置分层与目录结构

### 2.1 三层目录体系

```
~/.staragent/                         # 全局层 — 用户个人偏好
├── settings.json                     # 全局结构化配置
├── credentials.json                  # 全局密钥（env_key 引用）
├── AGENTS.md                         # 全局 AI 指令
├── projects/                         # 按项目隔离的数据
│   └── <project-hash>/
│       └── memory/
│           ├── MEMORY.md             # 项目自动记忆（AI 写入）
│           └── <topic>.md            # 主题记忆文件
└── logs/                             # 日志目录
    └── staragent-.log

<project>/                            # 项目层 — 团队共享，版本控制
├── AGENTS.md                         # 项目 AI 指令（行业标准位置）
├── .staragent/
│   ├── settings.json                 # 项目结构化配置
│   ├── settings.local.json           # 本地覆盖层 — 个人，不提交
│   └── credentials.json              # 项目密钥（不提交）
└── packages/                         # (Monorepo) 子目录可放各自 AGENTS.md
    └── <sub-package>/
        └── AGENTS.md                 # 子包级 AI 指令
```

### 2.2 目录命名决策

| 决策 | 选择 | 理由 |
|------|------|------|
| 项目目录名 | `.staragent/` | 不抢占 `.agents/` 行业标准命名空间，与 `~/.staragent/` 呼应 |
| 全局目录 | `~/.staragent/` | 跨平台通用的用户主目录约定（`~` 在 Windows 上展开为 `%USERPROFILE%`） |
| 指令文件名 | `AGENTS.md` | 遵循行业标准（AAIF 规范），跨工具通用 |
| 记忆文件位置 | `~/.staragent/` 下 | AI 自动写入内容不应进入版本控制 |

### 2.3 project-hash 生成规则

项目哈希用于在全局目录中隔离不同项目的记忆数据：

```
project-hash = SHA256(规范化的项目根绝对路径)[0..16]
```

- Windows 路径统一转为小写后计算，避免大小写敏感问题
- 取前 16 个十六进制字符（64 bit），冲突概率可忽略

---

## 3. 配置文件格式

### 3.1 结构化配置：JSON

**选择理由**：

| 考量 | JSON | TOML | YAML |
|------|------|------|------|
| .NET 原生支持 | ✅ `Microsoft.Extensions.Configuration.Json` | ❌ 需第三方库 | ❌ 需第三方库 |
| 零新依赖 | ✅ 已有 | ❌ 新增 | ❌ 新增 |
| 与 .NET 生态一致 | ✅ 原生支持 | ❌ 格式切换 | ❌ 格式切换 |
| IDE 支持 | ✅ 全面 | ⚠️ 一般 | ⚠️ 一般 |
| 人类可读性 | ⚠️ 无注释 | ✅ 支持注释 | ✅ 支持注释 |

**妥协方案**：JSON 不支持注释的问题通过以下方式缓解：
- `settings.json` 使用 `System.Text.Json` 的 `ReadCommentHandling = JsonCommentHandling.Skip` 选项，允许 `//` 和 `/* */` 注释
- 提供 `--show-config` 命令输出配置解释

### 3.2 指令文件：Markdown

- AGENTS.md 采用标准 Markdown，无强制 Schema
- 纯文本，跨工具通用，任何 Agent 都能解析
- 遵循 AAIF 推荐的章节结构（Build & Test、Code Style、Architecture 等）

---

## 4. 配置内容分类

以下表格明确每项配置的归属层和存储位置：

### 4.1 结构化配置（settings.json）

| 配置项 | 所属层 | 说明 |
|--------|--------|------|
| `llm.provider` | 全局/项目 | LLM 提供商（Anthropic） |
| `llm.model` | 全局/项目 | 模型名称 |
| `llm.baseUrl` | 全局/项目 | 自定义 API 端点 |
| `llm.maxTokens` | 全局/项目 | 最大输出 Token 数 |
| `agent.maxIterations` | 全局/项目 | 工具调用循环上限 |
| `tools.powershell.executablePath` | 全局/本地 | PowerShell 路径覆盖 |
| `tools.felo.baseUrl` | 全局/项目 | Felo API 端点 |
| `tools.felo.timeoutSeconds` | 全局/项目 | Felo 请求超时 |
| `logging.logLevel.default` | 全局/本地 | 日志级别 |

### 4.2 Markdown 指令（AGENTS.md）

| 内容 | 所属层 | 说明 |
|------|--------|------|
| 系统提示词 | 全局/项目 | Agent 的基础人设和行为规则 |
| 编码规范 | 项目 | 代码风格、命名约定 |
| 项目架构说明 | 项目 | 目录结构、模块关系 |
| 构建/测试命令 | 项目 | 如何编译、运行测试 |
| PR/Commit 规范 | 项目 | 提交消息格式、PR 要求 |

### 4.3 密钥/凭证（credentials.json + 环境变量）

| 配置项 | 存储方式 | 说明 |
|--------|---------|------|
| Anthropic API Key | `env_key` → `ANTHROPIC_API_KEY` | 主 LLM 密钥 |
| Felo API Key | `env_key` → `FELO_API_KEY` | Web 搜索工具密钥 |
| 未来扩展的密钥 | `env_key` → 对应环境变量名 | 统一模式 |

---

## 5. 配置优先级链

从高到低，高优先级覆盖低优先级：

```
CLI 参数 (--model claude-opus-4-6)
  ↓
环境变量 (STARAGENT_LLM__MODEL)
  ↓
本地覆盖 (.staragent/settings.local.json)
  ↓
项目配置 (.staragent/settings.json)
  ↓
全局配置 (~/.staragent/settings.json)
  ↓
内置默认值 (Options 类的属性默认值)
```

### 优先级规则

1. **CLI 参数**永远最高 — 用于临时调试和一次性覆盖，不持久化
2. **环境变量**次之 — 适合 CI/CD 和容器场景
3. **本地覆盖**优于项目配置 — 个人偏好不影响团队
4. **项目配置**优于全局配置 — 项目特定需求优先
5. **内置默认值**作为兜底 — Options 类属性的默认值

### 指令系统的优先级

AGENTS.md 指令采用**拼接而非覆盖**的策略（详见[第 9 节](#9-指令系统)）：

```
全局 AGENTS.md + 项目 AGENTS.md + 子目录 AGENTS.md
     ↓                 ↓                  ↓
  拼接为完整的 System Prompt（全局在前，项目在后，子目录最后）
```

---

## 6. 合并策略

当多层配置存在同名键时，按以下规则合并：

### 6.1 标量值：直接覆盖

```json
// 全局 settings.json
{ "llm": { "model": "claude-sonnet-4-6" } }

// 项目 settings.json
{ "llm": { "model": "claude-haiku-4-5" } }

// 结果：项目覆盖全局
{ "llm": { "model": "claude-haiku-4-5" } }
```

### 6.2 对象：同键覆盖，异键合并

```json
// 全局 settings.json
{ "llm": { "model": "claude-sonnet-4-6", "maxTokens": 8192 } }

// 项目 settings.json
{ "llm": { "model": "claude-haiku-4-5" } }

// 结果：model 被覆盖，maxTokens 从全局继承
{ "llm": { "model": "claude-haiku-4-5", "maxTokens": 8192 } }
```

### 6.3 数组：整体替换

```json
// 全局 settings.json
{ "tools": { "enabled": ["powershell", "readFile", "writeFile"] } }

// 项目 settings.json
{ "tools": { "enabled": ["powershell", "readFile"] } }

// 结果：项目的数组替换全局的数组
{ "tools": { "enabled": ["powershell", "readFile"] } }
```

> **设计理由**：数组的"智能合并"（如去重 union）语义不清且难以调试。整体替换虽然要求用户在高优先级层重复完整数组，但行为可预测，与 `Microsoft.Extensions.Configuration` 的默认行为一致。

---

## 7. 环境变量规范

### 7.1 前缀与层级分隔

所有 StarAgent 自有配置的环境变量使用 `STARAGENT_` 前缀，层级用双下划线 `__` 分隔：

```
STARAGENT_LLM__MODEL=claude-opus-4-6
STARAGENT_LLM__MAXTOKENS=16384
STARAGENT_AGENT__MAXITERATIONS=100
STARAGENT_TOOLS__POWERSHELL__EXECUTABLEPATH=C:\pwsh\pwsh.exe
```

### 7.2 密钥使用行业标准名

密钥类环境变量**不加** `STARAGENT_` 前缀，直接使用行业通用名称：

| 环境变量 | 用途 | 理由 |
|----------|------|------|
| `ANTHROPIC_API_KEY` | Anthropic API 密钥 | Anthropic SDK 标准名，跨工具通用 |
| `FELO_API_KEY` | Felo API 密钥 | Felo 平台标准名 |
| `OPENAI_API_KEY` | OpenAI API 密钥（未来） | OpenAI SDK 标准名 |

> **设计理由**：密钥使用行业标准名，一次设置多工具共享。配置使用 `STARAGENT_` 前缀，避免命名冲突。

### 7.3 映射规则

环境变量名到配置路径的映射：

```
STARAGENT_<SECTION>__<KEY> → { "<section>": { "<key>": "value" } }
```

- 前缀 `STARAGENT_` 剥离后，`__` 分隔的每段对应 JSON 的一层嵌套
- 大小写不敏感（`Microsoft.Extensions.Configuration` 默认行为）

---

## 8. 密钥管理方案

### 8.1 credentials.json 结构

```json
{
  "anthropic": {
    "env_key": "ANTHROPIC_API_KEY"
  },
  "felo": {
    "env_key": "FELO_API_KEY"
  }
}
```

**核心规则**：`credentials.json` 只存储环境变量**名称**（`env_key`），从不存储密钥**值**。

### 8.2 密钥发现流程

```
1. 检查 credentials.json 中的 env_key 指定的环境变量
   └─ 找到 → 使用该值
   └─ 未找到 ↓

2. 检查行业标准环境变量名（ANTHROPIC_API_KEY 等）
   └─ 找到 → 使用该值
   └─ 未找到 ↓

3. 报错并给出配置指引
```

### 8.3 credentials.json 搜索顺序

```
.staragent/credentials.json           # 项目级（项目专属密钥）
  ↓
~/.staragent/credentials.json         # 全局级（个人默认密钥）
```

项目级优先于全局级，允许不同项目使用不同的 API Key。

### 8.4 安全规则

- `credentials.json` 必须在 `.gitignore` 中
- 程序启动时检测到 `credentials.json` 不在 `.gitignore` 中应输出警告

---

## 9. 指令系统

### 9.1 AGENTS.md 发现机制

StarAgent 在启动时自动发现并加载 AGENTS.md 文件：

```
发现顺序（全部加载，不是只取最近的）：

1. ~/.staragent/AGENTS.md       # 全局指令
2. <project-root>/AGENTS.md            # 项目根指令
3. <cwd>/AGENTS.md                     # 当前工作目录指令（如果 cwd ≠ project-root）
```

**项目根检测**：向上遍历目录，寻找 `.git/` 或 `.staragent/` 目录所在位置。

### 9.2 System Prompt 组装

所有发现的指令按以下顺序拼接为 LLM 的 System Prompt：

```
┌─────────────────────────────────────┐
│  [内置基础提示词]                     │  ← AgentOptions.SystemPrompt 默认值
│  ─────────────────────────────      │
│  [全局 AGENTS.md 内容]               │  ← ~/.staragent/AGENTS.md
│  ─────────────────────────────      │
│  [项目 AGENTS.md 内容]               │  ← <project>/AGENTS.md
│  ─────────────────────────────      │
│  [子目录 AGENTS.md 内容]             │  ← <cwd>/AGENTS.md（如果不同于项目根）
└─────────────────────────────────────┘
```

### 9.3 拼接合并规则

- **指令采用拼接，不采用覆盖**：所有层级的 AGENTS.md 内容全部拼接进 System Prompt
- **分隔符**：各层级内容之间用 `---` 分隔，并标注来源（`[Global Instructions]`、`[Project Instructions]` 等）
- **顺序语义**：LLM 通常更重视靠后的指令，因此项目级指令排在全局之后，可以"补充"或"修正"全局行为
- **Token 预算**：如果总长度超过可配置的 `agent.maxInstructionTokens`（默认 4000），截断最早的全局指令并输出警告

### 9.4 与 CLAUDE.md 的共存

StarAgent 将 AGENTS.md 作为一等公民，但也兼容 CLAUDE.md 作为 fallback：

```
优先级：AGENTS.md > CLAUDE.md

若项目根同时存在 AGENTS.md 和 CLAUDE.md，只加载 AGENTS.md。
若只有 CLAUDE.md，则将其作为 AGENTS.md 等价物加载。
```

---

## 10. 记忆系统

### 10.1 MEMORY.md 位置

```
~/.staragent/projects\<project-hash>\memory\MEMORY.md
```

- 每个项目一个隔离的记忆目录
- 不进入版本控制（位于 `~/.staragent` 下）
- AI 可自动读写

### 10.2 读写规则

| 操作 | 规则 |
|------|------|
| **读取** | 每次会话启动时自动加载 MEMORY.md 前 200 行到上下文 |
| **写入** | AI 通过工具调用写入，按主题语义组织，避免时间线流水账 |
| **截断** | 超过 200 行的部分不自动加载，AI 可按需读取完整文件 |
| **主题拆分** | 详细内容写入同目录下的 `<topic>.md`，MEMORY.md 只存索引和概要 |

### 10.3 记忆内容规范

**应该记住的**：
- 用户偏好（工作流、工具选择、沟通风格）
- 经多次确认的稳定模式和约定
- 关键架构决策和重要文件路径
- 反复出现的问题的解决方案

**不应该记住的**：
- 会话临时状态（当前任务、进行中的工作）
- 未验证的推测性结论
- 与 AGENTS.md 重复的信息

---

## 11. CLI 参数设计

### 11.1 命名规范

- 使用 **kebab-case**：`--max-tokens`、`--log-level`
- 短选项用单字母：`-m`（model）、`-v`（verbose）

### 11.2 核心参数

| 参数 | 短选项 | 说明 | 示例 |
|------|--------|------|------|
| `--model` | `-m` | 临时指定模型 | `--model claude-opus-4-6` |
| `--max-tokens` | | 临时指定最大 Token | `--max-tokens 16384` |
| `--max-iterations` | | 临时指定循环上限 | `--max-iterations 100` |
| `--system-prompt` | | 临时覆盖系统提示 | `--system-prompt "..."` |
| `--show-config` | | 输出最终生效配置及来源 | `--show-config` |
| `--verbose` | `-v` | 启用详细日志输出 | `-v` |
| `--no-memory` | | 禁用记忆系统 | `--no-memory` |
| `--no-agents-md` | | 禁用 AGENTS.md 加载 | `--no-agents-md` |

### 11.3 设计规则

- **临时不持久化**：CLI 参数只影响当前运行，不写入任何配置文件
- **`--show-config` 诊断**：输出每项配置的最终值及其来源（哪个文件 / 环境变量 / 默认值），帮助排查配置冲突

`--show-config` 输出示例：

```
StarAgent Configuration
========================
llm.provider       = Anthropic                [default]
llm.model          = claude-opus-4-6          [--model CLI]
llm.baseUrl        = https://cc2.069809.xyz   [~/.staragent/settings.json]
llm.maxTokens      = 8192                     [.staragent/settings.json]
llm.apiKey          = sk-****...5571           [env:ANTHROPIC_API_KEY]
agent.maxIterations = 50                       [default]
```

---

## 12. 版本控制策略

### 12.1 应版本控制的文件

| 文件 | 理由 |
|------|------|
| `AGENTS.md` | 团队共享的 AI 指令 |
| `.staragent/settings.json` | 团队共享的项目配置 |

### 12.2 应加入 .gitignore 的文件

| 文件 | 理由 |
|------|------|
| `.staragent/settings.local.json` | 个人覆盖，不应影响团队 |
| `.staragent/credentials.json` | 包含密钥引用，安全敏感 |

### 12.3 推荐 .gitignore 条目

```gitignore
# StarAgent - 本地配置
.staragent/settings.local.json
.staragent/credentials.json
```

### 12.4 全局目录

`~/.staragent/` 下的所有文件天然不在项目仓库中，无需 gitignore。

---

## 13. settings.json 结构定义

### 13.1 全局 settings.json

路径：`~/.staragent/settings.json`

```json
{
  "llm": {
    "provider": "Anthropic",
    "model": "claude-sonnet-4-6",
    "baseUrl": "",
    "maxTokens": 8192
  },
  "agent": {
    "maxIterations": 50,
    "maxInstructionTokens": 4000
  },
  "tools": {
    "powershell": {
      "executablePath": ""
    },
    "felo": {
      "baseUrl": "https://openapi.felo.ai",
      "timeoutSeconds": 30,
      "maxResponseLength": 100000
    }
  },
  "logging": {
    "logLevel": {
      "default": "Debug"
    }
  }
}
```

### 13.2 项目 settings.json

路径：`<project>/.staragent/settings.json`

```json
{
  "llm": {
    "model": "claude-haiku-4-5",
    "maxTokens": 4096
  },
  "agent": {
    "maxIterations": 30
  }
}
```

> 只包含需要覆盖的键，其余从全局或默认值继承。

### 13.3 本地覆盖 settings.local.json

路径：`<project>/.staragent/settings.local.json`

```json
{
  "llm": {
    "baseUrl": "http://localhost:8080"
  },
  "logging": {
    "logLevel": {
      "default": "Verbose"
    }
  }
}
```

> 个人调试用，不提交到版本控制。

### 13.4 键名规范

- settings.json 使用 **camelCase** 键名（`maxTokens`、`baseUrl`）
- 与 C# Options 属性名一致（`MaxTokens` → `maxTokens`），`Microsoft.Extensions.Configuration` 默认大小写不敏感

---

## 14. 配置加载完整流程

Program.cs 启动时的配置加载 5 步流程：

```
┌─────────────────────────────────────────────────────────┐
│  Step 1: 注册配置源（按优先级从低到高）                     │
│                                                          │
│  ConfigurationBuilder                                    │
│    .AddJsonFile(global settings.json)       // 全局       │
│    .AddJsonFile(project settings.json)      // 项目       │
│    .AddJsonFile(project settings.local.json)// 本地覆盖   │
│    .AddEnvironmentVariables("STARAGENT_")   // 环境变量   │
│    .AddCommandLine(args)                    // CLI 参数   │
├─────────────────────────────────────────────────────────┤
│  Step 2: 加载密钥                                        │
│                                                          │
│  CredentialProvider                                      │
│    .LoadFrom(project credentials.json)                   │
│    .LoadFrom(global credentials.json)                    │
│    .ResolveEnvKeys()       // env_key → 实际值            │
├─────────────────────────────────────────────────────────┤
│  Step 3: 绑定 Options 类 + 注入密钥                       │
│                                                          │
│  config → LlmOptions, AgentOptions, FeloOptions          │
│  密钥注入 → llmOptions.ApiKey, feloOptions.ApiKey         │
├─────────────────────────────────────────────────────────┤
│  Step 4: 发现并加载 AGENTS.md + 记忆                      │
│                                                          │
│  InstructionLoader                                       │
│    .Discover(global, project-root, cwd)                  │
│    .Assemble() → 完整 System Prompt                      │
│  MemoryManager                                           │
│    .LoadMemory(project-hash)                             │
│    → MEMORY.md 前 200 行加入上下文                        │
├─────────────────────────────────────────────────────────┤
│  Step 5: 初始化 Agent Loop                               │
│                                                          │
│  AgentLoop(llmClient, toolRegistry, options,             │
│            systemPrompt, memory, ...)                    │
└─────────────────────────────────────────────────────────┘
```

---

## 15. 核心抽象

### 15.1 ConfigurationPipeline

负责按优先级链构建 `IConfiguration`：

```csharp
public class ConfigurationPipeline
{
    // 检测项目根目录（寻找 .git/ 或 .staragent/）
    public string DetectProjectRoot(string cwd);

    // 构建完整的 IConfiguration（按优先级注册所有源）
    public IConfiguration Build(string[] args);

    // 将合并后的配置绑定到 Options 类
    public T Resolve<T>() where T : class, new();
}
```

### 15.2 CredentialProvider

负责密钥发现和解析：

```csharp
public class CredentialProvider
{
    // 从 credentials.json 加载 env_key 映射
    public void LoadFrom(string credentialsPath);

    // 将 env_key 解析为实际环境变量值
    public string? ResolveApiKey(string providerName);
}
```

### 15.3 InstructionLoader

负责 AGENTS.md 发现和 System Prompt 组装：

```csharp
public class InstructionLoader
{
    // 发现所有层级的 AGENTS.md（全局 → 项目 → 子目录）
    public IReadOnlyList<InstructionSource> Discover(
        string globalDir, string projectRoot, string cwd);

    // 拼接为完整的 System Prompt
    public string Assemble(
        string basePrompt,
        IReadOnlyList<InstructionSource> sources,
        int maxTokens = 4000);
}

public record InstructionSource(string FilePath, string Content, InstructionLevel Level);

public enum InstructionLevel { Global, Project, SubDirectory }
```

### 15.4 MemoryManager

负责记忆文件的读写管理：

```csharp
public class MemoryManager
{
    // 计算项目哈希
    public string ComputeProjectHash(string projectRoot);

    // 获取记忆目录路径
    public string GetMemoryDirectory(string projectHash);

    // 加载 MEMORY.md（前 maxLines 行）
    public string? LoadMemory(string projectHash, int maxLines = 200);

    // 写入记忆
    public Task SaveMemoryAsync(string projectHash, string content);
}
```

### 15.5 类关系概览

```
Program.cs
  │
  ├── ConfigurationPipeline
  │     ├── IConfiguration (Microsoft.Extensions.Configuration)
  │     └── Options 类绑定
  │
  ├── CredentialProvider
  │     └── credentials.json + 环境变量
  │
  ├── InstructionLoader
  │     └── AGENTS.md 发现 + System Prompt 组装
  │
  ├── MemoryManager
  │     └── MEMORY.md 读写
  │
  └── AgentLoop
        ├── LlmClient
        ├── ToolRegistry
        └── SystemPrompt (= 基础提示 + 指令 + 记忆)
```

---

## 16. 实现优先级

### Phase 1 — 配置分层基础（最高优先级）

**目标**：建立分层配置加载管道。

**任务**：
1. 实现 `ConfigurationPipeline` — 项目根检测 + 多源 `IConfiguration` 构建
2. 创建 `~/.staragent/settings.json` 和 `.staragent/settings.json` 加载
3. 支持 `settings.local.json` 本地覆盖
4. 环境变量 `STARAGENT_` 前缀支持
5. `--show-config` 诊断输出

**验收标准**：
- 配置从多层正确合并
- `--show-config` 能显示每项配置的来源

### Phase 2 — 密钥隔离

**目标**：实现安全的 `env_key` 密钥管理模式。

**任务**：
1. 实现 `CredentialProvider` — `credentials.json` 加载和 `env_key` 解析
2. 密钥发现流程（credentials.json → 行业标准环境变量 → 报错）
3. `credentials.json` 不在 `.gitignore` 中时输出安全警告

**验收标准**：
- 通过 `credentials.json` + `env_key` 成功加载 API Key
- 直接设置环境变量（如 `ANTHROPIC_API_KEY`）也能正常工作
- 安全警告正常触发

### Phase 3 — 指令系统

**目标**：实现 AGENTS.md 发现机制和 System Prompt 自动组装。

**任务**：
1. 实现 `InstructionLoader` — AGENTS.md 发现（全局 / 项目 / 子目录）
2. System Prompt 组装（拼接 + 分隔 + 来源标注）
3. AGENTS.md / CLAUDE.md fallback 逻辑
4. Token 预算控制和截断策略
5. `--no-agents-md` 开关支持

**验收标准**：
- 自动发现并加载多层级 AGENTS.md
- System Prompt 正确拼接且标注来源
- 超长指令正确截断并输出警告

### Phase 4 — 记忆系统

**目标**：实现跨会话的 MEMORY.md 自动记忆。

**任务**：
1. 实现 `MemoryManager` — 项目哈希计算 + 记忆目录管理
2. 会话启动时自动加载 MEMORY.md 前 200 行
3. 提供记忆读写工具（`ReadMemoryTool` / `WriteMemoryTool`）
4. `--no-memory` 开关支持

**验收标准**：
- 记忆文件按项目隔离存储在 `~/.staragent/` 下
- 前 200 行自动加载到会话上下文
- AI 可通过工具读写记忆

---

## 附录 A：配置发现示意图

```
用户运行: staragent --model claude-opus-4-6

程序启动
  │
  ├─ 检测 CWD: C:\Projects\MyApp
  ├─ 检测项目根: C:\Projects\MyApp  (找到 .git/)
  ├─ 计算项目哈希: a1b2c3d4e5f67890
  │
  ├─ 加载配置源（低 → 高优先级）:
  │   ① ~/.staragent/settings.json               → llm.baseUrl = "https://..."
  │   ② .staragent/settings.json                 → llm.maxTokens = 4096
  │   ③ .staragent/settings.local.json           → (不存在，跳过)
  │   ④ STARAGENT_LLM__MODEL 环境变量            → (未设置，跳过)
  │   ⑤ --model CLI 参数                         → llm.model = "claude-opus-4-6"  ✓ 最终生效
  │
  ├─ 加载密钥:
  │   ① .staragent/credentials.json              → anthropic.env_key = "ANTHROPIC_API_KEY"
  │   ② 解析 ANTHROPIC_API_KEY 环境变量           → sk-****
  │
  ├─ 加载指令:
  │   ① ~/.staragent/AGENTS.md                   → [Global Instructions]
  │   ② C:\Projects\MyApp\AGENTS.md              → [Project Instructions]
  │
  ├─ 加载记忆:
  │   ① ~/.staragent/projects/a1b2c3d4e5f67890/memory/MEMORY.md → 前 200 行
  │
  └─ 启动 Agent Loop
```

## 附录 B：与竞品对比

| 特性 | StarAgent (本设计) | Claude Code | Codex CLI | Aider |
|------|-------------------|-------------|-----------|-------|
| 配置格式 | JSON | JSON | TOML | YAML |
| 指令格式 | AGENTS.md | CLAUDE.md | AGENTS.md | .aider-prompts/ |
| 分层 | 全局/项目/本地 | 全局/项目/本地 | 全局/项目 | 全局/项目 |
| 密钥隔离 | env_key | env 对象 | env_key | .env |
| 记忆系统 | MEMORY.md | MEMORY.md | — | — |
| 本地覆盖 | settings.local.json | settings.local.json | — | — |
| 配置诊断 | --show-config | — | — | — |
