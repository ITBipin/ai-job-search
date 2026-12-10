using System.Text.Json;
using System.Text.Json.Serialization;
using AiJobSearch.Core.Models;
using AiJobSearch.Core.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(opts =>
{
    opts.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    opts.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});

builder.Services.AddCors(opts =>
{
    opts.AddPolicy("AngularDev", policy =>
        policy.WithOrigins("http://localhost:4200", "https://localhost:4200")
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var configuredRoot = builder.Configuration["WorkspaceRoot"];
builder.Services.AddSingleton(_ => new WorkspacePathResolver(configuredRoot));
builder.Services.AddSingleton<PostingGuardService>();
builder.Services.AddSingleton<TrackerService>();
builder.Services.AddSingleton<ReportAnalyticsService>();
builder.Services.AddSingleton<ScrapeAndRankService>();
builder.Services.AddSingleton<SalaryLookupService>();
builder.Services.AddSingleton<ProfileAndTemplatesService>();
builder.Services.AddSingleton<DocumentArchiveService>();
builder.Services.AddHttpClient<WorkspaceToolsService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddHttpClient<AiAssistantService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(60);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors("AngularDev");
app.UseDefaultFiles();
app.UseStaticFiles();

var api = app.MapGroup("/api");

// Health
api.MapGet("/health", (WorkspacePathResolver paths) => Results.Ok(new
{
    status = "ok",
    workspaceRoot = paths.RootPath,
    timestampUtc = DateTime.UtcNow
}));

// Dashboard & Analytics (/html-report equivalent)
api.MapGet("/dashboard", async (ReportAnalyticsService analytics, CancellationToken ct) =>
    Results.Ok(await analytics.BuildDashboardAsync(ct)));

// Tracker CRUD & Outcome (/outcome equivalent)
api.MapGet("/tracker", async (TrackerService tracker, CancellationToken ct) =>
    Results.Ok(await tracker.LoadRowsAsync(ct)));

api.MapPost("/tracker", async (TrackerRow row, TrackerService tracker, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(row.Company) || string.IsNullOrWhiteSpace(row.Role))
        return Results.BadRequest(new { error = "Company and Role are required." });

    var saved = await tracker.UpsertRowAsync(row, ct);
    return Results.Ok(saved);
});

api.MapDelete("/tracker/{rowIndex:int}", async (int rowIndex, TrackerService tracker, CancellationToken ct) =>
{
    var deleted = await tracker.DeleteRowAsync(rowIndex, ct);
    return deleted ? Results.NoContent() : Results.NotFound();
});

api.MapPost("/tracker/stale-sweep", async (StaleSweepRequest? req, TrackerService tracker, CancellationToken ct) =>
{
    var count = await tracker.SweepStaleAsync(req?.ThresholdDays ?? 60, req?.TargetStatus ?? "no_response", ct);
    return Results.Ok(new { updated = count });
});

api.MapGet("/tracker/archive", async (string company, string role, DocumentArchiveService docs, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(company) || string.IsNullOrWhiteSpace(role))
        return Results.BadRequest(new { error = "company and role query params are required." });
    return Results.Ok(await docs.GetOrCreateArchiveAsync(company, role, ct));
});

api.MapPost("/tracker/archive/outcome", async (SaveOutcomeRequest req, DocumentArchiveService docs, CancellationToken ct) =>
{
    await docs.SaveOutcomeAsync(req.Company, req.Role, req.OutcomeMarkdown, req.JobPosting, ct);
    return Results.Ok(new { saved = true });
});

api.MapPost("/tracker/{rowIndex:int}/followup/draft", async (
    int rowIndex,
    TrackerService tracker,
    DocumentArchiveService docs,
    AiAssistantService ai,
    CancellationToken ct) =>
{
    var rows = await tracker.LoadRowsAsync(ct);
    var row = rows.FirstOrDefault(r => r.RowIndex == rowIndex);
    if (row is null) return Results.NotFound();

    ApplicationArchive? archive = null;
    try { archive = await docs.GetOrCreateArchiveAsync(row.Company, row.Role, ct); } catch { }
    var (draft, usedAi) = await ai.DraftFollowUpAsync(row, archive, ct);
    return Results.Ok(new { draft, usedAi });
});

api.MapPost("/tracker/{rowIndex:int}/followup/log", async (
    int rowIndex,
    FollowUpLogRequest req,
    TrackerService tracker,
    CancellationToken ct) =>
{
    var updated = await tracker.LogFollowUpAsync(rowIndex, req.Body, ct);
    return updated is not null ? Results.Ok(updated) : Results.NotFound();
});

// Scrape & Rank (/scrape + /rank equivalent)
api.MapGet("/jobs", async (string? status, ScrapeAndRankService rank, CancellationToken ct) =>
    Results.Ok(await rank.GetJobsAsync(status, ct)));

api.MapPost("/jobs/import", async (List<SeenJobEntry> jobs, ScrapeAndRankService rank, CancellationToken ct) =>
    Results.Ok(await rank.StoreJobsAsync(jobs, ct)));

api.MapPost("/jobs/sweep", async (ScrapeAndRankService rank, CancellationToken ct) =>
    Results.Ok(new { expired = await rank.SweepExpiredAsync(ct) }));

api.MapPost("/jobs/{key}/rank", async (
    string key,
    RankJobRequest? req,
    ScrapeAndRankService rank,
    WorkspaceToolsService tools,
    AiAssistantService ai,
    CancellationToken ct) =>
{
    var doc = await rank.LoadAsync(ct);
    if (!doc.Seen.TryGetValue(key, out var entry))
        return Results.NotFound();

    var text = req?.PostingText ?? "";
    if (string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(entry.Url))
    {
        var fetched = await tools.FetchAndGuardUrlAsync(entry.Url, ct);
        if (fetched.Success && fetched.Guard is not null)
            text = fetched.Guard.CleanedText;
    }

    if (string.IsNullOrWhiteSpace(text))
        text = $"{entry.Title} at {entry.Company} ({entry.Location})";

    var eval = await ai.EvaluateJobAsync(entry.Company ?? "Unknown", entry.Title ?? "Role", text, entry.Location, ct);
    var updated = await rank.UpdateScoreAsync(key, eval, ct);
    return Results.Ok(new { job = updated, evaluation = eval });
});

api.MapDelete("/jobs/{key}", async (string key, ScrapeAndRankService rank, CancellationToken ct) =>
{
    var ok = await rank.DeleteJobAsync(key, ct);
    return ok ? Results.NoContent() : Results.NotFound();
});

// Posting Guard & URL Fetcher
api.MapPost("/posting-guard/scan", (PostingGuardScanRequest req, PostingGuardService guard) =>
    Results.Ok(guard.Scan(req.Content, req.ForceHtml)));

api.MapPost("/posting-guard/fetch", async (FetchUrlRequest req, WorkspaceToolsService tools, CancellationToken ct) =>
{
    var (ok, err, guardResult) = await tools.FetchAndGuardUrlAsync(req.Url, ct);
    return ok
        ? Results.Ok(guardResult)
        : Results.BadRequest(new { error = err });
});

// Apply Studio (/apply equivalent)
api.MapPost("/apply/evaluate", async (EvaluateJobRequest req, AiAssistantService ai, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.PostingText))
        return Results.BadRequest(new { error = "Posting text is required." });

    var result = await ai.EvaluateJobAsync(req.Company, req.Role, req.PostingText, req.City, ct);
    return Results.Ok(result);
});

