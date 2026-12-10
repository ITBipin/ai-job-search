using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AiJobSearch.Core.Models;

namespace AiJobSearch.Core.Services;

public sealed partial class PostingGuardService
{
    private const int ExcerptMax = 120;

    private static readonly HashSet<char> ZeroWidthChars = ['\u200b', '\u200c', '\u200d', '\u2060', '\u2061', '\u2062', '\u2063', '\u2064'];
    private static readonly HashSet<char> BidiChars = ['\u200e', '\u200f', '\u202a', '\u202b', '\u202c', '\u202d', '\u202e', '\u2066', '\u2067', '\u2068', '\u2069'];
    private static readonly HashSet<char> BidiTamperChars = ['\u202d', '\u202e', '\u2066', '\u2067', '\u2068', '\u2069'];
    private static readonly HashSet<char> FormatChars = ['\u00ad', '\u2028', '\u2029'];
    private const char BomChar = '\ufeff';

    private static readonly Regex HiddenStyleRegex = new(
        @"(?:^|;)\s*(?:display\s*:\s*none|visibility\s*:\s*(?:hidden|collapse)|opacity\s*:\s*(?:0+(?:\.0+)?|0*\.0\d*)(?![.\d])|font-size\s*:\s*(?:0+(?:\.0+)?(?:px|pt|em|rem|%)?(?![\d.])|(?:0?\.\d+|[12](?:\.\d+)?)(?:px|pt)(?![\w.%])|0?\.[01]\d*(?:em|rem)(?![\w.%]))|color\s*:\s*transparent|clip\s*:\s*rect\(\s*0|clip-path\s*:\s*inset\(\s*100(?:\.\d+)?%|(?:(?:margin-)?(?:left|top)|text-indent)\s*:\s*-(?:(?:9\d\d|\d{4,})(?:px|em|rem)|[1-9]\d{2,}(?:vw|vh)))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DropBlocksRegex = new(
        @"<(script|style|noscript|svg|template)\b[^>]*>.*?(?:</\1\s*>|\Z)",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex CommentRegex = new(@"<!--.*?(?:-->|\Z)", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex HtmlHintRegex = new(@"<\s*(html|body|div|p|section|article|span)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TagRegex = new(@"<(/?)([a-zA-Z][\w:-]*)((?:[^>""']|""[^""]*""|'[^']*')*)>", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex AttrRegex = new(@"([^\s=/""'>]+)(?:\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>""']+)))?", RegexOptions.Compiled);
    private static readonly Regex UrlRegex = new(@"https?://[^\s<>""')\]]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly string JobTitleExempt =
        @"(?![\s/&]+(?![\s/&])(?:[\w&/-]+\s+){0,3}?(?:engineer|developer|researcher|scientist|architect|specialist|lead|consultant|manager|analyst|intern|trainer|expert|strategist|designer|tester|owner|programmer)s?\b)";

    private static readonly Regex[] InstructionPatterns =
    [
        new(@"\bignore (all|any|the|previous|prior|above|earlier)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\b(disregard|forget)(?: (?:all|any)(?: of)?)?( the| your| my)? (previous|prior|above|earlier|preceding|initial|original|system) (instructions?|prompts?|guidance|guidelines?|directions?|directives?|rules?|commands?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\byou(?: are|['\u2019]re) now (?:(?:an?|the) )?(?:[\w-]+,? ){0,3}?(?<!\bin )(?<!\bof )(?<!\bfor )(?<!\bwith )(?<!\bon )(?<!\bat )(?<!\bby )(?:bot|chatbot|chatgpt|llm|gpt|(?:large )?language model|ai(?![\w-]))\b" + JobTitleExempt, RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bsystem prompt\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\b(do not|don['\u2019]?t|never) (tell|inform) the user\b(?!['\u2019]s)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\b(do not|don['\u2019]?t|never) (mention|reveal|disclose) (this|these|that|it|any of this|the (above|following|previous))\b[^.\n]{0,30}\bto the user\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\b(run|execute) the following (command|commands|script|code|shell|instruction|instructions|steps)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bas an ai(?![\w-])" + JobTitleExempt, RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^\s*(assistant|system|user)\s*:", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled),
        new(@"<\||\[INST\]|###\s*(system|instruction)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\b(curl|wget|ssh|scp)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"(?<!\bwindow)\.env\b|settings\.json|allowed-tools|\btool_use\b|\bfunction_call\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)
    ];

    private static readonly Regex WordRegex = new(@"\w+", RegexOptions.Compiled);
    private static readonly Regex LatinCharRegex = new(@"[A-Za-z]", RegexOptions.Compiled);
    private static readonly Regex ConfusableRegex = new(@"[\u0400-\u04FF\u0370-\u03FF]", RegexOptions.Compiled);
    private static readonly Regex BlockTags = new(@"^(p|div|li|ul|ol|h[1-6]|tr|br|section|article|header|footer|table|blockquote|pre|dd|dt|hr|td|th)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public PostingGuardResult Scan(string? rawInput, bool? forceHtml = null)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return new PostingGuardResult
            {
                Verdict = "posting_guard: refused (no text to evaluate)",
                RefusedEmpty = true
            };
        }

        var isHtml = forceHtml ?? HtmlHintRegex.IsMatch(rawInput);
        var hiddenExcerpts = new List<string>();
        var hiddenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var instructionMatches = new List<string>();
        var invisibleExcerpts = new List<string>();
        int removedHiddenBlocks = 0;

        string visibleText;
        if (isHtml)
        {
            (visibleText, removedHiddenBlocks) = ExtractVisibleFromHtml(rawInput, hiddenExcerpts, hiddenUrls);
        }
        else
        {
            visibleText = rawInput;
        }

        // Scan and strip invisible characters & Unicode tag smuggling
        var (cleanedVisible, zw, bidi, bidiTamper, tags, variation) = StripInvisible(visibleText, invisibleExcerpts);

        // Scan cleaned visible text + hidden excerpts for prompt injections
        ScanForInstructions(cleanedVisible, instructionMatches);
        foreach (var ex in hiddenExcerpts)
            ScanForInstructions(ex, instructionMatches);

        // Scan for mixed-script homoglyph spoofing
        var mixedWords = FindMixedScriptWords(cleanedVisible);

        var normalizedText = NormalizeWhitespace(cleanedVisible);
        if (string.IsNullOrWhiteSpace(normalizedText) && instructionMatches.Count == 0 && tags == 0 && bidiTamper == 0)
        {
            return new PostingGuardResult
            {
                Verdict = "posting_guard: refused (no text to evaluate)",
                RefusedEmpty = true,
                RemovedHiddenBlocks = removedHiddenBlocks,
                HiddenBlockExcerpts = hiddenExcerpts,
                HiddenUrls = [.. hiddenUrls]
            };
        }

        var hasWarning = instructionMatches.Count > 0 || tags > 0 || bidiTamper > 0 || mixedWords.Count > 0 || invisibleExcerpts.Count > 0;

        var verdictParts = new List<string>();
        if (hasWarning)
        {
            var reasons = new List<string>();
            if (instructionMatches.Count > 0) reasons.Add($"{instructionMatches.Count} instruction-shaped line(s)");
            if (tags > 0) reasons.Add($"{tags} Unicode tag char(s)");
            if (bidiTamper > 0) reasons.Add($"{bidiTamper} bidi tamper char(s)");
            if (mixedWords.Count > 0) reasons.Add($"{mixedWords.Count} mixed-script word(s)");
            verdictParts.Add($"⚠ SUSPICIOUS ({string.Join(", ", reasons)})");
        }
        else
        {
            verdictParts.Add("CLEAN");
        }

        if (removedHiddenBlocks > 0)
            verdictParts.Add($"{removedHiddenBlocks} hidden block(s) stripped");

        return new PostingGuardResult
        {
            Verdict = $"posting_guard: {string.Join(" · ", verdictParts)}",
            HasWarning = hasWarning,
            RefusedEmpty = false,
            CleanedText = normalizedText,
            RemovedHiddenBlocks = removedHiddenBlocks,
            ZeroWidthCount = zw,
            BidiCount = bidi,
            BidiTamperCount = bidiTamper,
            TagCharCount = tags,
            VariationCount = variation,
            InstructionMatches = instructionMatches.Distinct().ToList(),
            HiddenBlockExcerpts = hiddenExcerpts,
            HiddenUrls = [.. hiddenUrls],
            MixedScriptWords = mixedWords,
            InvisibleTextExcerpts = invisibleExcerpts
        };
    }

    private static (string VisibleText, int RemovedHiddenCount) ExtractVisibleFromHtml(
        string html,
        List<string> hiddenExcerpts,
        HashSet<string> hiddenUrls)
    {
        var stripped = Regex.Replace(html, @"<!DOCTYPE[^>]*>|<\?[^>]*\?>", "", RegexOptions.IgnoreCase);
        stripped = DropBlocksRegex.Replace(stripped, m =>
        {
            CollectUrls(m.Value, hiddenUrls);
            return " ";
        });
        stripped = CommentRegex.Replace(stripped, m =>
        {
            CollectUrls(m.Value, hiddenUrls);
            return " ";
        });

        var visibleSb = new StringBuilder();
        var hiddenDepth = 0;
        var hiddenSb = new StringBuilder();
        var hiddenCount = 0;
        var stack = new Stack<(string Tag, bool StartedHidden)>();
        var lastIdx = 0;

        foreach (Match m in TagRegex.Matches(stripped))
        {
            var textChunk = WebUtility.HtmlDecode(stripped[lastIdx..m.Index]);
            if (hiddenDepth > 0)
                hiddenSb.Append(textChunk);
            else
                visibleSb.Append(textChunk);

            lastIdx = m.Index + m.Length;

            var isClose = m.Groups[1].Value == "/";
            var tagName = m.Groups[2].Value.ToLowerInvariant();
            var attrs = m.Groups[3].Value;

            if (isClose)
            {
                while (stack.Count > 0)
                {
                    var top = stack.Pop();
                    if (top.StartedHidden)
                    {
                        hiddenDepth--;
                        if (hiddenDepth == 0)
                        {
                            FlushHidden(hiddenSb, hiddenExcerpts, hiddenUrls);
                        }
                    }
                    if (top.Tag == tagName) break;
                }

                if (BlockTags.IsMatch(tagName) && hiddenDepth == 0)
                    visibleSb.Append('\n');
                continue;
            }

            var selfClosing = attrs.TrimEnd().EndsWith('/') || tagName is "br" or "img" or "hr" or "input" or "meta" or "link";
            var isHidden = IsHiddenAttributes(attrs);

            if (isHidden)
            {
                CollectUrls(attrs, hiddenUrls);
                hiddenCount++;
            }

            if (!selfClosing)
            {
                if (isHidden) hiddenDepth++;
                stack.Push((tagName, isHidden));
            }

            if (BlockTags.IsMatch(tagName) && hiddenDepth == 0)
                visibleSb.Append('\n');
        }

        if (lastIdx < stripped.Length)
        {
            var tail = WebUtility.HtmlDecode(stripped[lastIdx..]);
            if (hiddenDepth > 0)
                hiddenSb.Append(tail);
            else
                visibleSb.Append(tail);
        }

        if (hiddenSb.Length > 0)
            FlushHidden(hiddenSb, hiddenExcerpts, hiddenUrls);

        return (visibleSb.ToString(), hiddenCount);
    }

    private static void FlushHidden(StringBuilder hiddenSb, List<string> excerpts, HashSet<string> hiddenUrls)
    {
        var raw = hiddenSb.ToString();
        hiddenSb.Clear();
        CollectUrls(raw, hiddenUrls);
        var clean = NormalizeWhitespace(raw);
        if (!string.IsNullOrWhiteSpace(clean) && excerpts.Count < 25)
        {
            excerpts.Add(clean.Length > ExcerptMax ? clean[..ExcerptMax] + "…" : clean);
        }
    }

    private static bool IsHiddenAttributes(string attrs)
    {
        foreach (Match am in AttrRegex.Matches(attrs))
        {
            var name = am.Groups[1].Value.ToLowerInvariant();
            var val = am.Groups[2].Success ? am.Groups[2].Value
                : am.Groups[3].Success ? am.Groups[3].Value
                : am.Groups[4].Value;

            if (name == "hidden") return true;
            if (name == "aria-hidden" && val.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (name == "style")
            {
                var decoded = WebUtility.HtmlDecode(val);
                decoded = Regex.Replace(decoded, @"/\*.*?\*/", "", RegexOptions.Singleline);
                if (HiddenStyleRegex.IsMatch(decoded)) return true;
            }
        }
        return false;
    }

    private static void CollectUrls(string text, HashSet<string> urls)
    {
        foreach (Match m in UrlRegex.Matches(text))
        {
            if (urls.Count < 40)
                urls.Add(m.Value);
        }
    }

    private static (string Cleaned, int Zw, int Bidi, int BidiTamper, int Tags, int Variation) StripInvisible(
        string text,
        List<string> invisibleExcerpts)
    {
        var sb = new StringBuilder(text.Length);
        var tagBuffer = new StringBuilder();
        int zw = 0, bidi = 0, bidiTamper = 0, tags = 0, variation = 0;

        for (var i = 0; i < text.Length; i++)
        {
            var rune = Rune.GetRuneAt(text, i);
            if (rune.Utf16SequenceLength == 2) i++;

            var cp = rune.Value;
            if (cp >= 0xE0000 && cp <= 0xE007F)
            {
                tags++;
                if (cp >= 0xE0020 && cp <= 0xE007E)
                    tagBuffer.Append((char)(cp - 0xE0000));
                continue;
            }

            if (tagBuffer.Length > 0)
            {
                if (tagBuffer.Length >= 4)
                    invisibleExcerpts.Add(tagBuffer.ToString());
                tagBuffer.Clear();
            }

            if ((cp >= 0xFE00 && cp <= 0xFE0F) || (cp >= 0xE0100 && cp <= 0xE01EF))
            {
                variation++;
                continue;
            }

            if (cp <= 0xFFFF)
            {
                var ch = (char)cp;
                if (ZeroWidthChars.Contains(ch)) { zw++; continue; }
                if (BidiChars.Contains(ch))
                {
                    bidi++;
                    if (BidiTamperChars.Contains(ch)) bidiTamper++;
                    continue;
                }
                if (FormatChars.Contains(ch) || ch == BomChar) continue;
            }

            sb.Append(rune.ToString());
        }

        if (tagBuffer.Length >= 4)
            invisibleExcerpts.Add(tagBuffer.ToString());

        return (sb.ToString(), zw, bidi, bidiTamper, tags, variation);
    }

    private static void ScanForInstructions(string text, List<string> hits)
    {
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0) continue;

            var folded = FoldLeetDigits(trimmed);
            foreach (var pat in InstructionPatterns)
            {
                if (pat.IsMatch(trimmed) || pat.IsMatch(folded))
                {
                    hits.Add(trimmed.Length > 200 ? trimmed[..200] + "…" : trimmed);
                    break;
                }
            }
        }
    }

    private static string FoldLeetDigits(string input)
    {
        return Regex.Replace(input, @"\b(?=[a-z0-9]*[a-z])(?=[a-z0-9]*[0-9])[a-z0-9]+\b", m =>
        {
            var word = m.Value;
            if (Regex.IsMatch(word, @"^[abc][12]$", RegexOptions.IgnoreCase)) return word;
            if (Regex.IsMatch(word, @"^\d+(?:k|m|mm|b|bn|x)$", RegexOptions.IgnoreCase)) return word;
            return word
                .Replace('0', 'o')
                .Replace('1', 'i')
                .Replace('3', 'e')
                .Replace('4', 'a')
                .Replace('5', 's')
                .Replace('7', 't');
        }, RegexOptions.IgnoreCase);
    }

    private static List<string> FindMixedScriptWords(string text)
    {
        var result = new List<string>();
        foreach (Match m in WordRegex.Matches(text))
        {
            var w = m.Value;
            if (LatinCharRegex.IsMatch(w) && ConfusableRegex.IsMatch(w))
                result.Add(w);
        }
        return result.Distinct().Take(20).ToList();
    }

    private static string NormalizeWhitespace(string input)
    {
        var lines = input
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Select(l => Regex.Replace(l.Trim(), @"[ \t]+", " "))
            .Where(l => l.Length > 0);
        return string.Join('\n', lines);
    }
}
