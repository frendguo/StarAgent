using StarAgent.Skills;

namespace StarAgent.Tests.Skills;

/// <summary>
/// 使用类似 Claude Code 官方 Skill 仓库中的 SKILL.md 格式作为测试数据，
/// 验证解析器的宽容性和标准兼容性。
/// </summary>
public class SkillCompatibilityTests
{
    private readonly SkillParser _parser = new();

    [Fact]
    public void Parse_ClaudeCodeStyleSkill_WithUnknownFields()
    {
        var content = """
            ---
            name: code-review
            description: Code review a pull request
            license: MIT
            compatibility: claude-code
            metadata: v2
            ---
            # Code Review

            Review the pull request changes following these steps:
            1. Check code quality
            2. Check security issues
            """;

        var result = _parser.Parse(content);

        Assert.Equal("code-review", result.Name);
        Assert.Equal("Code review a pull request", result.Description);
        Assert.NotNull(result.ExtraFields);
        Assert.Equal("MIT", result.ExtraFields["license"]);
        Assert.Equal("claude-code", result.ExtraFields["compatibility"]);
        Assert.Equal("v2", result.ExtraFields["metadata"]);
        Assert.True(result.UserInvocable);
        Assert.False(result.DisableModelInvocation);
    }

    [Fact]
    public void Parse_SkillWithAllOptionalFields()
    {
        var content = """
            ---
            name: tdd-workflow
            description: 在编写新功能时使用此技能。强制执行测试驱动开发。
            disable-model-invocation: false
            user-invocable: true
            argument-hint: "[file-path]"
            shell: powershell
            version: 1.0.0
            ---
            # TDD Workflow

            Follow strict TDD:
            1. Write failing test
            2. Write minimal code
            3. Refactor
            """;

        var result = _parser.Parse(content);

        Assert.Equal("tdd-workflow", result.Name);
        Assert.Contains("测试驱动开发", result.Description);
        Assert.False(result.DisableModelInvocation);
        Assert.True(result.UserInvocable);
        Assert.Equal("[file-path]", result.ArgumentHint);
        Assert.Equal("powershell", result.Shell);
        Assert.Equal("1.0.0", result.Version);
    }

    [Fact]
    public void Parse_SkillWithShellCommands()
    {
        var content = """
            ---
            name: commit
            description: Create a git commit with conventional format
            ---
            Current changes:
            !`git diff --staged`

            Recent commits:
            !`git log --oneline -5`

            Create a commit following conventional format.
            """;

        var result = _parser.Parse(content);

        Assert.Equal("commit", result.Name);
        Assert.Contains("!`git diff --staged`", result.Body);
        Assert.Contains("!`git log --oneline -5`", result.Body);
    }

    [Fact]
    public void Parse_SkillWithArguments()
    {
        var content = """
            ---
            name: explain
            description: Explain code and its design
            argument-hint: "[file-path]"
            ---
            Explain the code at $ARGUMENTS:

            First file: $ARGUMENTS[0]
            """;

        var result = _parser.Parse(content);

        Assert.Contains("$ARGUMENTS", result.Body);
        Assert.Contains("$ARGUMENTS[0]", result.Body);
    }

    [Fact]
    public void Parse_SkillWithDisableModelInvocation()
    {
        var content = """
            ---
            name: deploy
            description: Deploy to production
            disable-model-invocation: true
            argument-hint: "[environment]"
            ---
            Deploy steps...
            """;

        var result = _parser.Parse(content);

        Assert.True(result.DisableModelInvocation);
        Assert.True(result.UserInvocable);
    }

    [Fact]
    public void Parse_SkillWithAgentOnly()
    {
        var content = """
            ---
            name: auto-format
            description: Automatically format code
            user-invocable: false
            ---
            Format the code...
            """;

        var result = _parser.Parse(content);

        Assert.False(result.UserInvocable);
        Assert.False(result.DisableModelInvocation);
    }

    [Fact]
    public void Parse_CommunitySkill_WithExtensiveMetadata()
    {
        var content = """
            ---
            name: security-audit
            description: Audit code for security vulnerabilities
            license: Apache-2.0
            compatibility: claude-code, codex-cli, gemini-cli
            author: community
            tags: security, audit, owasp
            min-version: 1.0
            ---
            # Security Audit

            Check OWASP top 10...
            """;

        var result = _parser.Parse(content);

        Assert.Equal("security-audit", result.Name);
        Assert.NotNull(result.ExtraFields);
        Assert.Contains("Apache-2.0", result.ExtraFields["license"]);
        Assert.Contains("community", result.ExtraFields["author"]);
        Assert.Contains("security, audit, owasp", result.ExtraFields["tags"]);
    }
}
