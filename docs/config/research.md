# Agent Terminal 配置管理研究报告

> 研究日期：2026-03-17
> 目标：调研主流 Agent Terminal 的配置管理方案，梳理行业共性模式和最佳实践

## 一、研究背景

业界成熟的 Agent Terminal（Claude Code、Codex CLI、Aider 等）普遍采用 **分层配置 + 指令文件** 的模式。2025 年下半年起，以 AGENTS.md 为代表的跨工具统一标准开始兴起，并由 Linux Foundation 下的 Agentic AI Foundation (AAIF) 正式治理。本报告系统梳理各工具的配置方案，提炼共性模式和新兴标准。

---

## 二、各工具配置体系详解

### 2.1 Claude Code

**配置格式**：JSON + Markdown

#### 目录结构

```
~/.claude/                           # 全局用户目录
├── settings.json                    # 全局用户设置（权限、环境变量、hooks）
├── CLAUDE.md                        # 全局用户指令（所有项目生效）
├── rules/                           # 全局规则文件（支持 glob 路径匹配）
├── projects/<project-hash>/         # 按项目哈希隔离
│   ├── memory/
│   │   ├── MEMORY.md               # 自动记忆（前 200 行自动加载）
│   │   └── <topic>.md              # 主题记忆文件
│   └── sessions/                    # 会话历史
└── ...

<project>/                           # 项目目录
├── CLAUDE.md                        # 项目指令（版本控制，团队共享）
├── .claude/
│   ├── settings.json                # 项目设置（版本控制）
│   ├── settings.local.json          # 个人覆盖（gitignore）
│   └── rules/                       # 项目规则
└── .mcp.json                        # 项目 MCP 服务器配置
```

#### 配置优先级（高 → 低）

1. **Managed scope** — 企业服务器下发策略
2. **CLI flags** — 命令行参数
3. **Local scope** — `.claude/settings.local.json`
4. **Project scope** — `.claude/settings.json`
5. **User scope** — `~/.claude/settings.json`
6. **Built-in defaults** — 内置默认值

**关键规则**：任何层级的 `deny` 规则无法被低优先级的 `allow` 覆盖。

#### settings.json 结构示例

```json
{
  "env": {
    "ANTHROPIC_MODEL": "claude-sonnet-4-6"
  },
  "permissions": {
    "allow": ["Bash(npm run *)", "Read", "Edit"],
    "deny": ["Bash(curl *)", "Read(./.env)"]
  },
  "hooks": {
    "PreToolUse": "echo 'Tool about to run'",
    "PostToolUse": "echo 'Tool completed'"
  }
}
```

#### 核心设计特点

- **指令与配置分离**：CLAUDE.md（Markdown 指令）与 settings.json（结构化配置）各司其职
- **自动记忆系统**：MEMORY.md 由 AI 自动写入，跨会话持久化学习成果
- **细粒度权限**：支持工具级别 + 参数级别的 allow/deny/ask 控制
- **Hooks 系统**：支持 PreToolUse / PostToolUse / Notification / Stop 等生命周期钩子

---

### 2.2 OpenAI Codex CLI

**配置格式**：TOML + Markdown

#### 目录结构

```
~/.codex/                            # 全局用户目录
├── config.toml                      # 全局配置（模型、提供商、审批策略）
├── auth.json                        # 认证信息（勿提交）
├── AGENTS.md                        # 全局 AI 指令
├── AGENTS.override.md               # 全局指令覆盖（最高优先级）
├── sessions/                        # 会话日志（JSONL 格式）
└── rules/                           # 执行策略规则

<project>/                           # 项目目录
└── .codex/
    ├── config.toml                  # 项目配置覆盖
    ├── AGENTS.md                    # 项目 AI 指令
    └── AGENTS.override.md           # 项目指令覆盖
```

#### 配置优先级（高 → 低）

1. **命令行覆盖** — `-c key=value`
2. **项目配置（最近目录）** — `.codex/config.toml`
3. **项目配置（祖先目录）** — 向上遍历到项目根
4. **用户级配置** — `~/.codex/config.toml`
5. **内置默认值**

#### config.toml 结构示例

```toml
model = "gpt-5-codex"
model_provider = "openai"
approval_policy = "on-request"       # on-request | never | untrusted
sandbox_mode = "workspace-write"     # read-only | workspace-write | danger-full-access

[model_providers.openai]
name = "OpenAI"
base_url = "https://api.openai.com/v1"
wire_api = "responses"
env_key = "OPENAI_API_KEY"           # 指向环境变量名，不直接存密钥

[mcp_servers.context7]
command = "/path/to/server"
args = ["--port", "3000"]
env = { VAR_NAME = "value" }
```