api.MapPost("/apply/draft", async (DraftApplicationRequest req, AiAssistantService ai, CancellationToken ct) =>
{
    var result = await ai.DraftApplicationAsync(req.Company, req.Role, req.PostingText, ct);
    return Results.Ok(result);
});

api.MapPost("/apply/save", async (
    SaveApplicationRequest req,
    DocumentArchiveService docs,
    TrackerService tracker,
    CancellationToken ct) =>
{
    var (cvPath, coverPath) = await docs.SaveApplicationTexAsync(
        req.Company, req.Role, req.CvLatex, req.CoverLetterLatex, req.PostingText, ct);

    if (req.AddToTracker)
    {
        await tracker.UpsertRowAsync(new TrackerRow
        {
            Date = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd"),
            Company = req.Company,
            Sector = req.Sector ?? "",
            Role = req.Role,
            RoleType = req.RoleType ?? "",
            Channel = req.Channel ?? "direct",
            Status = string.IsNullOrWhiteSpace(req.Status) ? "drafted" : req.Status,
            FitRating = req.FitRating ?? "",
            CvFile = cvPath,
            CoverLetterFile = coverPath,
            Source = req.SourceUrl ?? "",
            Deadline = req.Deadline ?? ""
        }, ct);
    }

    return Results.Ok(new { cvPath, coverPath });
});

api.MapPost("/apply/compile", async (CompileRequest req, WorkspaceToolsService tools, CancellationToken ct) =>
{
    var res = await tools.CompileLatexAsync(req.RelativeTexPath, req.Engine ?? "lualatex", ct);
    return Results.Ok(res);
});

// Interview & Upskill
api.MapPost("/interview/prep", async (
    InterviewPrepRequest req,
    DocumentArchiveService docs,
    AiAssistantService ai,
    CancellationToken ct) =>
{
    ApplicationArchive? archive = null;
    try { archive = await docs.GetOrCreateArchiveAsync(req.Company, req.Role, ct); } catch { }
    var prep = await ai.GenerateInterviewPrepAsync(req.Company, req.Role, req.Stage, archive, ct);
    return Results.Ok(prep);
});

api.MapGet("/upskill/reports", (DocumentArchiveService docs) =>
    Results.Ok(docs.ListUpskillReports()));

