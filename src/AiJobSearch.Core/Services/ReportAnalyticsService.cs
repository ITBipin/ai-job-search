using System.Globalization;
using System.Text.RegularExpressions;
using AiJobSearch.Core.Models;

namespace AiJobSearch.Core.Services;

public sealed class ReportAnalyticsService
{
    private readonly TrackerService _tracker;

    public ReportAnalyticsService(TrackerService tracker)
    {
        _tracker = tracker;
    }

    public async Task<DashboardReport> BuildDashboardAsync(CancellationToken ct = default)
    {
        var rows = await _tracker.LoadRowsAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.Today);

        var statusCounts = TrackerVocabulary.StatusBuckets.ToDictionary(b => b, _ => 0);
        var unknown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in rows)
        {
            statusCounts[r.Bucket] = statusCounts.GetValueOrDefault(r.Bucket) + 1;
            if (!TrackerVocabulary.AllStatuses.Contains(r.Status, StringComparer.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(r.Status))
            {
                unknown.Add(r.Status);
            }
        }

        var sent = rows.Where(r => r.Bucket != "Drafted").ToList();
        var funnel = new List<FunnelStep>
        {
            new("Applied", sent.Count),
            new("Interview", sent.Count(r => r.FurthestStageIndex >= 1)),
            new("Offer", sent.Count(r => r.FurthestStageIndex >= 5)),
            new("Hired", sent.Count(r => r.FurthestStageIndex >= 6))
        };

        var rejected = rows.Count(r => r.Status is "rejected" or "no_response");
        var finalCount = rows.Count(r => TrackerVocabulary.IsFinal(r.Status));

        var progressRate = funnel[0].Count > 0
            ? $"{Math.Round((double)funnel[1].Count / funnel[0].Count * 100)}%"
            : "n/a";
        var rejectionRate = finalCount > 0
            ? $"{Math.Round((double)rejected / finalCount * 100)}%"
            : "n/a";

        var sectors = sent
            .GroupBy(r => string.IsNullOrWhiteSpace(r.Sector) ? "Unspecified" : r.Sector.Trim())
            .Select(g => new LabelCount(g.Key, g.Count()))
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var channels = sent
            .GroupBy(r => string.IsNullOrWhiteSpace(r.Channel) ? "other" : r.Channel.Trim())
            .Select(g => new LabelCount(g.Key, g.Count()))
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var (unit, timeline) = BuildTimeline(sent, today);

        return new DashboardReport
        {
            Today = today.ToString("yyyy-MM-dd"),
            TotalApplications = rows.Count,
            TotalSent = sent.Count,
            ActiveCount = statusCounts["Active"],
            DraftedCount = statusCounts["Drafted"],
            InterviewCount = statusCounts["Interview"],
            OfferCount = statusCounts["Offer"],
            HiredCount = statusCounts["Hired"],
            ClosedCount = statusCounts["Rejected/Closed"],
            ProgressRate = progressRate,
            RejectionRate = rejectionRate,
            StatusCounts = statusCounts,
            Funnel = funnel,
            Sectors = sectors,
            Channels = channels,
            TimelineUnit = unit,
            Timeline = timeline,
            QuietFollowUps = rows.Where(r => r.NeedsFollowUp).OrderByDescending(r => r.DaysQuiet).ToList(),
            UrgentDeadlines = rows.Where(r => r.DeadlineUrgency != "none").OrderBy(r => r.Deadline).ToList(),
            Rows = rows,
            UnknownStatuses = unknown.OrderBy(x => x).ToList()
        };
    }

    private static (string Unit, List<TimelineBucket> Buckets) BuildTimeline(List<TrackerRow> sent, DateOnly today)
    {
        var parsed = new List<(DateOnly Day, string Precision)>();
        foreach (var r in sent)
        {
            var m = Regex.Match(r.Date.Trim(), @"^(\d{4})(?:[-/](\d{1,2})(?:[-/](\d{1,2}))?)?$");
            if (!m.Success) continue;
            var d = TrackerService.TryParseFlexibleDate(r.Date);
            if (d is null) continue;
            var precision = m.Groups[3].Success ? "day" : m.Groups[2].Success ? "month" : "year";
            parsed.Add((d.Value, precision));
        }

        if (parsed.Count == 0)
            return ("week", []);

        var days = parsed.Select(x => x.Day).ToList();
        var first = days.Min();
        var last = days.Max();
        var end = last > today ? last : today;

        if (parsed.All(p => p.Precision == "day") && (end.DayNumber - first.DayNumber) < 12 * 7)
        {
            var delta = ((int)first.DayOfWeek + 6) % 7; // Monday start
            var start = first.AddDays(-delta);
            var buckets = new List<TimelineBucket>();
            for (var wk = start; wk <= end; wk = wk.AddDays(7))
            {
                var nextWk = wk.AddDays(7);
                var count = days.Count(d => d >= wk && d < nextWk);
                buckets.Add(new TimelineBucket(wk.ToString("dd MMM", CultureInfo.InvariantCulture), wk.ToString("yyyy-MM-dd"), count));
            }
            return ("week", buckets);
        }

        if (parsed.All(p => p.Precision != "year"))
        {
            var buckets = new List<TimelineBucket>();
            var startYm = new DateOnly(first.Year, first.Month, 1);
            var endYm = new DateOnly(last.Year, last.Month, 1);
            for (var m = startYm; m <= endYm; m = m.AddMonths(1))
            {
                var count = days.Count(d => d.Year == m.Year && d.Month == m.Month);
                buckets.Add(new TimelineBucket(m.ToString("MMM yyyy", CultureInfo.InvariantCulture), m.ToString("yyyy-MM-dd"), count));
            }
            return ("month", buckets);
        }

        var yearBuckets = new List<TimelineBucket>();
        for (var y = first.Year; y <= last.Year; y++)
        {
            var count = days.Count(d => d.Year == y);
            yearBuckets.Add(new TimelineBucket(y.ToString(), $"{y}-01-01", count));
        }
        return ("year", yearBuckets);
    }
}
