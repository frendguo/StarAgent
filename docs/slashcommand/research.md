# Claude Code 斜杠命令系统深度研究报告

> 研究日期：2026-03-17
> 研究目标：深入分析 Claude Code CLI 的斜杠命令机制，为 StarAgent 终端交互设计提供参考

---

## 目录

1. [系统概述](#1-系统概述)
2. [内置命令完整清单](#2-内置命令完整清单)
3. [技能系统（Skills）](#3-技能系统skills)
4. [UI 交互模式](#4-ui-交互模式)
5. [MCP 提示命令](#5-mcp-提示命令)
6. [钩子系统（Hooks）](#6-钩子系统hooks)
7. [插件系统（Plugins）](#7-插件系统plugins)
8. [配置层次与优先级](#8-配置层次与优先级)
9. [当前用户环境实况](#9-当前用户环境实况)
10. [已知问题与社区反馈](#10-已知问题与社区反馈)
11. [设计启示与参考价值](#11-设计启示与参考价值)

---

## 1. 系统概述

Claude Code 的斜杠命令系统是一个**多层可扩展架构**，由以下组件构成：

```
┌─────────────────────────────────────────────────────┐
│                  用户输入 "/"                         │
├─────────────────────────────────────────────────────┤
│  ┌──────────────┐  ┌──────────┐  ┌───────────────┐  │
│  │  内置命令     │  │  技能     │  │  MCP 提示     │  │
│  │  (Built-in)  │  │ (Skills) │  │ (MCP Prompts) │  │
│  │  ~50+ 命令   │  │ 自定义   │  │  动态发现     │  │
│  └──────────────┘  └──────────┘  └───────────────┘  │
├─────────────────────────────────────────────────────┤
│           斜杠命令菜单（自动完成 + 过滤）              │
└─────────────────────────────────────────────────────┘
```

### 三类命令来源

| 来源 | 定义方式 | 示例 | 数量 |
|------|---------|------|------|
| **内置命令** | 硬编码在 CLI 中 | `/help`, `/clear`, `/config` | ~50+ |
| **技能（Skills）** | SKILL.md 文件 | `/simplify`, `/batch`, 自定义 | 可无限扩展 |
| **MCP 提示** | MCP 服务器暴露 | `/mcp__github__list_prs` | 随服务器动态变化 |

### 命令 vs 技能的本质区别

| 维度 | 内置命令 | 技能 |
|------|---------|------|
| 执行方式 | 直接执行系统操作 | 作为 prompt 注入 LLM |
| 确定性 | 确定性行为 | LLM 驱动，输出可变 |
| 可扩展 | 不可扩展 | 高度可扩展 |
| 工具调用 | 不经过 LLM | 可使用所有工具 |
| 参数处理 | 原生参数解析 | `$ARGUMENTS` 变量替换 |

---

## 2. 内置命令完整清单

### 2.1 核心工作流命令

| 命令 | 别名 | 参数 | 功能 |
|------|------|------|------|
| `/clear` | `/reset`, `/new` | 无 | 清除对话历史，释放上下文窗口 |
| `/compact` | 无 | `[instructions]` | 压缩对话上下文，可选焦点说明引导压缩方向 |
| `/plan` | 无 | 无 | 进入计划模式（只设计，不执行修改） |
| `/rewind` | `/checkpoint` | 无 | 将对话和代码回退到之前的检查点 |
| `/diff` | 无 | 无 | 打开交互式 diff 查看器，按轮次展示变更 |
| `/fork` | 无 | `[name]` | 在当前对话点创建分支（实验性） |
| `/resume` | `/continue` | `[session]` | 恢复之前的对话，按 ID 或名称 |
| `/export` | 无 | `[filename]` | 将当前对话导出为纯文本文件 |
| `/copy` | 无 | 无 | 复制最后响应到剪贴板（含交互式代码块选择器） |

### 2.2 配置和设置命令

| 命令 | 别名 | 参数 | 功能 |
|------|------|------|------|
| `/config` | `/settings` | 无 | 打开设置界面（主题、模型、输出样式等） |
| `/model` | 无 | `[model]` | 选择或更改 AI 模型 |
| `/effort` | 无 | `[low\|medium\|high\|max\|auto]` | 设置模型努力级别（max 仅 Opus 4.6） |
| `/theme` | 无 | 无 | 更改色彩主题（深色/浅色/色盲友好） |
| `/vim` | 无 | 无 | 切换 Vim / 正常编辑模式 |
| `/color` | 无 | `[color\|default]` | 设置提示栏颜色 |
| `/fast` | 无 | `[on\|off]` | 切换快速模式（同模型更快输出） |
| `/sandbox` | 无 | 无 | 切换沙箱模式 |

### 2.3 信息和诊断命令

| 命令 | 别名 | 参数 | 功能 |
|------|------|------|------|
| `/context` | 无 | 无 | 可视化上下文使用情况（彩色网格显示） |
| `/cost` | 无 | 无 | 显示 token 使用统计 |
| `/usage` | 无 | 无 | 显示计划使用限制和速率限制状态 |
| `/stats` | 无 | 无 | 可视化每日使用、会话历史、连胜和模型偏好 |
| `/status` | 无 | 无 | 打开状态标签页（版本、模型、账户信息） |
| `/doctor` | 无 | 无 | 诊断和验证 Claude Code 安装和设置 |
| `/debug` | 无 | `[description]` | 读取会话调试日志排查故障 |
| `/insights` | 无 | 无 | 生成会话分析报告 |
| `/release-notes` | 无 | 无 | 查看完整变更日志 |

### 2.4 工具和集成命令

| 命令 | 别名 | 参数 | 功能 |
|------|------|------|------|
| `/permissions` | `/allowed-tools` | 无 | 查看/更新权限设置 |
| `/mcp` | 无 | 无 | 管理 MCP 服务器连接和 OAuth 认证 |
| `/hooks` | 无 | 无 | 查看钩子配置 |
| `/memory` | 无 | 无 | 编辑 CLAUDE.md 内存文件 |
| `/chrome` | 无 | 无 | 配置 Chrome 浏览器集成 |
| `/ide` | 无 | 无 | 管理 IDE 集成状态 |
| `/plugin` | 无 | 无 | 管理 Claude Code 插件 |
| `/agents` | 无 | 无 | 管理代理配置 |
| `/skills` | 无 | 无 | 列出所有可用技能 |

### 2.5 项目和代码命令

| 命令 | 别名 | 参数 | 功能 |
|------|------|------|------|
| `/init` | 无 | 无 | 使用 CLAUDE.md 指南初始化项目 |
| `/add-dir` | 无 | `<path>` | 添加工作目录到当前会话 |
| `/btw` | 无 | `<question>` | 快速旁问（不加入对话历史） |
| `/pr-comments` | 无 | `[PR]` | 获取 GitHub PR 评论 |
| `/security-review` | 无 | 无 | 分析待处理更改的安全漏洞 |
| `/rename` | 无 | `[name]` | 重命名当前会话 |
| `/tasks` | 无 | 无 | 列出和管理后台任务 |

### 2.6 账户和系统命令

| 命令 | 别名 | 参数 | 功能 |
|------|------|------|------|
| `/login` | 无 | 无 | 登录 Anthropic 账户 |
| `/logout` | 无 | 无 | 登出账户 |
| `/upgrade` | 无 | 无 | 打开升级页面（仅 Pro/Max） |
| `/privacy-settings` | 无 | 无 | 查看/更新隐私设置（仅 Pro/Max） |
| `/extra-usage` | 无 | 无 | 配置超额使用设置 |
| `/passes` | 无 | 无 | 分享免费试用码（限定账户） |
| `/feedback` | `/bug` | `[report]` | 提交反馈/报告 bug |

### 2.7 平台和终端命令

| 命令 | 别名 | 参数 | 功能 |
|------|------|------|------|
| `/desktop` | `/app` | 无 | 在桌面应用中继续会话（macOS/Windows） |
| `/mobile` | `/ios`, `/android` | 无 | 显示移动应用二维码 |
| `/terminal-setup` | 无 | 无 | 配置终端键绑定（Shift+Enter 等） |
| `/keybindings` | 无 | 无 | 打开/创建键绑定配置 |
| `/statusline` | 无 | 无 | 配置状态行 UI |
| `/remote-control` | `/rc` | 无 | 启用远程控制 |
| `/remote-env` | 无 | 无 | 配置远程环境 |
| `/install-github-app` | 无 | 无 | 设置 Claude GitHub Actions |
| `/install-slack-app` | 无 | 无 | 安装 Claude Slack 应用 |
| `/stickers` | 无 | 无 | 订购 Claude Code 贴纸 |

### 2.8 捆绑技能（Bundled Skills）

这些是随 Claude Code 一起分发的内置技能，功能更复杂：

| 技能命令 | 参数 | 功能 |
|---------|------|------|
| `/batch` | `<instruction>` | 大规模代码库更改，并行 worktree 编排（5-30 个独立单元） |
| `/simplify` | `[focus]` | 审查代码质量/效率，并行生成 3 个审查代理 |
| `/loop` | `[interval] <prompt>` | 按间隔重复执行提示（默认 10 分钟） |
| `/claude-api` | 无 | 加载 Claude API 参考资料 |

---

## 3. 技能系统（Skills）

### 3.1 核心概念

技能是 Claude Code 斜杠命令的**现代扩展机制**。与内置命令不同，技能是用 Markdown 文件定义的 prompt 模板，在触发时被注入到 LLM 对话中。

```
技能触发 → 加载 SKILL.md → 变量替换 → 注入 LLM prompt → Claude 执行
```

### 3.2 存储位置与作用域

```
优先级从高到低：

~/.claude/skills/<name>/SKILL.md        ← 个人级（所有项目可用）
.claude/skills/<name>/SKILL.md          ← 项目级（仅当前项目）
<plugin>/skills/<name>/SKILL.md         ← 插件级（插件启用时）

遗留格式（仍然有效）：
~/.claude/commands/<name>.md            ← 个人级命令
.claude/commands/<name>.md              ← 项目级命令
```

### 3.3 SKILL.md 文件结构

```yaml
---
# === 前置元数据（Frontmatter）===
name: my-skill                    # 技能名称（小写字母、数字、连字符）
description: 功能描述              # Claude 用此决定是否自动调用
disable-model-invocation: false   # true = 仅用户手动调用
user-invocable: true              # false = 仅 Claude 自动调用（隐藏菜单）
argument-hint: [filename]         # 自动完成时的参数提示
allowed-tools: Read, Grep, Bash   # 无需用户确认的工具列表
model: claude-opus-4-6            # 覆盖使用的模型
context: fork                     # 在子代理中运行
agent: Explore                    # 子代理类型
---

# 技能正文（Prompt 内容）

这里是 Claude 收到的指令...

可以使用 $ARGUMENTS 引用用户传入的参数。
```

### 3.4 前置元数据字段详解

| 字段 | 类型 | 默认值 | 说明 |
|------|------|--------|------|
| `name` | string | 目录名 | 技能显示名称 |
| `description` | string | 无 | Claude 用于判断何时自动调用 |
| `disable-model-invocation` | bool | `false` | 为 `true` 时 Claude 不会自动调用此技能 |
| `user-invocable` | bool | `true` | 为 `false` 时不出现在 `/` 菜单中 |
| `argument-hint` | string | 无 | 参数提示（如 `[filename]`、`[issue-number]`） |
| `allowed-tools` | string | 无 | 逗号分隔的工具名，执行时无需用户确认 |
| `model` | string | 当前模型 | 强制使用指定模型 |
| `context` | string | 无 | 设为 `fork` 则在子代理中运行 |
| `agent` | string | 无 | 子代理类型（`Explore`、`Plan` 等） |
| `hooks` | object | 无 | 技能生命周期钩子 |

### 3.5 变量替换机制

| 变量 | 说明 | 示例 |
|------|------|------|
| `$ARGUMENTS` | 所有参数的完整文本 | `/my-skill foo bar` → `$ARGUMENTS` = `"foo bar"` |
| `$0` / `$ARGUMENTS[0]` | 第一个参数 | `"foo"` |
| `$1` / `$ARGUMENTS[1]` | 第二个参数 | `"bar"` |
| `${CLAUDE_SESSION_ID}` | 当前会话 ID | 日志文件命名等 |
| `${CLAUDE_SKILL_DIR}` | 技能所在目录路径 | 引用同目录下的脚本 |

### 3.6 动态上下文注入

技能中可以使用 `` !`command` `` 语法在加载前执行 shell 命令，将输出注入 prompt：

```yaml
---
name: pr-summary
description: 总结当前 PR 的更改
---

## PR 上下文信息

当前 diff:
!`gh pr diff`

PR 评论:
!`gh pr view --comments`

## 任务
请总结这个 PR 的核心变更...
```

执行流程：
1. 用户输入 `/pr-summary`
2. 系统执行 `gh pr diff` 和 `gh pr view --comments`
3. 将输出替换到 prompt 中
4. 完整 prompt 发送给 Claude

### 3.7 支持文件模式

技能可以包含多个文件，保持 SKILL.md 简洁：

```
my-skill/
├── SKILL.md              # 主说明（建议 <500 行）
├── reference.md          # 详细 API 文档
├── examples.md           # 使用示例
├── template.md           # 输出模板
└── scripts/
    └── validate.sh       # 工具脚本
```

在 SKILL.md 中通过相对路径引用：
```markdown
参考 `${CLAUDE_SKILL_DIR}/reference.md` 中的 API 规范。
```

### 3.8 调用控制矩阵

| `user-invocable` | `disable-model-invocation` | 效果 |
|---|---|---|
| `true` (默认) | `false` (默认) | 用户可手动调用 + Claude 可自动调用 |
| `true` | `true` | 仅用户手动调用（最常见的自定义命令模式） |
| `false` | `false` | 仅 Claude 自动调用（内部辅助技能） |
| `false` | `true` | 无法调用（无意义配置） |

### 3.9 扩展思维

在技能正文中包含 `ultrathink` 关键词可启用扩展思维模式：

```yaml
---
name: complex-analysis
---

请使用 ultrathink 模式深度分析以下代码...
```

---

## 4. UI 交互模式

### 4.1 斜杠命令菜单触发

```
用户在输入框中键入 "/" 字符
         ↓
┌─────────────────────────────────┐
│  / filter...                     │
│ ─────────────────────────────── │
│  /clear      清除对话历史        │
│  /compact    压缩对话上下文      │
│  /config     打开设置界面        │
│  /cost       显示 token 统计    │
│  /diff       交互式 diff 查看器  │
│  /effort     设置模型努力级别    │
│  ...                             │
│  /my-skill   自定义技能          │
│  ...                             │
└─────────────────────────────────┘
```

### 4.2 菜单交互方式

| 操作 | 行为 |
|------|------|
| 输入 `/` | 弹出命令菜单，显示所有可用命令和技能 |
| 继续键入字符 | 实时过滤列表（模糊搜索） |
| `↑` / `↓` 箭头 | 在候选项之间移动 |
| 数字 `1-9` | 直接选择第 N 个候选项 |
| `Tab` | 接受当前高亮选项 |
| `Enter` | 提交选定命令 |
| `Esc` | 关闭菜单 |

### 4.3 特殊输入前缀

除了 `/` 之外，Claude Code 还支持其他特殊前缀：

| 前缀 | 功能 | 位置要求 |
|------|------|---------|
| `/` | 打开斜杠命令菜单 | 输入行开头 |
| `!` | Bash 模式（直接执行 shell 命令） | 输入行开头 |
| `@` | 文件路径自动完成 | 输入中任意位置 |

### 4.4 交互式子菜单

部分命令（如 `/resume`、`/model`、`/copy`、`/config`）会打开二级交互式菜单：

```
/resume
> Select a session:
  1) feature-auth (2h ago)
  2) bugfix-login (1d ago)
  3) refactor-api (3d ago)

Enter number or search: _
```

### 4.5 键盘快捷键

| 快捷键 | 功能 |
|--------|------|
| `Ctrl+R` | 反向搜索命令历史 |
| `↑` / `↓` | 浏览命令历史（菜单关闭时） |
| `Ctrl+G` | 在默认编辑器中打开提示 |
| `Shift+Enter` | 多行输入 |
| `Alt+T` | 切换扩展思维模式 |
| `Esc` | 关闭菜单 / 中断操作 |

可通过 `/keybindings` 打开 `~/.claude/keybindings.json` 自定义：

```json
{
  "contexts": {
    "chat": {
      "Ctrl+Shift+D": "action:toggleDebug",
      "Alt+A": "action:showSkills"
    }
  }
}
```

---

## 5. MCP 提示命令

### 5.1 概念

MCP（Model Context Protocol）服务器可以暴露**提示（Prompts）**，这些提示会自动注册为斜杠命令。

### 5.2 命名格式

```
/mcp__<server-name>__<prompt-name>
```

例如：
```
/mcp__github__list_prs           # 列出 pull requests
/mcp__github__pr_review 456      # 审视 PR #456
/mcp__jira__create_issue         # 创建 JIRA 问题
/mcp__context7__query-docs       # 查询文档
```

### 5.3 特点

- **动态发现**：随 MCP 服务器连接/断开自动出现/消失
- **支持参数**：空格分隔传递
- **名称规范化**：空格和特殊字符转为下划线
- **无需额外配置**：只要 MCP 服务器在 `.mcp.json` 中配置即可

---

## 6. 钩子系统（Hooks）

### 6.1 钩子 vs 技能 vs 命令

| 维度 | 内置命令 | 技能 | 钩子 |
|------|---------|------|------|
| 触发方式 | 用户显式调用 `/cmd` | 用户调用或 Claude 自动 | 系统事件自动触发 |
| 执行方式 | 内置逻辑 | LLM 驱动 | Shell 命令或 LLM 评估 |
| 确定性 | 确定 | 不确定 | 确定 |
| 用途 | 系统操作 | 工作流 | 自动化规则、守护 |

### 6.2 钩子事件类型

| 事件 | 触发时机 | 典型用途 |
|------|---------|---------|
| `SessionStart` | 会话开始/恢复时 | 环境初始化 |
| `UserPromptSubmit` | 用户提交 prompt 前 | 输入验证/预处理 |
| `PreToolUse` | 工具执行前（可阻止） | 安全检查 |
| `PostToolUse` | 工具执行后 | 自动格式化 |
| `PermissionRequest` | 权限对话弹出时 | 自动审批 |
| `Stop` | Claude 完成响应时 | 后处理 |
| `ConfigChange` | 配置文件变更时 | 热重载 |

### 6.3 配置示例

```json
{
  "hooks": {
    "PostToolUse": [
      {
        "matcher": "Edit|Write",
        "hooks": [
          {
            "type": "command",
            "command": "npx prettier --write \"$FILE_PATH\""
          }
        ]
      }
    ]
  }
}
```

---

## 7. 插件系统（Plugins）

### 7.1 插件结构

```
my-plugin/
├── .claude-plugin/
│   └── plugin.json           # 插件元数据
├── skills/                   # 捆绑技能
│   └── my-skill/
│       └── SKILL.md
├── agents/                   # 捆绑代理
│   └── my-agent.md
├── hooks/
│   └── hooks.json            # 捆绑钩子
└── .mcp.json                 # 捆绑 MCP 服务器
```

### 7.2 技能命名空间

插件中的技能使用命名空间避免冲突：

```
/plugin-name:skill-name
```

例如：
```
/superpowers:brainstorming
/commit-commands:commit
/code-review:code-review
```

### 7.3 使用方式

```bash
# 安装插件
claude --plugin-dir ./my-plugin

# 调用插件技能
/my-plugin:hello World
```

---

## 8. 配置层次与优先级

### 8.1 配置文件位置

```
优先级从高到低：

企业级（组织管理）
  └─ 由组织 IT 管理，不可被用户覆盖

用户级（个人全局）
  ├─ ~/.claude/settings.json              # 用户全局设置
  ├─ ~/.claude/CLAUDE.md                  # 用户全局指令
  ├─ ~/.claude/skills/<name>/SKILL.md     # 个人技能
  ├─ ~/.claude/commands/<name>.md         # 个人命令（遗留）
  └─ ~/.claude/agents/<name>.md           # 个人代理

项目级（仓库级）
  ├─ .claude/settings.json                # 项目设置（提交到 Git）
  ├─ .claude/settings.local.json          # 本地项目设置（不提交）
  ├─ CLAUDE.md                            # 项目指令
  ├─ .claude/skills/<name>/SKILL.md       # 项目技能
  ├─ .claude/commands/<name>.md           # 项目命令（遗留）
  └─ .claude/agents/<name>.md             # 项目代理
```

### 8.2 设置合并规则

- **同名技能**：高优先级覆盖低优先级
- **权限**：高层级可以 deny 低层级 allow 的工具
- **CLAUDE.md**：按层级合并，不互相覆盖

---

## 9. 当前用户环境实况

### 9.1 个人自定义命令（~/.claude/commands/）

| 命令 | 功能 |
|------|------|
| `/code-explain` | 代码解析专家，提供复杂代码的清晰讲解、视觉图表和逐步分解 |
| `/doc-generate` | 文档生成专家，从代码自动生成 API 文档、架构图、用户指南 |
| `/instinct` | 学习系统状态显示，调用 Continuous Learning V2 系统的 Python CLI |

### 9.2 个人自定义代理（~/.claude/agents/）

| 代理 | 功能 |
|------|------|
| `architect-review` | 架构审查专家，检查 SOLID 原则和设计模式 |
| `code-reviewer` | 高级代码审查专家，关注配置更改和生产可靠性 |
| `search-specialist` | 网络搜索研究专家，多源验证 |
| `test-automator` | 测试自动化专家（单元/集成/端到端） |
| `debugger` | 调试专家，根本原因分析 |
| `codex-cli` | Codex CLI 代理，通过 codex exec 分析/修改代码 |

### 9.3 已安装技能（~/.claude/skills/）

**本地技能：**
- `find-skills` — 发现和安装技能
- `mcp-builder` — MCP 服务器构建工具
- `skill-creator` — 技能创建工具
- `frontend-design` — 前端设计技能
- `tdd-workflow` — 测试驱动开发工作流
- `webapp-testing` — Web 应用测试
- `zeus-simplify` — Zeus 框架代码简化

**Felo 系列（符号链接到外部 agents 技能）：**
- `felo-search` / `felo-slides` / `felo-superagent`
- `felo-web-fetch` / `felo-x-search` / `felo-youtube-subtitling`

**其他：**
- `agent-browser` / `electron` / `frontend-slides`

### 9.4 已启用插件

根据 `~/.claude/settings.json`：
- `csharp-lsp` / `typescript-lsp` / `clangd-lsp`（语言服务器）
- `code-review` / `code-simplifier` / `commit-commands`
- `Context7`（文档查询）
- `Superpowers`（高级工作流）
- `microsoft_docs_mcp`（微软文档）

---

## 10. 已知问题与社区反馈

### 10.1 自定义命令检测问题

| Issue | 版本 | 问题 |
|-------|------|------|
| [#31846](https://github.com/anthropics/claude-code/issues/31846) | v2.1.69+ | 自定义斜杠命令不再出现在自动完成中 |
| [#9518](https://github.com/anthropics/claude-code/issues/9518) | 早期版本 | Claude Code 不检测 `.claude/commands` 中的命令 |
| [#9926](https://github.com/anthropics/claude-code/issues/9926) | v2.0.22 | 命令加载失败 |
| [#13906](https://github.com/anthropics/claude-code/issues/13906) | v2.0.69 | macOS 上项目特定命令不加载 |

### 10.2 UI 交互问题

| Issue | 问题 |
|-------|------|
| [#11265](https://github.com/anthropics/claude-code/issues/11265) | 箭头键在自动完成菜单中被困，无法返回主输入 |
| [#32051](https://github.com/anthropics/claude-code/issues/32051) | 移动应用中斜杠命令不支持自动完成 |

### 10.3 关键观察

- 从 `.claude/commands/` 到 `.claude/skills/` 的**迁移过渡期**中出现了兼容性问题
- 自动完成菜单的**箭头键行为**在部分终端中存在 UX 问题
- 移动端和桌面端的**命令发现体验**不一致

---

## 11. 设计启示与参考价值

### 11.1 对 StarAgent 的参考点

#### 命令注册架构

```
StarAgent 可参考的模式：

1. 静态注册（内置命令）
   - 硬编码命令 → 确定性行为
   - 适用于：/help, /clear, /exit, /config

2. 文件驱动注册（自定义命令）
   - Markdown 文件 → Prompt 注入
   - 适用于：用户自定义工作流

3. 动态发现注册（插件/MCP）
   - 运行时发现 → 自动注册
   - 适用于：第三方集成
```

#### 输入框交互设计

```
核心要素：
├── "/" 触发命令菜单
├── 实时模糊过滤
├── 键盘导航（↑↓ + Tab + Enter）
├── 参数提示（argument-hint）
├── 分类展示（内置 | 技能 | 插件）
└── "@" 文件路径自动完成
```

#### 可扩展性设计

```
关键决策点：
├── 命令 vs 技能的边界
│   ├── 命令 = 系统操作（确定性）
│   └── 技能 = LLM 工作流（可变性）
├── 配置层次
│   ├── 用户级 > 项目级
│   └── 同名覆盖规则
└── 权限模型
    ├── 工具白名单（allowed-tools）
    └── 拒绝列表（deny 覆盖 allow）
```

### 11.2 值得借鉴的设计决策

1. **命令和技能分离**：系统操作用硬编码，工作流用 prompt 模板
2. **前置元数据（Frontmatter）**：YAML header 控制技能行为，正文是纯 prompt
3. **变量替换**：`$ARGUMENTS`、`$0` 等简单直观的参数传递
4. **动态注入**：`` !`command` `` 在 prompt 加载前执行 shell，注入实时数据
5. **上下文隔离**：`context: fork` 让技能在子代理中运行，不污染主对话
6. **双模触发**：技能既可用户手动调用，也可让 Claude 根据 description 自动调用

### 11.3 潜在改进方向

Claude Code 当前斜杠命令系统的不足（StarAgent 可以做得更好的地方）：

| 不足 | 可能的改进 |
|------|----------|
| 自动完成菜单箭头键行为不一致 | 更严格的键盘焦点管理 |
| 命令/技能两套系统并存造成混淆 | 统一为单一扩展点 |
| MCP 命令名称过长（`/mcp__server__prompt`） | 更友好的别名系统 |
| 缺少命令分组/分类展示 | 分组菜单（如 Sublime Text 的 Command Palette） |
| 无命令搜索历史 | 最近使用的命令优先展示 |
| 移动端自动完成缺失 | 统一跨平台体验 |

---

## 参考资源

- [Claude Code 官方斜杠命令文档](https://code.claude.com/docs/en/slash-commands)
- [Claude Code CLI 参考](https://code.claude.com/docs/en/cli-reference)
- [Claude Code 技能指南](https://code.claude.com/docs/en/skills)
- [Claude Code 钩子指南](https://code.claude.com/docs/en/hooks-guide)
- [Claude Code 插件文档](https://code.claude.com/docs/en/plugins)
- [Claude Code GitHub 仓库](https://github.com/anthropics/claude-code)
- [awesome-claude-code 精选资源](https://github.com/hesreallyhim/awesome-claude-code)
- [Claude Code 速查表](https://shipyard.build/blog/claude-code-cheat-sheet/)
- [Claude Code 功能指南](https://www.producttalk.org/how-to-use-claude-code-features/)
- [Essential Claude Code Skills and Commands](https://batsov.com/articles/2026/03/11/essential-claude-code-skills-and-commands/)
