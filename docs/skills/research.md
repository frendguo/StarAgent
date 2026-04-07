# Skill 系统深度研究：Claude Code / Codex CLI / Gemini CLI

> 研究日期：2026-03-30
> 目的：为 StarAgent 实现 Skill 系统提供设计参考

---

## 一、概述

三大主流 Agent CLI 都实现了 Skill（技能）系统，用于扩展 Agent 的能力边界。核心理念一致：**将可复用的工作流封装为独立模块，按需加载到 Agent 的上下文中**。

| 维度 | Claude Code | Codex CLI | Gemini CLI |
|------|-------------|-----------|------------|
| 核心文件 | `SKILL.md` | `SKILL.md` | `SKILL.md` + TOML 命令 |
| 规范标准 | Agent Skills 开放规范 | Agent Skills 开放规范 | Agent Skills 开放规范 |
| 加载策略 | 元数据常驻 + 内容按需 | 启动扫描 + 按需激活 | 三层发现 + 按需激活 |
| 调用方式 | `/skill-name` 或自动触发 | `/skills` 菜单或 `$` 引用 | `/command` 或自动触发 |
| 扩展分发 | 插件市场 + Git 仓库 | 插件市场 + npm | Extension 包 + Git |
| 配置格式 | YAML frontmatter | YAML frontmatter | TOML / JSON |