#### 核心设计特点

- **TOML 格式**：比 JSON 更适合人类编辑，支持注释和多行字符串
- **安全的密钥管理**：`env_key` 指向环境变量名而非直接存储密钥
- **沙箱模式**：三级沙箱（只读 / 工作区写入 / 完全访问）
- **AGENTS.md 发现机制**：支持目录向上遍历 + 回退文件名配置
- **项目信任**：项目级 config.toml 仅在项目被信任时加载

---

### 2.3 Aider

**配置格式**：YAML + .env + JSON

#### 配置文件体系

```
~/                                   # 用户主目录
├── .aider.conf.yml                  # 全局 YAML 配置
├── .aider.model.settings.yml        # 全局模型高级配置
├── .aider.model.metadata.json       # 全局模型元数据
└── .env                             # 全局环境变量

<project>/                           # 项目目录（Git 根）
├── .aider.conf.yml                  # 项目 YAML 配置（覆盖全局）
├── .aider.model.settings.yml        # 项目模型配置
├── .aider.model.metadata.json       # 项目模型元数据
├── .aiderignore                     # 文件忽略规则
├── .aider-prompts/                  # 自定义指令 Markdown 文件
└── .env                             # 项目环境变量
```

**注意**：Aider 不使用集中的 `.aider/` 目录，而是在各层级放置独立的点文件。

#### 配置优先级（高 → 低）

1. **命令行参数** — `--model`, `--api-key` 等
2. **Shell 环境变量** — `AIDER_MODEL`, `AIDER_DARK_MODE` 等
3. **.env 文件** — CWD → Git 根 → Home
4. **.aider.conf.yml** — CWD → Git 根 → Home
5. **内置默认值**

#### .aider.conf.yml 示例

```yaml
model: claude-3-5-sonnet-20241022
dark-mode: true
auto-commits: true
read:
  - CONVENTIONS.md
  - docs/README.md
```

#### 核心设计特点

- **统一前缀环境变量**：任何配置项都可通过 `AIDER_<OPTION>` 环境变量设置
- **三种配置源统一**：YAML、.env、环境变量、CLI 参数，四者等价可互换
- **分离关注点**：运行时配置（YAML）、密钥（.env）、模型参数（model.settings.yml）、模型元数据（JSON）各自独立
- **Git 仓库感知**：自动以 Git 根作为配置搜索边界

---

### 2.4 Cursor IDE

**配置格式**：MDC (Markdown Component) + YAML frontmatter

#### 目录结构

```
<project>/
└── .cursor/
    └── rules/
        ├── api-rules.mdc            # 带 frontmatter 的规则
        ├── testing.md               # 简单 Markdown 规则
        └── ...
```

#### 规则优先级（高 → 低）

1. **Team Rules** — 通过 Cursor Dashboard 管理（Team/Enterprise 计划）
2. **Project Rules** — `.cursor/rules/`（版本控制）
3. **User Rules** — Cursor Settings → Rules
4. **Legacy** — `.cursorrules`（已弃用）

#### .mdc 规则文件示例

```markdown
---
description: API 开发规范
globs:
  - "src/api/**/*.ts"
alwaysApply: false
---

# API 开发规则

- 所有端点必须包含输入验证
- 使用标准错误响应格式
```

#### 核心设计特点

- **路径感知规则**：通过 `globs` 字段实现按文件路径匹配加载规则
- **规则作用域控制**：`alwaysApply` 控制是否在所有上下文中生效
- **团队级别管理**：支持通过 Dashboard 集中下发团队规则

---

### 2.5 GitHub Copilot CLI

**配置格式**：JSON

#### 目录结构

```
~/.copilot/                          # 全局配置
├── config.json                      # 全局设置
└── mcp-config.json                  # 全局 MCP 配置

<project>/
└── .github/
    └── copilot/
        ├── settings.json            # 仓库级配置
        └── settings.local.json      # 个人覆盖（gitignore）
    └── hooks/
        └── *.json                   # Hook 配置
```

#### 核心设计特点

- **工具级权限控制**：`--allow-tool='shell'`、`--deny-tool='shell(rm)'`
- **Hook 系统**：支持 preToolUse 等生命周期钩子
- **Trusted Directories**：在 config.json 中管理受信任目录列表

