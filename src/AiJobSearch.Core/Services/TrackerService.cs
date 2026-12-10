using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AiJobSearch.Core.Models;

namespace AiJobSearch.Core.Services;

public sealed partial class TrackerService
{
    private readonly WorkspacePathResolver _paths;

    [GeneratedRegex(@"followed up (\d{4}-\d{2}-\d{2})", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex FollowedUpRegex();

    [GeneratedRegex(@"(\d{4}-\d{2}-\d{2})", RegexOptions.Compiled)]
    private static partial Regex AnyIsoDateRegex();

    [GeneratedRegex(@"^- \[( |x|X)\] (.+)$", RegexOptions.Multiline | RegexOptions.Compiled)]
    private static partial Regex ChecklistRegex();

    [GeneratedRegex(@"^## Interview stages reached[^\n]*\r?\n(.*?)(?=^## |\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.Compiled)]
    private static partial Regex StagesSectionRegex();

    private static readonly (int StageIndex, Regex Pattern)[] TickStages =
    [
        (5, new Regex(@"offer", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        (4, new Regex(@"final", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        (3, new Regex(@"case|assessment|presentation", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        (2, new Regex(@"technical", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        (1, new Regex(@"phone|screen|recruiter|interview", RegexOptions.IgnoreCase | RegexOptions.Compiled))
    ];

    public TrackerService(WorkspacePathResolver paths)
    {
        _paths = paths;
    }

    public async Task<List<TrackerRow>> LoadRowsAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_paths.TrackerCsvPath))
            return [];

        var content = await File.ReadAllTextAsync(_paths.TrackerCsvPath, new UTF8Encoding(true), ct);
        var records = ParseCsv(content);
        if (records.Count == 0)
            return [];

        var header = records[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        var colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Count; i++)
            colMap[header[i]] = i;

        var archives = LoadArchiveStages();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var rows = new List<TrackerRow>();

        for (var i = 1; i < records.Count; i++)
        {
            var raw = records[i];
            if (raw.All(string.IsNullOrWhiteSpace)) continue;

            string Get(string field) =>
                colMap.TryGetValue(field, out var idx) && idx < raw.Count ? raw[idx].Trim() : "";

            var row = new TrackerRow
            {
                RowIndex = i,
                Date = Get("date"),
                Company = Get("company"),
                Sector = Get("sector"),
                Role = Get("role"),
                RoleType = Get("role_type"),
                Channel = Get("channel"),
                Status = TrackerVocabulary.NormalizeStatus(Get("status")),
                ContactPerson = Get("contact_person"),
                FitRating = Get("fit_rating"),
                Notes = Get("notes"),
                CvFile = Get("cv_file"),
                CoverLetterFile = Get("cover_letter_file"),
                Source = Get("source"),
                Deadline = Get("deadline")
            };

            EnrichRow(row, archives, today);
            rows.Add(row);
        }

        return rows;
    }

    public async Task<TrackerRow> UpsertRowAsync(TrackerRow input, CancellationToken ct = default)
    {
        var rows = await LoadRowsAsync(ct);
        var existing = input.RowIndex > 0
            ? rows.FirstOrDefault(r => r.RowIndex == input.RowIndex)
            : rows.FirstOrDefault(r =>
                r.Company.Equals(input.Company, StringComparison.OrdinalIgnoreCase) &&
                r.Role.Equals(input.Role, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            existing.Date = string.IsNullOrWhiteSpace(input.Date) ? existing.Date : input.Date;
            existing.Company = input.Company;
            existing.Sector = input.Sector;
            existing.Role = input.Role;
            existing.RoleType = input.RoleType;
            existing.Channel = input.Channel;
            existing.Status = TrackerVocabulary.NormalizeStatus(input.Status);
            existing.ContactPerson = input.ContactPerson;
            existing.FitRating = input.FitRating;
            existing.Notes = input.Notes;
            existing.CvFile = input.CvFile;
            existing.CoverLetterFile = input.CoverLetterFile;
            existing.Source = input.Source;
            existing.Deadline = input.Deadline;
        }
        else
        {
            var newRow = new TrackerRow
            {
                RowIndex = rows.Count + 1,
                Date = string.IsNullOrWhiteSpace(input.Date) ? DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd") : input.Date,
                Company = input.Company,
                Sector = input.Sector,
                Role = input.Role,
                RoleType = input.RoleType,
                Channel = input.Channel,
                Status = TrackerVocabulary.NormalizeStatus(input.Status),
                ContactPerson = input.ContactPerson,
                FitRating = input.FitRating,
                Notes = input.Notes,
                CvFile = input.CvFile,
                CoverLetterFile = input.CoverLetterFile,
                Source = input.Source,
                Deadline = input.Deadline
            };
            rows.Add(newRow);
            existing = newRow;
        }

        await SaveRowsAsync(rows, ct);
        var refreshed = await LoadRowsAsync(ct);
        return refreshed.FirstOrDefault(r =>
            r.Company.Equals(existing.Company, StringComparison.OrdinalIgnoreCase) &&
            r.Role.Equals(existing.Role, StringComparison.OrdinalIgnoreCase)) ?? existing;
    }

    public async Task<bool> DeleteRowAsync(int rowIndex, CancellationToken ct = default)
    {
        var rows = await LoadRowsAsync(ct);
        var removed = rows.RemoveAll(r => r.RowIndex == rowIndex) > 0;
        if (removed)
            await SaveRowsAsync(rows, ct);
        return removed;
    }

    public async Task<TrackerRow?> LogFollowUpAsync(int rowIndex, string followUpBody, CancellationToken ct = default)
    {
        var rows = await LoadRowsAsync(ct);
        var row = rows.FirstOrDefault(r => r.RowIndex == rowIndex);
        if (row is null) return null;

        var todayIso = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd");
        var marker = $"followed up {todayIso}";
        row.Notes = string.IsNullOrWhiteSpace(row.Notes) ? marker : $"{row.Notes}; {marker}";
        await SaveRowsAsync(rows, ct);

        if (!string.IsNullOrWhiteSpace(followUpBody))
        {
            var folderName = JobKeyService.ArchiveFolderName(row.Company, row.Role);
            if (!string.IsNullOrEmpty(folderName))
            {
                var archiveDir = _paths.ResolveSafe("documents", "applications", folderName);
                Directory.CreateDirectory(archiveDir);
                var notePath = Path.Combine(archiveDir, $"followup_{todayIso}.md");
                await File.WriteAllTextAsync(notePath, followUpBody, new UTF8Encoding(false), ct);
            }
        }

        var refreshed = await LoadRowsAsync(ct);
        return refreshed.FirstOrDefault(r => r.RowIndex == rowIndex);
    }

    public async Task<int> SweepStaleAsync(int thresholdDays = 60, string targetStatus = "no_response", CancellationToken ct = default)
    {
        var rows = await LoadRowsAsync(ct);
        var todayIso = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd");
        var updated = 0;

        foreach (var row in rows)
        {
            if (row.DaysQuiet is >= 0 && row.DaysQuiet >= thresholdDays &&
                !TrackerVocabulary.IsFinal(row.Status) &&
                !string.Equals(row.Status, "drafted", StringComparison.OrdinalIgnoreCase))
            {
                row.Status = TrackerVocabulary.NormalizeStatus(targetStatus);
                var note = $"stale sweep {todayIso}";
                row.Notes = string.IsNullOrWhiteSpace(row.Notes) ? note : $"{row.Notes}; {note}";
                updated++;
            }
        }

        if (updated > 0)
            await SaveRowsAsync(rows, ct);

        return updated;
    }

    public async Task SaveRowsAsync(List<TrackerRow> rows, CancellationToken ct = default)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", TrackerVocabulary.CsvHeaders));

        foreach (var r in rows)
        {
            var values = new[]
            {
                r.Date, r.Company, r.Sector, r.Role, r.RoleType, r.Channel,
                TrackerVocabulary.NormalizeStatus(r.Status), r.ContactPerson, r.FitRating,
                r.Notes, r.CvFile, r.CoverLetterFile, r.Source, r.Deadline
            };
            sb.AppendLine(string.Join(",", values.Select(EscapeCsv)));
        }

        var tempPath = _paths.TrackerCsvPath + ".tmp";
        await File.WriteAllTextAsync(tempPath, sb.ToString(), new UTF8Encoding(false), ct);
        File.Move(tempPath, _paths.TrackerCsvPath, overwrite: true);
    }

    private Dictionary<string, (string Path, List<StageChecklistItem> Items)> LoadArchiveStages()
    {
        var result = new Dictionary<string, (string Path, List<StageChecklistItem> Items)>(StringComparer.Ordinal);
        if (!Directory.Exists(_paths.ApplicationsDir))
            return result;

        foreach (var dir in Directory.GetDirectories(_paths.ApplicationsDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var dirName = Path.GetFileName(dir);
            var key = JobKeyService.ArchiveFolderName(dirName, "");
            if (string.IsNullOrEmpty(key)) continue;

            var outcomePath = Path.Combine(dir, "outcome.md");
            var items = new List<StageChecklistItem>();
            if (File.Exists(outcomePath))
            {
                var txt = File.ReadAllText(outcomePath, Encoding.UTF8);
                var sectionMatch = StagesSectionRegex().Match(txt);
                var section = sectionMatch.Success ? sectionMatch.Groups[1].Value : txt;
                foreach (Match m in ChecklistRegex().Matches(section))
                {
                    items.Add(new StageChecklistItem(m.Groups[2].Value.Trim(), m.Groups[1].Value.Equals("x", StringComparison.OrdinalIgnoreCase)));
                }
            }

            if (!result.TryGetValue(key, out var existing))
            {
                result[key] = (dir, items);
            }
            else
            {
                existing.Items.AddRange(items);
            }
        }

        return result;
    }

    private static void EnrichRow(
        TrackerRow row,
        Dictionary<string, (string Path, List<StageChecklistItem> Items)> archives,
        DateOnly today)
    {
        row.Bucket = TrackerVocabulary.BucketFor(row.Status);
        var key = JobKeyService.ArchiveFolderName(row.Company, row.Role);
        row.ArchiveFolder = key;

        var statusStage = row.Status switch
        {
            "interview" => 1,
            "offer" or "offer_declined" => 5,
            "hired" => 6,
            _ => 0
        };

        var tickStage = 0;
        if (!string.IsNullOrEmpty(key) && archives.TryGetValue(key, out var arch))
        {
            row.HasArchive = true;
            foreach (var item in arch.Items.Where(i => i.Completed))
            {
                foreach (var (idx, pat) in TickStages)
                {
                    if (pat.IsMatch(item.Label))
                    {
                        tickStage = Math.Max(tickStage, idx);
                        break;
                    }
                }
            }
        }

        row.FurthestStageIndex = Math.Max(statusStage, tickStage);
        row.FurthestStageName = TrackerVocabulary.Stages[Math.Clamp(row.FurthestStageIndex, 0, TrackerVocabulary.Stages.Length - 1)];

        // Follow-ups sent
        row.FollowUpsSent = FollowedUpRegex().Matches(row.Notes).Count;

        // Days quiet
        var isOpenNotDrafted = !TrackerVocabulary.IsFinal(row.Status) &&
                               !string.Equals(row.Status, "drafted", StringComparison.OrdinalIgnoreCase);

        if (isOpenNotDrafted)
        {
            var latestActivity = TryParseFlexibleDate(row.Date);
            foreach (Match dm in AnyIsoDateRegex().Matches(row.Notes))
            {
                if (DateOnly.TryParseExact(dm.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var noteDate))
                {
                    if (latestActivity is null || noteDate > latestActivity.Value)
                        latestActivity = noteDate;
                }
            }

            if (latestActivity is not null)
            {
                var diff = today.DayNumber - latestActivity.Value.DayNumber;
                row.DaysQuiet = Math.Max(0, diff);
                row.NeedsFollowUp = row.DaysQuiet >= 10 && row.FollowUpsSent < 2;
                row.IsStale = row.DaysQuiet >= 60;
            }
        }

        // Deadline urgency (7-day threshold)
        if (!TrackerVocabulary.IsFinal(row.Status) &&
            DateOnly.TryParseExact(row.Deadline.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dl))
        {
            if (dl < today)
                row.DeadlineUrgency = "passed";
            else if (dl.DayNumber - today.DayNumber <= 7)
                row.DeadlineUrgency = "urgent";
        }
    }

    public static DateOnly? TryParseFlexibleDate(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var m = Regex.Match(input.Trim(), @"^(\d{4})(?:[-/](\d{1,2})(?:[-/](\d{1,2}))?)?$");
        if (!m.Success) return null;
        if (!int.TryParse(m.Groups[1].Value, out var year)) return null;
        var month = m.Groups[2].Success && int.TryParse(m.Groups[2].Value, out var mo) ? mo : 1;
        var day = m.Groups[3].Success && int.TryParse(m.Groups[3].Value, out var da) ? da : 1;
        try
        {
            var d = new DateOnly(year, month, day);
            var min = new DateOnly(1970, 1, 1);
            var max = DateOnly.FromDateTime(DateTime.Today.AddDays(366));
            return d >= min && d <= max ? d : null;
        }
        catch
        {
            return null;
        }
    }

    private static List<List<string>> ParseCsv(string content)
    {
        var rows = new List<List<string>>();
        var currentRow = new List<string>();
        var currentField = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        currentField.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    currentField.Append(ch);
                }
            }
            else
            {
                if (ch == '"')
                {
                    inQuotes = true;
                }
                else if (ch == ',')
                {
                    currentRow.Add(currentField.ToString());
                    currentField.Clear();
                }
                else if (ch is '\r' or '\n')
                {
                    if (ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n')
                        i++;
                    currentRow.Add(currentField.ToString());
                    currentField.Clear();
                    rows.Add(currentRow);
                    currentRow = [];
                }
                else
                {
                    currentField.Append(ch);
                }
            }
        }

        if (currentField.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(currentField.ToString());
            rows.Add(currentRow);
        }

        return rows;
    }

    private static string EscapeCsv(string value)
    {
        var needsQuotes = value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r');
        // Prevent CSV formula injection when opened in Excel
        var safe = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' ? "'" + value : value;
        if (needsQuotes || safe != value)
        {
            return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }
        return safe;
    }
}
