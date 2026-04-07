# StarAgent Skill 系统实现任务清单

> 基于 `docs/skills/plan.md` v1.1 评审修订版
> 创建日期：2026-03-30
> 状态：已完成

---

## Phase 0: 基础设施准备

### 0.1 数据模型定义
- [x] 创建 `src/StarAgent/Skills/` 目录
- [x] 实现 `SkillSource` 枚举（BuiltIn=0, User=1, Project=2）
- [x] 实现 `SkillMetadata` record（Name, Description, DisableModelInvocation, UserInvocable, ArgumentHint, Shell, Version, Source, FilePath, RawContent, ExtraFields）
- [x] 实现 `ParsedSkillFile` record（解析中间类型，不含 Source/FilePath 等运行时字段）
- [x] 单元测试：验证 record 的默认值（UserInvocable=true, DisableModelInvocation=false）

### 0.2 Shell 执行器提取（IShellExecutor）
- [x] 创建 `src/StarAgent/Tools/IShellExecutor.cs` 接口 + `ShellResult` record
- [x] 创建 `src/StarAgent/Tools/PowerShellExecutor.cs` 实现（从 ExecutePowerShellTool 提取）
  - [x] -EncodedCommand（Base64）传递命令
  - [x] 并发读取 stdout/stderr 避免 pipe buffer 死锁
  - [x] 超时后 Kill(entireProcessTree: true)
- [x] 重构 `ExecutePowerShellTool` 改用 `IShellExecutor`（确保行为不变）
- [x] 单元测试：PowerShellExecutor 正常执行、超时处理、错误输出
- [x] 回归测试：确认 ExecutePowerShellTool 重构后现有测试全部通过

### 0.3 配置系统
- [x] 创建 `SkillsOptions` 类（Enabled, ProjectSkillsPath, ShellTimeout, MaxSystemPromptSkills, MaxDescriptionLength）
- [x] 在 `appsettings.json` 中增加 `Skills` 配置节
- [x] 单元测试：验证默认值（Enabled=true, ShellTimeout=10, MaxSystemPromptSkills=20, MaxDescriptionLength=256）

---

## Phase 1: P0 核心功能 — SKILL.md 解析

### 1.1 ISkillParser 接口
- [x] 创建 `src/StarAgent/Skills/ISkillParser.cs`
  - `Parse(string content) → ParsedSkillFile`
  - `ParseFrontmatterOnly(StreamReader reader) → ParsedSkillFile`

### 1.2 SkillParser 实现
- [x] 创建 `src/StarAgent/Skills/SkillParser.cs`
- [x] 实现 frontmatter 正则解析（`^---\s*\r?\n(.*?)\r?\n---\s*\r?\n(.*)`，Singleline+Compiled）
- [x] 实现 `ParseYamlLines`：按 `": "`（冒号+空格）分隔，兼容 URL 中的冒号
- [x] 实现 `MapToParsedFile`：
  - 必需字段验证（name, description 缺失时抛 FormatException）
  - 布尔值仅识别 `true` / `false`
  - 未识别字段收集到 ExtraFields
- [x] 实现 `ParseFrontmatterOnly`（StreamReader 逐行读取，遇到第二个 `---` 停止）
- [x] 单元测试覆盖：
  - [x] 正常解析（LF 换行）
  - [x] 正常解析（CRLF 换行）
  - [x] 缺少 frontmatter → FormatException
  - [x] 缺少 name 字段 → FormatException
  - [x] 缺少 description 字段 → FormatException
  - [x] 空 body（frontmatter 后无内容）
  - [x] 未知字段保留到 ExtraFields（如 license, compatibility）
  - [x] description 包含冒号的场景
  - [x] 值带引号（单引号/双引号）能正确去除

---

## Phase 2: P0 核心功能 — Skill 发现与注册

### 2.1 ISkillRegistry 接口
- [x] 创建 `src/StarAgent/Skills/ISkillRegistry.cs`
  - `ScanDirectory(string directory, SkillSource source)`
  - `RegisterBuiltIn(string name, string description, string body)`
  - `GetAll() → IReadOnlyList<SkillMetadata>`
  - `FindByName(string name) → SkillMetadata?`
  - `LoadBody(string name) → string?`

### 2.2 SkillRegistry 实现
- [x] 创建 `src/StarAgent/Skills/SkillRegistry.cs`
- [x] 实现 `ScanDirectory`：
  - 遍历子目录，检查 SKILL.md 是否存在
  - 通过 `ISkillParser.ParseFrontmatterOnly` 加载元数据
  - 优先级覆盖：比较 SkillSource 数值，数值大的优先
  - 解析异常捕获并记日志，不中断扫描
- [x] 实现 `RegisterBuiltIn`：内嵌 Skill 通过 RawContent 存储
- [x] 实现 `LoadBody`：
  - 内嵌 Skill → 从 RawContent 返回
  - 文件系统 Skill → 从 FilePath 读取，通过 Parser.Parse 提取 body
  - IO 异常返回 null + 日志