三者均遵循 [Agent Skills 开放规范](https://agentskills.io)（agentskills.io），实现了跨平台兼容的 `SKILL.md` 格式。

---

## 二、Agent Skills 开放规范

### 2.1 目录结构（统一标准）

```
skill-name/
├── SKILL.md           # 必需：YAML 前置元数据 + Markdown 指令
├── scripts/           # 可选：可执行脚本（Python、Bash、JS 等）
├── references/        # 可选：额外文档和参考资料
└── assets/            # 可选：模板、图片、数据文件
```

### 2.2 SKILL.md 格式

```yaml
---
name: my-skill                    # 必需，1-64 字符，小写字母/数字/连字符
description: 描述此 skill 的功能   # 必需，1-1024 字符，用于自动发现匹配
license: MIT                      # 可选
compatibility: "Node.js >= 18"    # 可选，环境要求
metadata:                         # 可选，自定义键值对
  author: example-org
  version: "1.0"
---

# Skill 标题

Markdown 格式的详细指令...
```

### 2.3 name 字段规范

- 1-64 字符
- 仅允许：小写字母、数字、连字符（`-`）
- 不能以连字符开头或结尾
- 自动成为 `/slash-command` 的名称

### 2.4 description 字段的关键作用

`description` 不仅是说明文档，更是 **Agent 自动发现的匹配依据**。Agent 根据用户请求中的关键词与 description 进行语义匹配，决定是否激活该 skill。因此：

- 必须包含触发场景的关键词
- 前置最重要的信息（可能被截断）
- 避免泛化描述（"帮助处理文件" → "从 PDF 提取文本和表格，填充 PDF 表单，合并多个 PDF"）

---

## 三、Claude Code 的 Skill 系统

### 3.1 发现位置与优先级

| 优先级 | 位置 | 作用域 |
|--------|------|--------|
| 1（最高）| 企业托管设置 | 全组织 |
| 2 | `~/.claude/skills/` | 个人所有项目 |
| 3 | `.claude/skills/` | 当前项目 |
| 4 | `<plugin>/skills/` | 插件内嵌 |

同名 skill 按优先级覆盖。

### 3.2 加载流程（渐进式披露）

```
┌─────────────────────────────────────────────────┐
│ 阶段 1：启动时                                    │
│ ┌─────────────────────────────────┐              │
│ │ 扫描所有 skill 目录             │              │
│ │ 仅加载 YAML 元数据（name+desc） │              │
│ │ 建立 context budget（窗口的 1%）│              │
│ └─────────────────────────────────┘              │
│                 ↓                                │
│ 阶段 2：用户交互时                                │
│ ┌─────────────────────────────────┐              │
│ │ 用户输入 → Agent 匹配 desc     │              │
│ │ 或用户直接输入 /skill-name      │              │
│ │ → 加载完整 SKILL.md 内容        │              │
│ └─────────────────────────────────┘              │
│                 ↓                                │
│ 阶段 3：执行时按需                                │
│ ┌─────────────────────────────────┐              │
│ │ 按需加载 scripts/ references/   │              │
│ │ assets/ 等支持文件              │              │
│ └─────────────────────────────────┘              │
└─────────────────────────────────────────────────┘
```

**关键设计**：元数据常驻上下文（~100 tokens），完整内容仅在激活时注入（建议 <5000 tokens），支持文件按需加载。这样在不增加 token 消耗的前提下，让 Agent 知道所有可用能力。

### 3.3 Claude Code 独有的扩展字段

| 字段 | 说明 | 示例 |
|------|------|------|
| `disable-model-invocation` | 仅用户可调用，Agent 不自动触发 | `true`（适用于 commit、deploy） |
| `user-invocable` | 设为 `false` 则仅 Agent 可调用 | `false`（背景知识型 skill） |
| `context` | 执行上下文隔离 | `fork`（在子代理中运行） |
| `agent` | 子代理类型 | `Explore` / `Plan` / `general-purpose` |
| `allowed-tools` | 预批准的工具列表 | `Read Grep Glob` |
| `argument-hint` | 自动补全提示 | `[issue-number]` |
| `paths` | 路径限制（glob 模式） | `src/**/*.ts` |
| `model` | 指定使用的 LLM 模型 | `claude-sonnet-4-6` |
| `shell` | Shell 类型 | `bash` / `powershell` |
| `hooks` | Skill 生命周期钩子 | hook 配置对象 |

### 3.4 调用方式

**用户显式调用**：
```bash
/skill-name              # 直接调用
/fix-issue 123           # 带参数调用
/deploy production       # 带参数调用
```

**Agent 自动调用**：
- 分析用户请求 → 匹配 skill description → 自动激活
- 可通过 `disable-model-invocation: true` 禁止自动触发

**参数占位符**：

| 占位符 | 说明 |
|--------|------|
| `$ARGUMENTS` | 所有传入参数 |
| `$ARGUMENTS[N]` 或 `$N` | 第 N 个参数（0 索引） |
| `${CLAUDE_SESSION_ID}` | 当前会话 ID |
| `${CLAUDE_SKILL_DIR}` | Skill 目录路径 |

**动态上下文注入（Shell 预处理）**：
```markdown
## PR 上下文
- Diff: !`gh pr diff`
- 评论: !`gh pr view --comments`
```

`!`command`` 语法在 skill 发送给 Agent 前执行，命令输出替换占位符。

### 3.5 Skill 类型矩阵

| 类型 | 用户可调用 | Agent 可调用 | 典型场景 |
|------|----------|-------------|---------|
| 默认 | Yes | Yes | 通用 skill |
| `disable-model-invocation: true` | Yes | No | 有副作用：commit、deploy |
| `user-invocable: false` | No | Yes | 背景知识、代码约定 |
| `context: fork` | Yes | Yes | 隔离执行：深度研究、大规模变更 |

### 3.6 分发机制

1. **项目内嵌**：`.claude/skills/` 随代码提交
2. **个人本地**：`~/.claude/skills/` 个人工具箱
3. **Git 仓库**：如 `anthropics/skills`（官方）、社区 skill 库
4. **插件市场**：通过 `/plugin` 命令安装
5. **NPM 包**：如 `superpowers` 框架

### 3.7 Skill vs CLAUDE.md

| 维度 | CLAUDE.md | Skill |
|------|-----------|-------|
| 加载 | 启动时全量加载 | 按需激活 |
| 持久性 | 整个会话有效 | 仅激活时 |
| 结构 | 单文件 | 目录（含支持文件） |
| 触发 | 被动（总是生效） | 主动（匹配或命令） |
| 用途 | "永远真实"的约定 | "按需"的工作流 |
| Token 消耗 | 每次都计入 | 仅激活时计入 |

**决策规则**：编码标准/约定 → CLAUDE.md；多步骤工作流/含脚本资源 → Skill。

---

## 四、Codex CLI 的 Skill 系统

### 4.1 发现位置与优先级

| 优先级 | 位置 | 作用域 |
|--------|------|--------|
| 低 | `/etc/codex/skills` | 系统级 |
| 中 | `~/.codex/skills` | 用户级 |
| 高 | `.agents/skills` | 项目级（从 cwd 向上扫描到仓库根） |

### 4.2 技能激活方式

1. **显式激活**：用户通过 `/skills` 命令打开技能列表，或使用 `$skill-name` 引用
2. **隐式激活**：Codex 自动根据任务描述匹配并激活相关技能

### 4.3 技能管理

```bash
# 内置命令
/skills           # 打开技能列表选择
$skill-creator    # 创建新技能
$skill-installer  # 下载精选技能

# 禁用技能（在 config.toml 中）
# enabled = false（无需删除文件）
```

### 4.4 自定义斜杠命令（已弃用，迁移到 Skills）

Codex CLI 曾支持 Markdown 文件作为自定义命令：

```
~/.codex/prompts/
├── review.md      → /review
├── fix-bug.md     → /fix-bug
└── deploy.md      → /deploy
```

支持 YAML frontmatter 定义描述和参数，以及 `$1`、`$2`、`$VARIABLE` 占位符。但此机制已标记为**弃用**，建议迁移到 Skill 系统。

### 4.5 插件系统（Skills 的分发容器）

**插件包含**：
- 一个或多个 Skills（可重用工作流）
- MCP 服务器（外部工具）
- 应用集成（GitHub、Slack 等）

**分发**：
```bash
/plugins          # 打开插件目录
# 支持内置市场（OpenAI Curated）和本地市场（.agents/plugins/）
# 插件缓存：~/.codex/plugins/cache/
```

### 4.6 配置系统

**TOML 格式**，优先级：项目级 > 用户级 > 系统默认

```toml
# ~/.codex/config.toml
model = "gpt-5.4"
approval_mode = "on-failure"
sandbox_mode = "workspace-write"

# MCP 服务器
[[mcp_servers]]
name = "github"
type = "stdio"
command = "node"
args = ["/path/to/server.js"]
startup_timeout_ms = 5000
tool_timeout_ms = 30000
```

### 4.7 AGENTS.md 指令系统

类似 Claude Code 的 CLAUDE.md，Codex CLI 使用 `AGENTS.md`：

| 位置 | 说明 |
|------|------|
| `~/.codex/AGENTS.md` | 全局代理指导 |
| `~/.codex/AGENTS.override.md` | 临时覆盖 |
| 仓库根 `AGENTS.md` | 项目级标准 |
| 子目录 `AGENTS.override.md` | 目录级覆盖 |

加载顺序：全局 override → 全局 → 项目根到当前目录逐层；后加载覆盖前面。

### 4.8 子代理系统

```toml
# ~/.codex/agents/my-agent.toml 或 .codex/agents/
[agent]
name = "explorer"
description = "Read-focused exploration agent"
developer_instructions = "Focus on reading and analyzing code..."
model = "gpt-5.3-codex"  # 可选
```

内置代理类型：`default`（通用）、`worker`（执行）、`explorer`（读取）。

---

## 五、Gemini CLI 的 Skill 系统

### 5.1 技能发现层次

| 优先级 | 位置 | 说明 |
|--------|------|------|
| 1 | `.gemini/skills/` | 工作区/项目级 |
| 2 | `~/.gemini/skills/` | 用户全局级 |
| 3 | Extension 内嵌 | 扩展包中的 skills |

### 5.2 自定义斜杠命令（TOML 格式，独立于 Skills）

Gemini CLI 的命令系统使用 **TOML 文件**定义，与 SKILL.md 并存：

```
~/.gemini/commands/              # 全局命令
.gemini/commands/                # 项目命令（覆盖全局）
```

**命名规则**：文件路径映射为命令名
```
test.toml                → /test
git/commit.toml          → /git:commit
refactor/pure.toml       → /refactor:pure
```

**TOML 命令格式**：
```toml
# .gemini/commands/review.toml
description = "审查当前分支的代码变更"
prompt = """
审查以下 Git diff 并提供改进建议：
!{git diff --staged}
"""
```

### 5.3 四种动态内容注入

| 语法 | 功能 | 示例 |
|------|------|------|
| `{{args}}` | 用户输入替换 | `"重构此代码：\n{{args}}"` |
| 默认追加 | 无占位符时参数附加到末尾 | `/explain function.js` |
| `!{command}` | 执行 Shell 命令注入结果 | `!{git diff --staged}` |
| `@{path}` | 嵌入文件/目录内容 | `@{src/}` |

### 5.4 Extension 扩展包

Gemini CLI 的 Extension 是完整的分发单元：

```
my-extension/
├── gemini-extension.json    # 清单文件
├── package.json             # Node.js 配置
├── src/                     # 源代码（通常使用 @modelcontextprotocol/sdk）
├── skills/                  # 内嵌 skills
├── commands/                # 内嵌命令
└── GEMINI.md                # 扩展级上下文
```

```bash
# 扩展管理命令
gemini extensions new my-ext mcp-server   # 创建
gemini extensions link .                   # 本地开发链接
gemini extensions install <name>           # 安装
gemini extensions list                     # 列出
gemini extensions uninstall <name>         # 卸载
```

### 5.5 GEMINI.md 分层上下文

三层加载机制：

```
第一层：全局上下文
  ~/.gemini/GEMINI.md → 所有项目的默认指令

第二层：工作区上下文
  从 cwd 到项目根（.git）逐层扫描 GEMINI.md

第三层：即时上下文（JIT Context）
  工具访问文件时，自动扫描其祖先目录的 GEMINI.md
```

支持 `@file.md` 语法导入其他文件内容：
```markdown
## 代码风格
@code-style.md

## 架构决策
@ADR/001-architecture.md
```

### 5.6 Hooks 系统（11 个生命周期事件）

| 事件 | 触发时机 | 用途 |
|------|---------|------|
| `SessionStart` | 会话启动 | 初始化资源 |
| `SessionEnd` | 会话结束 | 清理操作 |
| `BeforeAgent` | Agent Loop 前 | 添加上下文/验证提示 |
| `AfterAgent` | Agent Loop 后 | 审查输出/强制重试 |
| `BeforeModel` | API 调用前 | 修改提示/切换模型 |
| `AfterModel` | 生成后 | 过滤/编辑响应 |
| `BeforeToolSelection` | 工具选择前 | 过滤可用工具集 |
| `BeforeTool` | 工具执行前 | 验证参数/阻止危险操作 |
| `AfterTool` | 工具执行后 | 处理结果/运行测试 |
| `PreCompress` | 上下文压缩前 | 通知 |
| `Notification` | 系统通知 | 处理通知 |

配置示例：
```json
{
  "hooks": {
    "BeforeTool": [
      {
        "command": "bash security-check.sh",
        "matches": "write_.*",
        "timeout": 10000
      }
    ]
  }
}
```

### 5.7 MCP 集成

三种传输方式：

```json
// settings.json
{
  "mcpServers": {
    "local-tool": {
      "command": "python",
      "args": ["server.py"],
      "env": { "API_KEY": "${MY_API_KEY}" }
    },
    "sse-tool": {
      "url": "http://localhost:3000/sse"
    },
    "http-tool": {
      "httpUrl": "http://localhost:3000/mcp"
    }
  }
}
```

工具以命名空间前缀注册：`mcp_serverName_toolName`，支持 `includeTools` / `excludeTools` 过滤。

---

## 六、Skill 加载流程对比

### 6.1 生命周期对比

```
             Claude Code              Codex CLI               Gemini CLI
             ──────────              ─────────               ──────────
启动时    扫描目录→加载元数据      扫描目录→加载元数据      扫描目录→加载元数据
              ↓                        ↓                        ↓
用户输入  匹配 desc 或 /cmd        匹配任务或 /skills       匹配 desc 或 /cmd
              ↓                        ↓                        ↓
激活      注入完整 SKILL.md        注入完整 SKILL.md        注入完整 SKILL.md
              ↓                        ↓                        ↓
执行      按需加载 scripts/        按需加载 scripts/        按需加载 scripts/
              ↓                        ↓                        ↓
结束      释放上下文              释放上下文               释放上下文
```

### 6.2 关键设计差异

| 特性 | Claude Code | Codex CLI | Gemini CLI |
|------|-------------|-----------|------------|
| **元数据常驻** | 所有 skill 的 desc 常驻上下文 | 类似 | 类似 |
| **Token 预算** | context window 的 1%，最低 8000 chars | 未公开 | 未公开 |
| **自动触发控制** | `disable-model-invocation` | 支持 | 支持 |
| **执行隔离** | `context: fork` 子代理 | 子代理系统 | Extension 隔离 |
| **工具权限** | `allowed-tools` 字段 | 批准策略 | `trust` + 工具过滤 |
| **Shell 预处理** | `` !`command` `` 语法 | 不支持 | `!{command}` 语法 |
| **文件注入** | 不直接支持 | 不直接支持 | `@{path}` 语法 |
| **命令系统** | Skill 即命令 | 弃用 prompts → Skill | TOML 命令与 Skill 并存 |

---

## 七、常见交互模式

### 7.1 用户显式调用

所有三个 CLI 都支持斜杠命令语法：

```bash
/skill-name                    # 无参数调用
/skill-name arg1 arg2          # 带参数调用
/namespace:skill-name arg      # 命名空间（Gemini CLI）
```

### 7.2 Agent 自动发现与激活

**流程**：
1. 用户输入自然语言请求
2. Agent 将请求与所有已注册 skill 的 `description` 进行语义匹配
3. 匹配成功 → 加载完整 SKILL.md → 按指令执行
4. 未匹配 → 使用常规能力处理

**控制粒度**：
- 默认：Agent 和用户均可触发
- 仅用户：`disable-model-invocation: true`（Claude Code）
- 仅 Agent：`user-invocable: false`（Claude Code）

### 7.3 参数化与模板

**静态参数**：通过占位符传递用户输入
```markdown
修复 issue #$ARGUMENTS[0] 的 bug...
```

**动态上下文**：执行时注入运行时数据
```markdown
当前 Git 状态：!`git status`
当前分支的变更：!`git diff main...HEAD`
```

**文件注入**（Gemini CLI 特有）：
```markdown
分析此项目：@{src/}
```

### 7.4 子代理隔离执行

适用于重量级任务（深度研究、大规模变更）：

```yaml
---
name: deep-research
context: fork          # Claude Code
agent: Explore         # 子代理类型
---
```

子代理在独立上下文中运行，不污染主对话历史。

### 7.5 Hooks 拦截（Gemini CLI / Claude Code）

在 Skill 执行的关键节点插入自定义逻辑：

```
BeforeTool → 验证参数安全性
AfterTool  → 自动运行测试
BeforeAgent → 注入额外上下文
AfterAgent  → 审查输出质量
```

---

## 八、对 StarAgent 的设计启示

### 8.1 推荐采纳的核心设计

1. **遵循 Agent Skills 开放规范**
   - 使用 `SKILL.md` 格式（YAML frontmatter + Markdown body）
   - 标准目录结构：`skills/skill-name/SKILL.md`
   - 可与 Claude Code、Codex CLI、Gemini CLI 的 skill 生态互通

2. **渐进式加载策略**
   - 启动时仅加载元数据（name + description）
   - 用户触发或 Agent 匹配时加载完整内容
   - 按需加载支持文件（scripts、references）

3. **双触发模式**
   - 用户显式：`/skill-name [args]`
   - Agent 自动：基于 description 语义匹配

4. **三层发现**
   - 用户级：`%APPDATA%\StarAgent\skills\`
   - 项目级：`.starag/skills\`（或类似路径）
   - 内置级：程序集内嵌的默认 skills

### 8.2 实现优先级建议

| 优先级 | 功能 | 说明 |
|--------|------|------|
| P0 | SKILL.md 解析 | YAML frontmatter 解析 + Markdown 内容提取 |
| P0 | Skill 发现与注册 | 扫描目录、加载元数据、注册到 SkillRegistry |
| P0 | `/skill-name` 调用 | 用户输入解析 + Skill 内容注入 |
| P1 | Agent 自动发现 | description 匹配 + 自动激活 |
| P1 | 参数占位符 | `$ARGUMENTS` 系列替换 |
| P1 | Shell 预处理 | `` !`command` `` 执行与结果注入 |
| P2 | 执行隔离 | 子代理 fork 模式 |
| P2 | 工具权限控制 | `allowed-tools` 限制 |
| P3 | 插件/分发系统 | 远程安装、市场浏览 |

### 8.3 与现有架构的集成点

```
Program.cs
  │
  ├── ToolRegistry（现有）  ← Skill 可以注册额外的 tools
  │
  ├── SkillRegistry（新增）
  │   ├── 扫描 skill 目录
  │   ├── 解析 SKILL.md 元数据
  │   ├── 提供 skill 列表给 AgentLoop
  │   └── 按需加载完整内容
  │
  └── AgentLoop（现有）
      ├── 用户输入解析 → 检测 /command → 调用 SkillRegistry
      ├── System Prompt 注入 → 包含 skill 元数据列表
      └── Agent 自动匹配 → 基于 description 的语义触发
```

### 8.4 核心接口草案

```csharp
// Skill 元数据
public record SkillMetadata(
    string Name,
    string Description,
    bool DisableModelInvocation = false,
    bool UserInvocable = true,
    string? ArgumentHint = null
);

// Skill 注册表
public interface ISkillRegistry
{
    void Scan(string directory);                    // 扫描并注册
    IReadOnlyList<SkillMetadata> GetAll();          // 获取所有元数据
    SkillMetadata? FindByName(string name);         // 按名查找
    string? LoadContent(string name);               // 按需加载完整内容
    string? RenderContent(string name, string[] args); // 渲染（参数替换+Shell执行）
}
```

---

## 九、参考资源

### 规范与文档

- [Agent Skills 开放规范](https://agentskills.io/specification) — 跨平台统一标准
- [Claude Code Skills 文档](https://code.claude.com/docs/en/skills)
- [Codex CLI Skills 文档](https://developers.openai.com/codex/skills)
- [Gemini CLI Skills 文档](https://geminicli.com/docs/cli/skills/)

### 开源实现

- [anthropics/skills](https://github.com/anthropics/skills) — Claude Code 官方 skill 示例
- [agentskills/agentskills](https://github.com/agentskills/agentskills) — 开放规范仓库
- [openai/codex](https://github.com/openai/codex) — Codex CLI 源码
- [google-gemini/gemini-cli](https://github.com/google-gemini/gemini-cli) — Gemini CLI 源码

### 社区资源

- [alirezarezvani/claude-skills](https://github.com/alirezarezvani/claude-skills) — 205+ 生产级 skill
- [travisvn/awesome-claude-skills](https://github.com/travisvn/awesome-claude-skills) — 社区精选列表
- [obra/superpowers](https://github.com/anthropics/superpowers-template) — Skill 框架模板

### 深度分析

- [Inside Claude Code Skills](https://mikhail.io/2025/10/claude-code-skills/) — Mikhail Shilkov 的技术剖析
- [Gemini CLI Architecture](https://google-gemini.github.io/gemini-cli/docs/architecture.html) — 架构概览
- [Codex CLI Configuration Reference](https://developers.openai.com/codex/config-reference) — 完整配置参考
