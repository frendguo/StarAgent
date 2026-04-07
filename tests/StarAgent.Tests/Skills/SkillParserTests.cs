using System.Text;
using StarAgent.Skills;

namespace StarAgent.Tests.Skills;

public class SkillParserTests
{
    private readonly SkillParser _parser = new();

    [Fact]
    public void Parse_NormalContent_LF()
    {
        var content = "---\nname: code-review\ndescription: Review code changes\n---\n# Review\n\nCheck the code.";

        var result = _parser.Parse(content);

        Assert.Equal("code-review", result.Name);
        Assert.Equal("Review code changes", result.Description);
        Assert.Equal("# Review\n\nCheck the code.", result.Body);
        Assert.True(result.UserInvocable);
        Assert.False(result.DisableModelInvocation);
    }

    [Fact]
    public void Parse_NormalContent_CRLF()
    {
        var content = "---\r\nname: code-review\r\ndescription: Review code changes\r\n---\r\n# Review\r\n\r\nCheck the code.";

        var result = _parser.Parse(content);

        Assert.Equal("code-review", result.Name);
        Assert.Equal("Review code changes", result.Description);
        Assert.Contains("Check the code.", result.Body);
    }

    [Fact]
    public void Parse_MissingFrontmatter_ThrowsFormatException()
    {
        var content = "# No frontmatter here";

        var ex = Assert.Throws<FormatException>(() => _parser.Parse(content));
        Assert.Contains("missing YAML frontmatter", ex.Message);
    }

    [Fact]
    public void Parse_MissingName_ThrowsFormatException()
    {
        var content = "---\ndescription: Some description\n---\nBody";

        var ex = Assert.Throws<FormatException>(() => _parser.Parse(content));
        Assert.Contains("name", ex.Message);
    }

    [Fact]
    public void Parse_MissingDescription_ThrowsFormatException()
    {
        var content = "---\nname: test\n---\nBody";

        var ex = Assert.Throws<FormatException>(() => _parser.Parse(content));
        Assert.Contains("description", ex.Message);
    }

    [Fact]
    public void Parse_EmptyBody()
    {
        var content = "---\nname: test\ndescription: A test skill\n---\n";

        var result = _parser.Parse(content);

        Assert.Equal("test", result.Name);
        Assert.Equal("A test skill", result.Description);
        Assert.Equal("", result.Body);
    }

    [Fact]
    public void Parse_UnknownFields_PreservedInExtraFields()
    {
        var content = "---\nname: test\ndescription: A test\nlicense: MIT\ncompatibility: claude-code\n---\nBody";

        var result = _parser.Parse(content);

        Assert.NotNull(result.ExtraFields);
        Assert.Equal("MIT", result.ExtraFields["license"]);
        Assert.Equal("claude-code", result.ExtraFields["compatibility"]);
    }

    [Fact]
    public void Parse_DescriptionWithColon()
    {
        var content = "---\nname: test\ndescription: Check this: review all files\n---\nBody";

        var result = _parser.Parse(content);

        Assert.Equal("Check this: review all files", result.Description);
    }

    [Fact]
    public void Parse_ValuesWithQuotes_StripsQuotes()
    {
        var content = "---\nname: \"test-skill\"\ndescription: 'A test skill'\n---\nBody";

        var result = _parser.Parse(content);

        Assert.Equal("test-skill", result.Name);
        Assert.Equal("A test skill", result.Description);
    }

    [Fact]
    public void Parse_AllOptionalFields()
    {
        var content = "---\nname: deploy\ndescription: Deploy to prod\ndisable-model-invocation: true\nuser-invocable: false\nargument-hint: [environment]\nshell: bash\nversion: 1.0.0\n---\nDeploy steps";

        var result = _parser.Parse(content);

        Assert.Equal("deploy", result.Name);
        Assert.True(result.DisableModelInvocation);
        Assert.False(result.UserInvocable);
        Assert.Equal("[environment]", result.ArgumentHint);
        Assert.Equal("bash", result.Shell);
        Assert.Equal("1.0.0", result.Version);
    }

    [Fact]
    public void Parse_BooleanOnlyRecognizesTrueAndFalse()
    {
        var content = "---\nname: test\ndescription: test\ndisable-model-invocation: yes\n---\nBody";

        var result = _parser.Parse(content);

        // "yes" is not recognized as true
        Assert.False(result.DisableModelInvocation);
    }

    [Fact]
    public void Parse_NoExtraFields_ReturnsNull()
    {
        var content = "---\nname: test\ndescription: A test\n---\nBody";

        var result = _parser.Parse(content);

        Assert.Null(result.ExtraFields);
    }

    [Fact]
    public void ParseFrontmatterOnly_ReturnsMetadataWithEmptyBody()
    {
        var content = "---\nname: test\ndescription: A test skill\nshell: powershell\n---\n# Full body here\n\nLots of content...";
        using var reader = new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes(content)));

        var result = _parser.ParseFrontmatterOnly(reader);

        Assert.Equal("test", result.Name);
        Assert.Equal("A test skill", result.Description);
        Assert.Equal("powershell", result.Shell);
        Assert.Equal("", result.Body);
    }

    [Fact]
    public void ParseFrontmatterOnly_MissingOpening_ThrowsFormatException()
    {
        var content = "name: test\ndescription: test\n---\nBody";
        using var reader = new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes(content)));

        Assert.Throws<FormatException>(() => _parser.ParseFrontmatterOnly(reader));
    }

    [Fact]
    public void Parse_UrlInValue_NotSplitByColon()
    {
        var content = "---\nname: test\ndescription: Visit https://example.com for details\n---\nBody";

        var result = _parser.Parse(content);

        Assert.Equal("Visit https://example.com for details", result.Description);
    }
}