- [x] 实现 `GetAll` / `FindByName`（大小写不敏感）
- [x] 单元测试覆盖：
  - [x] 扫描包含多个 Skill 的目录
  - [x] 目录不存在 → 静默返回
  - [x] 优先级覆盖：Project > User > BuiltIn（不依赖扫描顺序）
  - [x] FindByName 大小写不敏感
  - [x] RegisterBuiltIn 正常注册和加载
  - [x] LoadBody 文件读取失败 → 返回 null
  - [x] SKILL.md 解析失败 → 跳过并记日志

---

## Phase 3: P0 核心功能 — 参数替换 + /command 调用

### 3.1 ISkillRenderer 接口 + 实现（参数替换部分）
- [x] 创建 `src/StarAgent/Skills/ISkillRenderer.cs`
- [x] 创建 `src/StarAgent/Skills/SkillRenderer.cs`
- [x] 实现 `ReplaceArguments`：
  - 先替换 `$ARGUMENTS[N]`（带索引，避免被整体替换覆盖）
  - 再替换 `$ARGUMENTS`（整体参数）
  - 索引越界返回空字符串
- [x] 单元测试覆盖：
  - [x] 0 个参数（$ARGUMENTS 替换为空）
  - [x] 1 个参数
  - [x] 多个参数
  - [x] $ARGUMENTS[N] 索引越界 → 空字符串
  - [x] $ARGUMENTS[0] 和 $ARGUMENTS 共存场景

### 3.2 AgentLoop 集成 — ProcessUserInput
- [x] 在 AgentLoop 构造函数新增可空参数 `ISkillRegistry?` 和 `ISkillRenderer?`（默认 null）
- [x] 实现 `ProcessUserInput` 方法：
  - 普通输入 → 原样返回
  - `/help` → ShowSkillHelp() → 返回 null
  - `/skills` → ListSkills() → 返回 null
  - `/skill-name` → 查找 Skill → 渲染 → 返回 `[Skill: name]\n\n{rendered}`
  - 未知 /command → 警告 → 返回 null
  - UserInvocable=false → 警告 → 返回 null
- [x] 将 AgentLoop 主循环改用 ProcessUserInput 统一处理输入
- [x] 单元测试覆盖：
  - [x] 普通文本 pass-through
  - [x] /skills 和 /help 命令
  - [x] 有效 Skill 调用
  - [x] 未知命令提示
  - [x] UserInvocable=false 拦截
  - [x] Skill 内容加载失败提示

### 3.3 IAgentOutputRenderer 扩展
- [x] 定义 `SkillTrigger` 枚举（User, Agent）
- [x] 新增 `OnSkillActivated(string skillName, SkillTrigger trigger)` 回调（默认空实现）
- [x] 新增 `OnShellPreprocess(string command)` 回调（默认空实现）
- [x] 在 SpectreRenderer 中实现这两个回调的展示逻辑

### 3.4 Program.cs 集成
- [x] 读取 SkillsOptions 配置
- [x] 条件创建 SkillParser、SkillRenderer、SkillRegistry
- [x] 扫描项目级和用户级 Skill 目录
- [x] 将 SkillRegistry 和 SkillRenderer 传入 AgentLoop
- [x] 启动日志：输出加载的 Skill 数量
- [x] 回归测试：Skills.Enabled=false 时行为与修改前一致

### 3.5 P0 集成验证
- [x] 创建测试用 SKILL.md（放在临时目录）
- [x] 集成测试：用户 `/command` 调用 → Skill 内容被正确注入为 UserMessage
- [x] 集成测试：参数传递 `/review src/` → `$ARGUMENTS` 被替换
- [x] 集成测试：优先级覆盖 → 项目级覆盖用户级同名 Skill
- [x] 手动验证：现有功能无回归

---

## Phase 4: P1 功能 — Agent 自动发现

### 4.1 SkillPromptBuilder
- [x] 创建 `src/StarAgent/Skills/SkillPromptBuilder.cs`（静态类）
- [x] 实现 `Build(IReadOnlyList<SkillMetadata> skills, int maxCount = 20)`
  - 仅包含 DisableModelInvocation == false 的 Skill
  - Description 截断至 maxDescriptionLength 字符
  - 超过 maxCount 的 Skill 不列出
  - 列表为空时返回空字符串
- [x] 单元测试覆盖：
  - [x] 空列表 → 空字符串
  - [x] 正常列表生成格式正确
  - [x] 超过 maxCount → 截断
  - [x] DisableModelInvocation=true 的 Skill 被排除
  - [x] Description 超长截断

### 4.2 ActivateSkillTool
- [x] 创建 `src/StarAgent/Skills/ActivateSkillTool.cs`（实现 ITool）
  - Name: "activate_skill"
  - ParameterSchema: name(required) + arguments(optional)
  - 使用 `.RootElement.Clone()` 避免 JsonDocument 内存泄漏
- [x] 实现 ExecuteAsync：
  - Skill 不存在 → IsError
  - DisableModelInvocation → IsError + 提示用户手动调用
  - 正常激活 → 渲染内容 → 返回指令性前缀 + 渲染结果