---

### 2.6 Continue.dev

**配置格式**：YAML（推荐）/ JSON（遗留）/ TypeScript（高级）

#### 目录结构

```
~/.continue/                         # 全局配置
├── config.yaml                      # 主配置（推荐）
├── config.json                      # 遗留格式
├── config.ts                        # 编程式配置
└── .env                             # 密钥文件

<project>/
├── .continuerc.json                 # 工作区覆盖
└── .continue/
    └── .env                         # 工作区密钥
```

#### 核心设计特点

- **Secrets 引用语法**：`${{ secrets.OPENAI_API_KEY }}`，从 .env 文件加载
- **工作区合并策略**：`.continuerc.json` 支持 `mergeBehavior: "merge" | "overwrite"`
- **热重载**：保存配置文件后自动刷新生效

---

### 2.7 Amazon Q Developer CLI

**配置格式**：JSON

#### 目录结构

```
~/.aws/amazonq/                      # 全局配置
├── mcp.json                         # 全局 MCP 配置
└── ...

<project>/
└── .amazonq/
    ├── mcp.json                     # 工作区 MCP 配置
    └── cli-todo-lists/              # TODO 列表
```

#### 核心设计特点

- **CLI 命令管理**：`q settings list`, `q settings open` 等
- **AWS 生态集成**：复用 AWS 标准认证和代理配置

---

## 三、跨工具对比分析

### 3.1 配置格式对比

| 工具 | 主配置格式 | 指令格式 | 密钥管理 |
|------|-----------|---------|---------|
| **Claude Code** | JSON | Markdown (CLAUDE.md) | env 对象 / 环境变量 |
| **Codex CLI** | TOML | Markdown (AGENTS.md) | env_key 引用 / auth.json |
| **Aider** | YAML | Markdown (.aider-prompts/) | .env 文件 / 环境变量 |
| **Cursor** | MDC/Markdown | Markdown + YAML frontmatter | IDE 管理 |
| **Copilot CLI** | JSON | Markdown | config.json |
| **Continue.dev** | YAML / JSON / TS | Markdown | .env + `${{ secrets }}` |
| **Amazon Q** | JSON | — | AWS 标准凭证 |

### 3.2 配置层级对比

| 工具 | 全局目录 | 项目目录 | 本地覆盖 | 企业/团队 |
|------|---------|---------|---------|----------|
| **Claude Code** | `~/.claude/` | `.claude/` | `settings.local.json` | Managed scope |
| **Codex CLI** | `~/.codex/` | `.codex/` | — | — |
| **Aider** | `~/` (散落) | Git 根 | — | — |
| **Cursor** | IDE Settings | `.cursor/rules/` | — | Team Dashboard |
| **Copilot CLI** | `~/.copilot/` | `.github/copilot/` | `settings.local.json` | — |
| **Continue.dev** | `~/.continue/` | `.continuerc.json` | — | Hub |
| **Amazon Q** | `~/.aws/amazonq/` | `.amazonq/` | — | — |

### 3.3 通用优先级模式

几乎所有工具都遵循相同的优先级链：

```
命令行参数 > 本地覆盖 > 项目配置 > 用户全局配置 > 内置默认值
     ↑                    ↑           ↑
  临时调整             团队共享     个人偏好
```

---

## 四、共性设计模式提炼

### 模式 1：结构化配置与自然语言指令分离

所有成熟工具都将配置分为两类：
- **结构化配置**（JSON/TOML/YAML）：模型、API Key、权限、工具参数等机器可解析的设置
- **自然语言指令**（Markdown）：系统提示词、编码规范、架构说明等 AI 消费的内容

```
┌─────────────────────────────────────────────────┐
│  结构化配置（settings.json / config.toml）       │
│  → 模型选择、API Key、权限规则、工具配置          │
├─────────────────────────────────────────────────┤
│  自然语言指令（CLAUDE.md / AGENTS.md）           │
│  → 系统提示词、编码规范、项目上下文               │
└─────────────────────────────────────────────────┘
```

### 模式 2：XDG 风格的分层目录

```
~/.{tool}/                  # 用户全局（个人偏好）
<project>/.{tool}/          # 项目级（团队共享，版本控制）
<project>/.{tool}/*.local   # 本地覆盖（个人，gitignore）
```

### 模式 3：密钥与配置隔离

