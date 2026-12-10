using System.Text;
using System.Text.RegularExpressions;
using AiJobSearch.Core.Models;

namespace AiJobSearch.Core.Services;

public sealed partial class ProfileAndTemplatesService
{
    private readonly WorkspacePathResolver _paths;

    public ProfileAndTemplatesService(WorkspacePathResolver paths)
    {
        _paths = paths;
    }

    public async Task<CandidateProfileDto> LoadProfileAsync(CancellationToken ct = default)
    {
        var raw = File.Exists(_paths.ClaudeMdPath)
            ? await File.ReadAllTextAsync(_paths.ClaudeMdPath, Encoding.UTF8, ct)
            : "";

        var skillFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(_paths.SkillAssistantDir))
        {
            foreach (var file in Directory.GetFiles(_paths.SkillAssistantDir, "*.md").OrderBy(f => f))
            {
                skillFiles[Path.GetFileName(file)] = await File.ReadAllTextAsync(file, Encoding.UTF8, ct);
            }
        }

        var dto = new CandidateProfileDto
        {
            Name = ExtractBoldField(raw, "Name"),
            Location = ExtractBoldField(raw, "Location"),
            CvLanguage = ExtractBoldField(raw, "CV language", "English"),
            Status = ExtractBoldField(raw, "Status"),
            LinkedInHeadline = ExtractBoldField(raw, "LinkedIn headline").Trim('"'),
            WorkAuthorization = ExtractBoldField(raw, "Work authorization"),
            PrimarySkills = ExtractBoldField(raw, "Primary"),
            SecondarySkills = ExtractBoldField(raw, "Secondary"),
            DomainExpertise = ExtractBoldField(raw, "Domain"),
            SoftwareTools = ExtractBoldField(raw, "Software"),
            Languages = ParseLanguagesTable(raw),
            ClaudeMdRaw = raw,
            SkillFiles = skillFiles
        };

        if (skillFiles.TryGetValue("04-job-evaluation.md", out var evalMd))
        {
            dto.PermitLimits = ExtractBoldField(evalMd, "Permit limits");
        }

        return dto;
    }

    public async Task SaveClaudeMdAsync(string content, CancellationToken ct = default)
    {
        await File.WriteAllTextAsync(_paths.ClaudeMdPath, content, new UTF8Encoding(false), ct);
    }

    public async Task SaveSkillFileAsync(string fileName, string content, CancellationToken ct = default)
    {
        if (fileName.Contains("..") || fileName.Contains('/') || fileName.Contains('\\') || !fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid skill file name", nameof(fileName));

        var path = _paths.ResolveSafe(".claude", "skills", "job-application-assistant", fileName);
        await File.WriteAllTextAsync(path, content, new UTF8Encoding(false), ct);
    }

    public async Task UpdateQuickFieldsAsync(CandidateProfileDto update, CancellationToken ct = default)
    {
        if (!File.Exists(_paths.ClaudeMdPath))
            return;

        var raw = await File.ReadAllTextAsync(_paths.ClaudeMdPath, Encoding.UTF8, ct);
        raw = ReplaceBoldField(raw, "Name", update.Name);
        raw = ReplaceBoldField(raw, "Location", update.Location);
        raw = ReplaceBoldField(raw, "CV language", update.CvLanguage);
        raw = ReplaceBoldField(raw, "Status", update.Status);
        raw = ReplaceBoldField(raw, "LinkedIn headline", $"\"{update.LinkedInHeadline}\"");
        raw = ReplaceBoldField(raw, "Work authorization", update.WorkAuthorization);
        raw = ReplaceBoldField(raw, "Primary", update.PrimarySkills);
        raw = ReplaceBoldField(raw, "Secondary", update.SecondarySkills);
        raw = ReplaceBoldField(raw, "Domain", update.DomainExpertise);
        raw = ReplaceBoldField(raw, "Software", update.SoftwareTools);

        await File.WriteAllTextAsync(_paths.ClaudeMdPath, raw, new UTF8Encoding(false), ct);
    }

    public List<object> ListTemplates()
    {
        var results = new List<object>();

        if (File.Exists(_paths.ResolveSafe("cv", "main_example.tex")))
            results.Add(new { kind = "cv", name = "default (moderncv)", path = "cv/main_example.tex", engine = "lualatex" });

        if (File.Exists(_paths.ResolveSafe("cover_letters", "cover_example.tex")))
            results.Add(new { kind = "cover_letter", name = "default (cover.cls)", path = "cover_letters/cover_example.tex", engine = "xelatex" });

        foreach (var kind in new[] { "cv", "cover_letters" })
        {
            var dir = Path.Combine(_paths.TemplatesDir, kind);
            if (!Directory.Exists(dir)) continue;
            foreach (var sub in Directory.GetDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                results.Add(new
                {
                    kind = kind == "cv" ? "cv" : "cover_letter",
                    name,
                    path = Path.GetRelativePath(_paths.RootPath, sub).Replace('\\', '/'),
                    engine = File.Exists(Path.Combine(sub, "TEMPLATE.md")) ? "custom" : "unknown"
                });
            }
        }

        return results;
    }

    private static string ExtractBoldField(string markdown, string fieldName, string fallback = "")
    {
        var m = Regex.Match(markdown, $@"^\s*-\s*\*\*{Regex.Escape(fieldName)}:\*\*\s*(.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (!m.Success) return fallback;
        var val = m.Groups[1].Value;
        val = Regex.Replace(val, @"<!--.*?-->", "").Trim();
        return val;
    }

    private static string ReplaceBoldField(string markdown, string fieldName, string value)
    {
        var pat = $@"(^\s*-\s*\*\*{Regex.Escape(fieldName)}:\*\*\s*)(.*)$";
        if (Regex.IsMatch(markdown, pat, RegexOptions.Multiline | RegexOptions.IgnoreCase))
        {
            return Regex.Replace(markdown, pat, m => m.Groups[1].Value + value, RegexOptions.Multiline | RegexOptions.IgnoreCase);
        }
        return markdown;
    }

    private static List<LanguageSkill> ParseLanguagesTable(string markdown)
    {
        var list = new List<LanguageSkill>();
        var m = Regex.Match(markdown, @"\|\s*Language\s*\|\s*Level\s*\|\s*\r?\n\|[-|\s]+\r?\n((?:\|[^\r\n]+\r?\n?)*)", RegexOptions.IgnoreCase);
        if (!m.Success) return list;

        foreach (var line in m.Groups[1].Value.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Trim().Trim('|').Split('|').Select(p => p.Trim()).ToArray();
            if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[0]))
            {
                list.Add(new LanguageSkill(parts[0], parts[1]));
            }
        }
        return list;
    }
}