- [x] 在 Program.cs 中注册 ActivateSkillTool
- [x] AgentLoop 动态生成 System Prompt（每次请求时追加 SkillPromptBuilder.Build）
- [x] 单元测试覆盖：
  - [x] 正常激活 Skill
  - [x] Skill 不存在 → 错误
  - [x] DisableModelInvocation 拦截
  - [x] 带参数激活
- [x] 集成测试：LLM 返回 activate_skill 工具调用 → 内容作为 ToolResult 返回

---

## Phase 5: P1 功能 — Shell 预处理

### 5.1 SkillRenderer Shell 执行
- [x] 在 SkillRenderer 中实现 `ExecuteShellCommands`
  - 匹配 `` !`command` `` 模式
  - 从后向前替换，保持索引正确
  - 通过 IShellExecutor 执行，超时/错误替换为提示文本
  - 通过 OnShellPreprocess 回调通知 UI
- [x] 实现完整 RenderAsync 管线：参数替换 → Shell 预处理
- [x] 单元测试覆盖（mock IShellExecutor）：
  - [x] 正常执行替换
  - [x] 多个 Shell 命令
  - [x] Shell 超时 → `[Shell timeout: command]`
  - [x] Shell 错误 → `[Shell error (exit N): stderr]`
  - [x] 无 Shell 命令 → body 不变
  - [x] 渲染管线顺序：参数替换在 Shell 执行之前

### 5.2 Shell 字段识别
- [x] SkillRenderer 识别 SkillMetadata.Shell 字段
- [x] `shell: bash` 且环境不支持时 → 渲染阶段给出明确警告文本
- [x] 单元测试：bash shell 在 Windows 环境的警告

---

## Phase 6: P1 功能 — 标准兼容性验证

### 6.1 社区 Skill 兼容性
- [x] 用 Claude Code 官方 Skill 仓库中的 SKILL.md 作为测试数据
- [x] 验证宽容解析：未知字段不报错，保存到 ExtraFields
- [x] 验证包含 license、compatibility、metadata 等标准可选字段的 Skill 能正确加载

---

## Phase 7: P2+ 未来增强（本期不实现，仅记录扩展点）

> 以下任务为未来版本预留，当前阶段仅确保接口设计兼容。

- [ ] 项目级 Skill 首次使用信任确认弹窗
- [ ] Shell 命令白名单机制
- [ ] `allowed-tools` 字段限制 Skill 可用工具集
- [ ] 子代理隔离（`context: fork`）
- [ ] 文件注入 `@{path}` 语法
- [ ] 远程安装（从 Git 仓库下载 Skill）
- [ ] `/skill-create` 脚手架命令
- [ ] Token 预算控制
- [ ] Skill 上下文释放（长对话清理）
- [ ] Skill 启用/禁用（配置文件标记）
- [ ] 运行时热加载（ConcurrentDictionary）

---

## 依赖关系

```
Phase 0（基础设施）
  ├── 0.1 数据模型 ← 无依赖
  ├── 0.2 IShellExecutor ← 无依赖
  └── 0.3 配置系统 ← 无依赖

Phase 1（解析器）← 依赖 0.1
  └── 1.1 + 1.2 ISkillParser

Phase 2（注册表）← 依赖 0.1 + 1.x
  └── 2.1 + 2.2 ISkillRegistry

Phase 3（/command 调用）← 依赖 0.x + 1.x + 2.x
  ├── 3.1 ISkillRenderer（参数替换）← 依赖 0.2
  ├── 3.2 AgentLoop 集成 ← 依赖 2.x + 3.1
  ├── 3.3 Renderer 扩展 ← 无依赖
  ├── 3.4 Program.cs ← 依赖 3.2 + 3.3
  └── 3.5 P0 集成验证 ← 依赖 3.4

Phase 4（Agent 自动发现）← 依赖 Phase 3
  ├── 4.1 SkillPromptBuilder ← 依赖 0.1
  └── 4.2 ActivateSkillTool ← 依赖 2.x + 3.1

Phase 5（Shell 预处理）← 依赖 0.2 + 3.1
  ├── 5.1 Shell 执行 ← 依赖 0.2
  └── 5.2 Shell 字段识别

Phase 6（兼容性验证）← 依赖 Phase 1 + 2
```

---

## 验收标准

- [x] `dotnet build` 无错误无警告（仅保留既有的 NU1510 NuGet 警告）
- [x] `dotnet test` 全部通过（242 个测试：214 单元 + 28 集成）
- [x] 现有功能无回归（Skills.Enabled=false 或 SkillRegistry=null 时行为不变）
- [x] 用户可通过 `/skills` 查看已注册 Skill
- [x] 用户可通过 `/skill-name [args]` 调用 Skill 并看到渲染后的内容注入对话
- [x] Agent 可通过 `activate_skill` 工具自动触发 Skill
- [x] Shell 预处理命令在 UI 中可见（可审计）
- [x] 无新增 NuGet 依赖
