using System.Text;
using Microsoft.Extensions.Logging;

namespace StarAgent.Skills;

public class SkillRegistry : ISkillRegistry
{
    private readonly Dictionary<string, SkillMetadata> _skills = new(StringComparer.OrdinalIgnoreCase);
    private readonly ISkillParser _parser;
    private readonly ILogger<SkillRegistry> _logger;

    public SkillRegistry(ISkillParser parser, ILogger<SkillRegistry> logger)
    {
        _parser = parser;
        _logger = logger;
    }

    public void ScanDirectory(string directory, SkillSource source)
    {
        if (!Directory.Exists(directory))
        {
            _logger.LogDebug("Skills directory does not exist, skipping: {Directory}", directory);
            return;
        }

        foreach (var skillDir in Directory.GetDirectories(directory))
        {
            var skillMdPath = Path.Combine(skillDir, "SKILL.md");
            if (!File.Exists(skillMdPath)) continue;

            try
            {
                using var reader = new StreamReader(skillMdPath, Encoding.UTF8);
                var parsed = _parser.ParseFrontmatterOnly(reader);

                var metadata = new SkillMetadata
                {
                    Name = parsed.Name,
                    Description = parsed.Description,
                    DisableModelInvocation = parsed.DisableModelInvocation,
                    UserInvocable = parsed.UserInvocable,
                    ArgumentHint = parsed.ArgumentHint,
                    Shell = parsed.Shell,
                    Version = parsed.Version,
                    ExtraFields = parsed.ExtraFields,
                    Source = source,
                    FilePath = skillMdPath
                };

                if (_skills.TryGetValue(metadata.Name, out var existing)
                    && existing.Source >= source)
                {
                    _logger.LogDebug(
                        "Skipping {Name} from {Source} (existing {ExistingSource} has higher priority)",
                        metadata.Name, source, existing.Source);
                    continue;
                }

                _skills[metadata.Name] = metadata;
                _logger.LogDebug("Registered skill {Name} from {Source}: {Path}",
                    metadata.Name, source, skillMdPath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to parse SKILL.md: {Path}", skillMdPath);
            }
        }
    }

    public void RegisterBuiltIn(string name, string description, string body)
    {
        var metadata = new SkillMetadata
        {
            Name = name,
            Description = description,
            Source = SkillSource.BuiltIn,
            RawContent = body
        };

        if (_skills.TryGetValue(name, out var existing) && existing.Source >= SkillSource.BuiltIn)
        {
            return;
        }

        _skills[name] = metadata;
    }

    public string? LoadBody(string name)
    {
        if (!_skills.TryGetValue(name, out var metadata)) return null;

        if (metadata.RawContent is not null)
            return metadata.RawContent;

        if (metadata.FilePath is null) return null;

        try
        {
            var content = File.ReadAllText(metadata.FilePath, Encoding.UTF8);
            var parsed = _parser.Parse(content);
            return parsed.Body;
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Failed to load Skill content: {Path}", metadata.FilePath);
            return null;
        }
    }

    public IReadOnlyList<SkillMetadata> GetAll() => _skills.Values.ToList();

    public SkillMetadata? FindByName(string name) =>
        _skills.TryGetValue(name, out var skill) ? skill : null;
}
