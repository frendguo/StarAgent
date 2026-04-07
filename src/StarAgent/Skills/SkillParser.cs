using System.Text.RegularExpressions;

namespace StarAgent.Skills;

public class SkillParser : ISkillParser
{
    private static readonly Regex FrontmatterRegex = new(
        @"^---\s*\r?\n(.*?)\r?\n---\s*\r?\n(.*)",
        RegexOptions.Singleline | RegexOptions.Compiled);

    public ParsedSkillFile Parse(string content)
    {
        var match = FrontmatterRegex.Match(content);
        if (!match.Success)
            throw new FormatException("Invalid SKILL.md: missing YAML frontmatter.");

        var yamlSection = match.Groups[1].Value;
        var body = match.Groups[2].Value;

        var fields = ParseYamlLines(yamlSection);
        return MapToParsedFile(fields, body);
    }

    public ParsedSkillFile ParseFrontmatterOnly(StreamReader reader)
    {
        var firstLine = reader.ReadLine();
        if (firstLine?.Trim() != "---")
            throw new FormatException("Missing opening ---");

        var yamlLines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Trim() == "---") break;
            yamlLines.Add(line);
        }

        var fields = ParseYamlLines(string.Join("\n", yamlLines));
        return MapToParsedFile(fields, body: "");
    }

    private static Dictionary<string, string> ParseYamlLines(string yamlSection)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in yamlSection.Split(["\r\n", "\n"], StringSplitOptions.None))
        {
            var separatorIndex = line.IndexOf(": ", StringComparison.Ordinal);
            if (separatorIndex <= 0) continue;
            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 2)..].Trim().Trim('"', '\'');
            fields[key] = value;
        }
        return fields;
    }

    private static ParsedSkillFile MapToParsedFile(Dictionary<string, string> fields, string body)
    {
        if (!fields.TryGetValue("name", out var name) || string.IsNullOrWhiteSpace(name))
            throw new FormatException("SKILL.md missing required 'name' field.");
        if (!fields.TryGetValue("description", out var desc) || string.IsNullOrWhiteSpace(desc))
            throw new FormatException("SKILL.md missing required 'description' field.");

        var knownKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "name", "description", "disable-model-invocation",
            "user-invocable", "argument-hint", "shell", "version"
        };
        var extras = fields
            .Where(kv => !knownKeys.Contains(kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value);

        return new ParsedSkillFile
        {
            Name = name,
            Description = desc,
            DisableModelInvocation = fields.GetValueOrDefault("disable-model-invocation") is "true",
            UserInvocable = fields.GetValueOrDefault("user-invocable") is not "false",
            ArgumentHint = fields.GetValueOrDefault("argument-hint"),
            Shell = fields.GetValueOrDefault("shell"),
            Version = fields.GetValueOrDefault("version"),
            ExtraFields = extras.Count > 0 ? extras : null,
            Body = body
        };
    }
}
