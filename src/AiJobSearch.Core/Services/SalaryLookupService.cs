using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AiJobSearch.Core.Models;

namespace AiJobSearch.Core.Services;

public sealed partial class SalaryLookupService
{
    private static readonly Dictionary<string, string> SpellingVariants = new()
    {
        ["ø"] = "o",
        ["æ"] = "ae",
        ["å"] = "aa",
        ["ö"] = "o",
        ["ä"] = "ae",
        ["ü"] = "u",
        ["þ"] = "th",
        ["ð"] = "d"
    };

    private static readonly Regex[] StripPatterns =
    [
        new(@"\ba/s\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\baps\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bi/s\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bp/s\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bk/s\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bivs\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bamba\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\ba\.m\.b\.a\.?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\(vg\)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\(.*?\)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bdanmark\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bdenmark\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bscandinavia\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bnordic\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bgroup\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bholding\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@",\s*.*$", RegexOptions.IgnoreCase | RegexOptions.Compiled)
    ];

    private readonly WorkspacePathResolver _paths;

    public SalaryLookupService(WorkspacePathResolver paths)
    {
        _paths = paths;
    }

    public bool DatasetExists() => File.Exists(_paths.SalaryDataPath);

    public async Task<SalaryDataset?> LoadAsync(CancellationToken ct = default)
    {
        if (!DatasetExists()) return null;
        var json = await File.ReadAllTextAsync(_paths.SalaryDataPath, Encoding.UTF8, ct);
        return System.Text.Json.JsonSerializer.Deserialize<SalaryDataset>(json);
    }

    public async Task SaveAsync(SalaryDataset dataset, CancellationToken ct = default)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(dataset, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true
        });
        await File.WriteAllTextAsync(_paths.SalaryDataPath, json + Environment.NewLine, new UTF8Encoding(false), ct);
    }

    public (List<string> Errors, List<string> Warnings) Validate(SalaryDataset? dataset)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        if (dataset is null)
        {
            errors.Add("salary_data.json is missing or invalid JSON.");
            return (errors, warnings);
        }

        if (double.IsNaN(dataset.Metadata.IndexBaseline) || double.IsInfinity(dataset.Metadata.IndexBaseline))
        {
            errors.Add("metadata.index_baseline must be a finite number.");
        }

        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < dataset.Companies.Count; i++)
        {
            var entry = dataset.Companies[i];
            if (string.IsNullOrWhiteSpace(entry.Company))
            {
                errors.Add($"companies[{i + 1}].company must be a non-empty string.");
            }
            else if (seen.TryGetValue(entry.Company, out var prevIdx))
            {
                warnings.Add($"Duplicate company name '{entry.Company}' (entries {prevIdx + 1} and {i + 1}).");
            }
            else
            {
                seen[entry.Company] = i;
            }
        }

        return (errors, warnings);
    }

    public async Task<List<SalaryMatchResult>> LookupAsync(
        string query,
        string? city = null,
        int minScore = 60,
        CancellationToken ct = default)
    {
        var dataset = await LoadAsync(ct);
        if (dataset is null || string.IsNullOrWhiteSpace(query))
            return [];

        var qNorm = Normalize(query);
        var qAng = Anglicize(qNorm);
        var qWords = ExtractCoreWords(query).ToHashSet(StringComparer.Ordinal);
        var qWordsAng = qWords.Select(Anglicize).ToHashSet(StringComparer.Ordinal);

        var matches = new List<SalaryMatchResult>();
        foreach (var entry in dataset.Companies)
        {
            if (!string.IsNullOrWhiteSpace(city))
            {
                var entryCity = entry.City ?? "";
                if (!entryCity.Contains(city, StringComparison.OrdinalIgnoreCase))
                    continue;
            }

            var score = MatchScore(qNorm, qAng, qWords, qWordsAng, entry.Company);
            if (score >= minScore)
            {
                matches.Add(new SalaryMatchResult(
                    entry.Company,
                    entry.City,
                    score,
                    entry.Categories,
                    dataset.Metadata.IndexBaseline,
                    dataset.Metadata.IndexLabel));
            }
        }

        return matches
            .OrderByDescending(m => m.MatchScore)
            .ThenBy(m => m.Company, StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToList();
    }

    public static string Normalize(string input)
    {
        var s = input.Normalize(NormalizationForm.FormC).ToLowerInvariant().Trim();
        foreach (var pat in StripPatterns)
        {
            s = pat.Replace(s, "");
        }

        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (char.IsLetterOrDigit(ch) ||
                cat is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }

    public static string Anglicize(string input)
    {
        var s = input.ToLowerInvariant();
        foreach (var (nordic, ascii) in SpellingVariants)
        {
            s = s.Replace(nordic, ascii, StringComparison.Ordinal);
        }

        var decomposed = s.Normalize(NormalizationForm.FormKD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString();
    }

    private static List<string> ExtractCoreWords(string input)
    {
        var s = input.Normalize(NormalizationForm.FormC).ToLowerInvariant();
        foreach (var pat in StripPatterns)
            s = pat.Replace(s, "");

        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (char.IsLetterOrDigit(ch) ||
                cat is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
            {
                sb.Append(ch);
            }
            else
            {
                sb.Append(' ');
            }
        }

        return sb.ToString()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length > 1)
            .ToList();
    }

    private static int MatchScore(
        string qNorm,
        string qAng,
        HashSet<string> qWords,
        HashSet<string> qWordsAng,
        string entryName)
    {
        var nNorm = Normalize(entryName);
        if (string.IsNullOrEmpty(qNorm) || string.IsNullOrEmpty(nNorm))
            return 0;

        if (qNorm == nNorm) return 100;

        if (nNorm.Contains(qNorm, StringComparison.Ordinal))
        {
            var ratio = (double)qNorm.Length / nNorm.Length;
            if (qNorm.Length > 4 || ratio >= 0.5 || ExtractCoreWords(entryName).Any(qWords.Contains))
                return 80 + (int)(ratio * 10);
        }

        if (qNorm.Contains(nNorm, StringComparison.Ordinal))
        {
            var ratio = (double)nNorm.Length / qNorm.Length;
            if (nNorm.Length > 4 || ratio >= 0.5)
                return 80 + (int)(ratio * 10);
        }

        var nAng = Anglicize(nNorm);
        if (qAng == nAng) return 85;

        if (nAng.Contains(qAng, StringComparison.Ordinal) || qAng.Contains(nAng, StringComparison.Ordinal))
        {
            var shorter = Math.Min(qAng.Length, nAng.Length);
            var longer = Math.Max(qAng.Length, nAng.Length);
            var ratio = (double)shorter / longer;
            if (shorter > 4 || ratio >= 0.5)
                return 75 + (int)(ratio * 8);
        }

        var nWords = ExtractCoreWords(entryName).ToHashSet(StringComparer.Ordinal);
        var nWordsAng = nWords.Select(Anglicize).ToHashSet(StringComparer.Ordinal);
        if (qWords.Count > 0 && nWords.Count > 0)
        {
            var overlap = qWords.Intersect(nWords).Count();
            var overlapAng = qWordsAng.Intersect(nWordsAng).Count();
            var best = Math.Max(overlap, overlapAng);
            if (best > 0)
            {
                var union = Math.Max(qWords.Union(nWords).Count(), 1);
                return 55 + (int)((double)best / union * 30);
            }
        }

        return 0;
    }
}
