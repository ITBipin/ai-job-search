using System.Globalization;
using System.Text;
using System.Text.Json;
using AiJobSearch.Core.Models;

namespace AiJobSearch.Core.Services;

public sealed class ScrapeAndRankService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly WorkspacePathResolver _paths;
    private readonly TrackerService _tracker;

    public ScrapeAndRankService(WorkspacePathResolver paths, TrackerService tracker)
    {
        _paths = paths;
        _tracker = tracker;
    }

    public async Task<SeenJobsDocument> LoadAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_paths.SeenJobsPath))
            return new SeenJobsDocument();

        var json = await File.ReadAllTextAsync(_paths.SeenJobsPath, Encoding.UTF8, ct);
        if (string.IsNullOrWhiteSpace(json))
            return new SeenJobsDocument();

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind == JsonValueKind.Object &&
            doc.RootElement.TryGetProperty("seen", out var seenElem))
        {
            var seen = JsonSerializer.Deserialize<Dictionary<string, SeenJobEntry>>(seenElem.GetRawText(), JsonOpts)
                ?? new Dictionary<string, SeenJobEntry>();
            return new SeenJobsDocument { Seen = seen };
        }

        var legacy = JsonSerializer.Deserialize<Dictionary<string, SeenJobEntry>>(json, JsonOpts)
            ?? new Dictionary<string, SeenJobEntry>();
        return new SeenJobsDocument { Seen = legacy };
    }

    public async Task SaveAsync(SeenJobsDocument doc, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_paths.SeenJobsPath)!);
        var tmp = _paths.SeenJobsPath + ".tmp";
        var json = JsonSerializer.Serialize(doc, JsonOpts) + Environment.NewLine;
        await File.WriteAllTextAsync(tmp, json, new UTF8Encoding(false), ct);
        File.Move(tmp, _paths.SeenJobsPath, overwrite: true);
    }

    public async Task<List<JobCandidateDto>> GetJobsAsync(string? statusFilter = null, CancellationToken ct = default)
    {
        var doc = await LoadAsync(ct);
        var trackerRows = await _tracker.LoadRowsAsync(ct);
        var trackerPairs = trackerRows
            .Select(r => (JobKeyService.NormalizeForComparison(r.Company), JobKeyService.NormalizeForComparison(r.Role)))
            .ToHashSet();

        var today = DateOnly.FromDateTime(DateTime.Today);
        var list = new List<JobCandidateDto>();

        foreach (var (key, entry) in doc.Seen)
        {
            if (!string.IsNullOrWhiteSpace(statusFilter) &&
                !string.Equals(entry.Status, statusFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var pair = (JobKeyService.NormalizeForComparison(entry.Company), JobKeyService.NormalizeForComparison(entry.Title));
            var inTracker = trackerPairs.Contains(pair);

            var urgency = "none";
            if (!string.IsNullOrWhiteSpace(entry.Deadline) &&
                DateOnly.TryParseExact(entry.Deadline.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dl))
            {
                if (dl < today) urgency = "passed";
                else if (dl.DayNumber - today.DayNumber <= 7) urgency = "urgent";
            }

            list.Add(new JobCandidateDto(key, entry, inTracker, urgency));
        }

        return list
            .OrderByDescending(x => x.Entry.FitScore ?? -1)
            .ThenByDescending(x => x.Entry.FirstSeen ?? "")
            .ToList();
    }

    public async Task<StoreJobsResult> StoreJobsAsync(IEnumerable<SeenJobEntry> incoming, CancellationToken ct = default)
    {
        var doc = await LoadAsync(ct);
        var trackerRows = await _tracker.LoadRowsAsync(ct);
        var trackerPairs = trackerRows
            .Select(r => (JobKeyService.NormalizeForComparison(r.Company), JobKeyService.NormalizeForComparison(r.Role)))
            .ToHashSet();

        var existingUrls = doc.Seen.Values
            .Where(v => !string.IsNullOrWhiteSpace(v.Url))
            .Select(v => v.Url!.Trim().TrimEnd('/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var existingPairs = doc.Seen.Values
            .Select(v => (JobKeyService.NormalizeForComparison(v.Company), JobKeyService.NormalizeForComparison(v.Title)))
            .ToHashSet();

        var batchKeys = new HashSet<string>(StringComparer.Ordinal);
        var addedKeys = new List<string>();
        var invalidErrors = new List<string>();
        int added = 0, alreadySeen = 0, alreadyApplied = 0, repeatedInBatch = 0;

        var nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

        foreach (var job in incoming)
        {
            if (string.IsNullOrWhiteSpace(job.Title) || string.IsNullOrWhiteSpace(job.Url))
            {
                invalidErrors.Add("Job entry requires both title and url.");
                continue;
            }

            if (!Uri.TryCreate(job.Url.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                invalidErrors.Add($"Invalid posting URL: {job.Url}");
                continue;
            }

            var normUrl = job.Url.Trim().TrimEnd('/');
            var pair = (JobKeyService.NormalizeForComparison(job.Company), JobKeyService.NormalizeForComparison(job.Title));
            var key = JobKeyService.MakeKey(job.Company, job.Title, normUrl);

            if (doc.Seen.ContainsKey(key) || existingUrls.Contains(normUrl) || existingPairs.Contains(pair))
            {
                alreadySeen++;
                continue;
            }

            if (trackerPairs.Contains(pair))
            {
                alreadyApplied++;
                continue;
            }

            if (!batchKeys.Add(key))
            {
                repeatedInBatch++;
                continue;
            }

            job.Url = normUrl;
            job.Status = string.IsNullOrWhiteSpace(job.Status) ? "new" : job.Status;
            job.FirstSeen ??= nowIso;
            doc.Seen[key] = job;
            existingUrls.Add(normUrl);
            existingPairs.Add(pair);
            addedKeys.Add(key);
            added++;
        }

        if (added > 0)
            await SaveAsync(doc, ct);

        return new StoreJobsResult(added, alreadySeen, alreadyApplied, repeatedInBatch, invalidErrors, addedKeys);
    }

    public async Task<int> SweepExpiredAsync(CancellationToken ct = default)
    {
        var doc = await LoadAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var expired = 0;

        foreach (var entry in doc.Seen.Values)
        {
            if (string.Equals(entry.Status, "expired", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrWhiteSpace(entry.Deadline) &&
                DateOnly.TryParseExact(entry.Deadline.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dl) &&
                dl < today)
            {
                entry.Status = "expired";
                expired++;
            }
        }

        if (expired > 0)
            await SaveAsync(doc, ct);

        return expired;
    }

    public async Task<SeenJobEntry?> UpdateScoreAsync(string key, FitEvaluationResult eval, CancellationToken ct = default)
    {
        var doc = await LoadAsync(ct);
        if (!doc.Seen.TryGetValue(key, out var entry))
            return null;

        var vetoed = eval.EligibilityGate == "FAIL" || eval.LanguageGate == "FAIL" || eval.LocationVerdict == "FAIL";
        entry.Status = vetoed ? "vetoed" : "ranked";
        entry.TechnicalScore = eval.TechnicalScore;
        entry.ExperienceScore = eval.ExperienceScore;
        entry.BehavioralScore = eval.BehavioralScore;
        entry.CareerScore = eval.CareerScore;
        entry.FitScore = eval.OverallFitScore;
        entry.FitBand = eval.FitBand;
        entry.EligibilityGate = eval.EligibilityGate;
        entry.LanguageGate = eval.LanguageGate;
        entry.LanguageNote = eval.LanguageNote;
        entry.LocationVerdict = eval.LocationVerdict;
        entry.Strengths = eval.Strengths;
        entry.Gaps = eval.Gaps;
        entry.Summary = eval.Recommendation;
        entry.RankedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

        await SaveAsync(doc, ct);
        return entry;
    }

    public async Task<bool> DeleteJobAsync(string key, CancellationToken ct = default)
    {
        var doc = await LoadAsync(ct);
        if (!doc.Seen.Remove(key))
            return false;
        await SaveAsync(doc, ct);
        return true;
    }

    public static int ComputeWeightedFit(int technical, int experience, int behavioral, int career)
    {
        var score = technical * 0.30 + experience * 0.25 + behavioral * 0.15 + career * 0.30;
        return (int)Math.Round(Math.Clamp(score, 0, 100), MidpointRounding.AwayFromZero);
    }

    public static string FitBandFor(int score) => score switch
    {
        >= 75 => "Strong Fit",
        >= 60 => "Good Fit",
        >= 45 => "Moderate Fit",
        >= 30 => "Weak Fit",
        _ => "Poor Fit"
    };
}