api.MapPost("/upskill/generate", async (AiAssistantService ai, CancellationToken ct) =>
    Results.Ok(await ai.GenerateUpskillReportAsync(ct)));

api.MapGet("/upskill/report", async (string path, DocumentArchiveService docs, CancellationToken ct) =>
{
    var text = await docs.ReadWorkspaceRelativeTextAsync(path, ct);
    return text is null ? Results.NotFound() : Results.Ok(new { path, content = text });
});

// Salary Lookup
api.MapGet("/salary/status", async (SalaryLookupService salary, CancellationToken ct) =>
{
    var exists = salary.DatasetExists();
    if (!exists) return Results.Ok(new { exists = false, companyCount = 0 });
    var data = await salary.LoadAsync(ct);
    var (errors, warnings) = salary.Validate(data);
    return Results.Ok(new
    {
        exists = true,
        companyCount = data?.Companies.Count ?? 0,
        metadata = data?.Metadata,
        errors,
        warnings
    });
});

api.MapGet("/salary/lookup", async (string query, string? city, SalaryLookupService salary, CancellationToken ct) =>
    Results.Ok(await salary.LookupAsync(query, city, 60, ct)));

api.MapPost("/salary/dataset", async (SalaryDataset dataset, SalaryLookupService salary, CancellationToken ct) =>
{
    var (errors, warnings) = salary.Validate(dataset);
    if (errors.Count > 0) return Results.BadRequest(new { errors, warnings });
    await salary.SaveAsync(dataset, ct);
    return Results.Ok(new { saved = true, warnings, companyCount = dataset.Companies.Count });
});

// Profile, Documents & Templates
api.MapGet("/profile", async (ProfileAndTemplatesService profile, CancellationToken ct) =>
    Results.Ok(await profile.LoadProfileAsync(ct)));

api.MapPut("/profile/quick", async (CandidateProfileDto dto, ProfileAndTemplatesService profile, CancellationToken ct) =>
{
    await profile.UpdateQuickFieldsAsync(dto, ct);
    return Results.Ok(await profile.LoadProfileAsync(ct));
});

api.MapPut("/profile/claude-md", async (RawContentRequest req, ProfileAndTemplatesService profile, CancellationToken ct) =>
{
    await profile.SaveClaudeMdAsync(req.Content, ct);
    return Results.Ok(new { saved = true });
});

api.MapPut("/profile/skill/{fileName}", async (string fileName, RawContentRequest req, ProfileAndTemplatesService profile, CancellationToken ct) =>
{
    await profile.SaveSkillFileAsync(fileName, req.Content, ct);
    return Results.Ok(new { saved = true });
});

api.MapGet("/templates", (ProfileAndTemplatesService profile) =>
    Results.Ok(profile.ListTemplates()));

api.MapGet("/documents", (DocumentArchiveService docs) =>
    Results.Ok(docs.ListWorkspaceDocuments()));

api.MapPost("/documents/postings", async (DropPostingRequest req, DocumentArchiveService docs, CancellationToken ct) =>
{
    var saved = await docs.SaveDroppedPostingAsync(req.Company, req.Title, req.Content, ct);
    return Results.Ok(new { path = saved });
});

// AI & Workspace Settings
api.MapGet("/settings", async (AiAssistantService ai, CancellationToken ct) =>
    Results.Ok(await ai.GetSettingsViewAsync(ct)));

api.MapPut("/settings", async (AiProviderSettings settings, AiAssistantService ai, CancellationToken ct) =>
{
    await ai.SaveSettingsAsync(settings, ct);
    return Results.Ok(await ai.GetSettingsViewAsync(ct));
});

app.MapFallbackToFile("index.html");

app.Run();

public partial class Program { }

public sealed record StaleSweepRequest(int ThresholdDays = 60, string TargetStatus = "no_response");
public sealed record SaveOutcomeRequest(string Company, string Role, string OutcomeMarkdown, string? JobPosting);
public sealed record FollowUpLogRequest(string Body);
public sealed record RankJobRequest(string? PostingText);
public sealed record PostingGuardScanRequest(string Content, bool? ForceHtml = null);
public sealed record FetchUrlRequest(string Url);
public sealed record EvaluateJobRequest(string Company, string Role, string PostingText, string? City = null);
public sealed record DraftApplicationRequest(string Company, string Role, string PostingText);
public sealed record SaveApplicationRequest(
    string Company,
    string Role,
    string CvLatex,
    string CoverLetterLatex,
    string? PostingText,
    bool AddToTracker = true,
    string? Status = "drafted",
    string? Sector = null,
    string? RoleType = null,
    string? Channel = null,
    string? FitRating = null,
    string? SourceUrl = null,
    string? Deadline = null);
public sealed record CompileRequest(string RelativeTexPath, string? Engine = "lualatex");
public sealed record InterviewPrepRequest(string Company, string Role, string Stage);
public sealed record RawContentRequest(string Content);
public sealed record DropPostingRequest(string Company, string Title, string Content);
