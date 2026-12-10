using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AiJobSearch.Core.Services;

public static partial class JobKeyService
{
    public const int CompanyMax = 40;
    public const int TitleMax = 60;
    public const int HashLen = 6;

    private static readonly Dictionary<char, string> LatinFold = new()
    {
        ['ø'] = "o", ['Ø'] = "O",
        ['æ'] = "ae", ['Æ'] = "AE",
        ['œ'] = "oe", ['Œ'] = "OE",
        ['ß'] = "ss", ['ẞ'] = "SS",
        ['þ'] = "th", ['Þ'] = "TH",
        ['ð'] = "d", ['Ð'] = "D",
        ['đ'] = "d", ['Đ'] = "D",
        ['ł'] = "l", ['Ł'] = "L",
        ['ı'] = "i",
        ['ħ'] = "h", ['Ħ'] = "H",
        ['ĸ'] = "k",
        ['ŋ'] = "ng", ['Ŋ'] = "NG",
        ['ŧ'] = "t", ['Ŧ'] = "T"
    };

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.Compiled)]
    private static partial Regex NonSlugRegex();

    [GeneratedRegex(@"(\d{6,})", RegexOptions.Compiled)]
    private static partial Regex JobIdRegex();

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]*_[a-z0-9][a-z0-9-]*$", RegexOptions.Compiled)]
    private static partial Regex CanonicalRegex();

    public static string Slugify(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        var decomposed = text.Normalize(NormalizationForm.FormKD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (LatinFold.TryGetValue(ch, out var folded))
            {
                sb.Append(folded);
            }
            else if (ch < 128)
            {
                sb.Append(ch);
            }
        }

        var asciiOnly = sb.ToString()
            .Replace("+", "plus", StringComparison.Ordinal)
            .Replace("#", "sharp", StringComparison.Ordinal)
            .ToLowerInvariant();

        return NonSlugRegex().Replace(asciiOnly, "-").Trim('-');
    }

    private static bool LostLetters(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;

        foreach (var ch in text.Normalize(NormalizationForm.FormKD))
        {
            if (ch < 128 || !char.IsLetter(ch))
                continue;

            if (LatinFold.ContainsKey(ch))
                continue;

            // Check if character is outside Latin blocks
            if (!IsLatinLetter(ch))
                return true;
        }
        return false;
    }

    private static bool IsLatinLetter(char ch) =>
        (ch <= '\u024F') ||
        (ch >= '\u1E00' && ch <= '\u1EFF') ||
        (ch >= '\u2C60' && ch <= '\u2C7F') ||
        (ch >= '\uA720' && ch <= '\uA7FF');

    private static string Cap(string slug, int limit)
    {
        if (slug.Length <= limit) return slug;
        var digest = Sha1Hex(slug)[..HashLen];
        return $"{slug[..limit].TrimEnd('-')}-{digest}";
    }

    public static string MakeKey(string? company, string? title, string? url = "")
    {
        var companySlug = Cap(Slugify(company), CompanyMax);
        if (string.IsNullOrEmpty(companySlug) || LostLetters(company))
        {
            var name = (company ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormC);
            if (string.IsNullOrEmpty(name))
            {
                companySlug = "unknown-company";
            }
            else
            {
                var digest = Sha1Hex(name)[..HashLen];
                companySlug = string.IsNullOrEmpty(companySlug) ? $"company-{digest}" : $"{companySlug}-{digest}";
            }
        }

        var titleSlug = Cap(Slugify(title), TitleMax);
        if (string.IsNullOrEmpty(titleSlug) || LostLetters(title))
        {
            var fragment = titleSlug;
            var match = JobIdRegex().Match(url ?? "");
            if (match.Success)
            {
                titleSlug = string.IsNullOrEmpty(fragment) ? match.Groups[1].Value : $"{fragment}-{match.Groups[1].Value}";
            }
            else
            {
                var basisSource = !string.IsNullOrEmpty(title) ? title : (url ?? "");
                var basis = Slugify(basisSource.Normalize(NormalizationForm.FormKD));
                var digestBasis = !string.IsNullOrEmpty(url) ? url : (title ?? "");
                var digest = Sha1Hex(digestBasis)[..HashLen];
                titleSlug = !string.IsNullOrEmpty(fragment)
                    ? $"{fragment}-{digest}"
                    : (!string.IsNullOrEmpty(basis) ? basis : $"untitled-{digest}");
            }
        }

        return $"{companySlug}_{titleSlug}";
    }

    public static bool IsCanonical(string? key) =>
        !string.IsNullOrEmpty(key) && CanonicalRegex().IsMatch(key);

    public static string ArchiveFolderName(string? company, string? role)
    {
        var combined = $"{company ?? ""} {role ?? ""}".Normalize(NormalizationForm.FormC).ToLowerInvariant().Replace(' ', '_');
        var sb = new StringBuilder(combined.Length);
        foreach (var ch in combined)
        {
            if (char.IsLetterOrDigit(ch) || ch == '_')
                sb.Append(ch);
        }
        return Regex.Replace(sb.ToString(), "_+", "_").Trim('_');
    }

    public static string NormalizeForComparison(string? text)
    {
        var normalized = (text ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormC);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (char.IsLetterOrDigit(ch) || ch is '+' or '#' ||
                cat is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }

    private static string Sha1Hex(string input)
    {
        var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(bytes);
    }
}