| 方案 | 代表工具 | 说明 |
|------|---------|------|
| **环境变量引用** | Codex (`env_key`) | 配置文件只存变量名，实际值在环境变量中 |
| **.env 文件** | Aider, Continue | 独立的 .env 文件，gitignore |
| **Secrets API** | Cline | 使用 IDE Secrets API 加密存储 |
| **独立 auth 文件** | Codex (`auth.json`) | 单独文件隔离认证信息 |

### 模式 4：权限控制系统

Claude Code 和 Copilot CLI 的细粒度权限控制值得参考：

```
allow: ["Bash(dotnet *)", "Read", "Edit"]    # 允许的操作
deny:  ["Bash(rm -rf *)", "Read(.env)"]      # 禁止的操作
ask:   ["Bash(git push *)"]                  # 需要确认的操作
```

### 模式 5：MCP/插件配置标准化

多数工具都支持 MCP (Model Context Protocol) 服务器配置，格式趋于统一：

```json
{
  "mcpServers": {
    "server-name": {
      "command": "path/to/server",
      "args": ["--flag"],
      "env": { "KEY": "value" }
    }
  }
}
```

---

## 五、AGENTS.md 统一标准与 .agents/ 目录规范

### 5.1 AGENTS.md — 行业统一标准

#### 背景

2025 年 8 月，**Google、OpenAI、Factory、Sourcegraph、Cursor** 联合发起 AGENTS.md 标准。2025 年 12 月，Linux Foundation 成立 **Agentic AI Foundation (AAIF)**，正式接管 AGENTS.md 的治理，创始成员包括 AWS、Anthropic、Block、Bloomberg、Cloudflare、Google、Microsoft、OpenAI。

截至 2026 年初，**60,000+ 开源项目**已采用 AGENTS.md。

- 官方网站：[agents.md](https://agents.md/)
- GitHub 仓库：[agentsmd/agents.md](https://github.com/agentsmd/agents.md)

#### 核心理念

AGENTS.md 是 **给 AI 的 README** — 纯 Markdown 格式，无强制 Schema，各工具自行解析：

```markdown
# AGENTS.md

## Build & Test
npm install
npm test

## Code Style
- Use TypeScript strict mode
- Prefer functional components

## Architecture
- src/api/ — API routes
- src/models/ — Data models

## PR Guidelines
- Keep PRs under 300 lines
- Include tests for new features
```

#### 工具支持情况

| 工具 | 原生支持 AGENTS.md | 备注 |
|------|-------------------|------|
| OpenAI Codex CLI | ✅ 原生 | AGENTS.md 是其首选指令文件 |
| GitHub Copilot | ✅ 原生 | 2025.8 起支持，替代 copilot-instructions.md |
| Cursor | ✅ 原生 | 同时保留 .cursor/rules/ 做高级配置 |
| Aider | ✅ 原生 | 自动读取最近的 AGENTS.md |
| Windsurf | ✅ 原生 | — |
| Gemini CLI | ✅ 原生 | 同时支持 GEMINI.md |
| Devin / Amp | ✅ 原生 | — |
| Claude Code | ⚠️ 有限 | 主要使用 CLAUDE.md，AGENTS.md 作为 fallback |

> **注意**：Claude Code 至今未将 AGENTS.md 作为一等公民支持（[Issue #6235](https://github.com/anthropics/claude-code/issues/6235) 有 3000+ upvotes），尽管 Anthropic 是 AAIF 创始成员。

#### 层级发现机制

对于 Monorepo，AGENTS.md 支持目录嵌套，Agent 会读取最近的文件：

```
project/
├── AGENTS.md                  # 项目根级指令
├── packages/
│   ├── frontend/
│   │   └── AGENTS.md          # 前端特定指令
│   └── backend/
│       └── AGENTS.md          # 后端特定指令
```

#### 与工具特定文件的共存策略

推荐做法：**AGENTS.md 放共享指令，工具特定文件放专有功能**

```
project/
├── AGENTS.md                  # 跨工具共享指令（所有 Agent 都读取）
├── CLAUDE.md                  # Claude Code 专有（@imports、/init 等）
├── .cursor/rules/             # Cursor 专有（glob 匹配、激活模式）
└── .github/copilot/           # Copilot 专有配置
```

---

### 5.2 .agents/ 目录规范 — 结构化配置方案

#### A. 官方 .agents 文件夹规范 (AGENTS-1)

来源：[agentsfolder/spec](https://github.com/agentsfolder/spec)

这是一个更结构化的方案，适合大型/企业项目：

```
.agents/
├── manifest.yaml              # 核心配置（版本、默认值、启用组件）
├── prompts/                   # 提示词
│   ├── base.md               # 基础提示
│   ├── project.md            # 项目上下文
│   └── snippets/             # 代码片段模板
├── modes/                     # 行为模式（开发、测试、审查...）
├── policies/                  # 安全策略（文件访问、执行、网络）
├── skills/                    # 工具定义（SKILL.md）
├── scopes/                    # 路径特定覆盖（Monorepo）
├── profiles/                  # 命名配置叠加
├── state/                     # 本地开发者偏好（不版本控制）
└── schemas/                   # JSON Schema 验证
```

**manifest.yaml 示例**：

```yaml
specVersion: "1.0"
defaults:
  mode: "development"
  policy: "safety"
  profile: "standard"
enabled:
  modes: ["development", "testing"]
  policies: ["security"]
  skills: ["code-review", "testing"]
```

#### B. dotagents 提案 — "目录即上下文"

来源：[bgreenwell/dotagents](https://github.com/bgreenwell/dotagents)

更轻量的替代方案，强调按需加载防止 Token 膨胀：

```
.agents/
├── rules/                     # 编码和沟通规范
├── context/                   # 静态参考数据（Schema、API）
├── logs/                      # 活动追踪和审计
├── memory/                    # 持久化知识（决策、偏好）
├── personas/                  # 专用 Agent 配置
├── skills/                    # 可执行能力
└── specs/                     # 当前任务需求
```

**核心优势**：
- 避免多个厂商目录并存（.claude/、.cursor/、.codex/）
- 按需加载，Agent 只读取需要的信息
- 统一存放点，减少指令冲突

---

### 5.3 记忆系统在标准中的位置

#### 三层记忆架构

| 层级 | 类型 | 文件 | 说明 |
|------|------|------|------|
| **程序性记忆** | Agent 做什么 | AGENTS.md / CLAUDE.md | 项目规则、编码规范、工作流程 |
| **语义记忆** | Agent 知道什么 | MEMORY.md / SKILL.md | 长期偏好、决策历史、能力定义 |
| **情景记忆** | Agent 经历过什么 | sessions/ / logs/ | 会话历史、任务日志 |

#### 温度分级

```
Hot  — 当前会话上下文（实时交互）
Warm — MEMORY.md + 最近模式（快速访问，自动加载前 200 行）
Cold — 历史日志 + 归档决策（按需检索）
```

#### PLANS.md 模式（长任务）

OpenAI Codex 提出的 PLANS.md 模式，用于多小时复杂任务：

```markdown
# Plan: Refactor Authentication System

## Observable Outcomes
- All auth tests pass
- JWT token flow works end-to-end

## Repository Context
- Auth code in src/auth/
- Tests in tests/auth/

## Step-by-step Instructions
1. Extract token validation to separate service
2. Add refresh token support
3. Update middleware chain
```

关键原则：将 Plan 写成面向"对仓库一无所知的新手"的自包含指令。

---

### 5.4 应用特定配置的归属 — AGENTS.md 不管什么

AGENTS.md 和 .agents/ 规范明确**不涉及**以下应用特定配置：

| 配置项 | 归属 | 推荐方案 |
|--------|------|---------|
| **API Key / 凭证** | 运行时环境 | 环境变量、.env 文件、OS 密钥管理 |
| **模型选择** | 工具配置 | 工具各自的 config（TOML/JSON/YAML） |
| **Base URL / 代理** | 运行时环境 | 环境变量 |
| **权限/沙箱** | 工具配置 | settings.json / config.toml |
| **MCP 服务器** | 工具配置 | .mcp.json / config.toml |
| **UI 偏好** | 用户设置 | 工具各自的用户级配置 |

**设计原则**：

```
┌──────────────────────────────────────────────┐
│  AGENTS.md / .agents/                        │
│  "告诉 AI 怎么做事"                           │
│  → 项目规则、编码规范、架构说明、测试命令       │
│  → 跨工具通用，版本控制，团队共享               │
├──────────────────────────────────────────────┤
│  工具特定配置 (config.toml / settings.json)   │
│  "告诉工具怎么运行"                           │
│  → 模型、API、权限、沙箱、MCP、UI             │
│  → 工具专属，部分版本控制，部分本地             │
├──────────────────────────────────────────────┤
│  密钥/凭证 (.env / 环境变量 / Secrets)        │
│  "谁有权限访问什么"                           │
│  → API Key、Token、密码                       │
│  → 永不版本控制，仅本地或密钥管理服务           │
└──────────────────────────────────────────────┘
```

---

### 5.5 标准化现状总结（2026.3）

| 标准 | 治理方 | 采用量 | 复杂度 | 适用场景 |
|------|-------|--------|--------|---------|
| **AGENTS.md** | Linux Foundation AAIF | 60,000+ 项目 | 低 | 所有项目（推荐默认） |
| **.agents/ 规范** | 社区 (agentsfolder) | 增长中 | 高 | 企业/大型 Monorepo |
| **dotagents** | 社区 (bgreenwell) | 早期 | 中 | 需要结构化上下文的项目 |
| **Agent Rules** | 社区 (agent-rules) | RFC 阶段 | 最低 | 极简主义者 |
| **CLAUDE.md** | Anthropic | Claude 用户 | 中 | Claude Code 专属功能 |
| **.cursorrules** | Cursor | Cursor 用户 | 中 | Cursor 高级功能 |

---

## 六、参考来源

### Claude Code
- [Claude Code Settings](https://code.claude.com/docs/en/settings)
- [Claude Code Memory](https://code.claude.com/docs/en/memory)
- [Claude Code Permissions](https://code.claude.com/docs/en/permissions)

### OpenAI Codex CLI
- [Codex Config Basic](https://developers.openai.com/codex/config-basic/)
- [Codex Config Advanced](https://developers.openai.com/codex/config-advanced/)
- [AGENTS.md Guide](https://developers.openai.com/codex/guides/agents-md/)

### Aider
- [Aider Configuration](https://aider.chat/docs/config.html)
- [YAML Config](https://aider.chat/docs/config/aider_conf.html)
- [API Keys](https://aider.chat/docs/config/api-keys.html)

### Cursor
- [Cursor Rules](https://cursor.com/docs/context/rules)

### GitHub Copilot CLI
- [Configure Copilot CLI](https://docs.github.com/en/copilot/how-tos/copilot-cli/set-up-copilot-cli/configure-copilot-cli)

### Continue.dev
- [Configuration Reference](https://docs.continue.dev/reference)
- [Configuration Deep Dive](https://docs.continue.dev/customize/deep-dives/configuration)

### Amazon Q Developer
- [CLI Settings](https://docs.aws.amazon.com/amazonq/latest/qdeveloper-ug/command-line-settings.html)

### AGENTS.md 标准与 AAIF
- [AGENTS.md 官方网站](https://agents.md/)
- [agentsmd/agents.md - GitHub](https://github.com/agentsmd/agents.md)
- [Linux Foundation - AAIF 成立公告](https://www.linuxfoundation.org/press/linux-foundation-announces-the-formation-of-the-agentic-ai-foundation)
- [OpenAI - AAIF 联合创始](https://openai.org/index/agentic-ai-foundation/)
- [GitHub Copilot 支持 AGENTS.md](https://github.blog/changelog/2025-08-28-copilot-coding-agent-now-supports-agents-md-custom-instructions/)
- [How to Write a Great AGENTS.md (2500+ 仓库分析)](https://github.blog/ai-and-ml/github-copilot/how-to-write-a-great-agents-md-lessons-from-over-2500-repositories/)

### .agents/ 目录规范
- [agentsfolder/spec - 官方规范](https://github.com/agentsfolder/spec)
- [bgreenwell/dotagents - 社区提案](https://github.com/bgreenwell/dotagents)
- [agent-rules 社区标准](https://github.com/agent-rules/agent-rules)

### 记忆与上下文工程
- [Memory for AI Agents: A New Paradigm](https://thenewstack.io/memory-for-ai-agents-a-new-paradigm-of-context-engineering/)
- [The Complete Guide to AI Agent Memory Files](https://medium.com/data-science-collective/the-complete-guide-to-ai-agent-memory-files-claude-md-agents-md-and-beyond-49ea0df5c5a9)
- [Using PLANS.md for Multi-Hour Problem Solving](https://developers.openai.com/cookbook/articles/codex_exec_plans)

### Agent Skills
- [OpenAI Codex Agent Skills](https://developers.openai.com/codex/skills/)
- [JSON Agents Standard](https://github.com/JSON-AGENTS/Standard)
