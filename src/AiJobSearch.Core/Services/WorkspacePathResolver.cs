namespace AiJobSearch.Core.Services;

public sealed class WorkspacePathResolver
{
    public string RootPath { get; }

    public WorkspacePathResolver(string? explicitRoot = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitRoot))
        {
            RootPath = Path.GetFullPath(explicitRoot);
            return;
        }

        RootPath = DiscoverWorkspaceRoot(Directory.GetCurrentDirectory())
            ?? DiscoverWorkspaceRoot(AppContext.BaseDirectory)
            ?? Directory.GetCurrentDirectory();
    }

    private static string? DiscoverWorkspaceRoot(string startDir)
    {
        var dir = new DirectoryInfo(Path.GetFullPath(startDir));
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")) ||
                File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return null;
    }

    public string ResolveSafe(params string[] segments)
    {
        var combined = Path.GetFullPath(Path.Combine([RootPath, .. segments]));
        var rootFull = Path.GetFullPath(RootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        if (!combined.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(combined, RootPath.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Path escapes workspace root: {combined}");
        }

        return combined;
    }

    public string TrackerCsvPath => ResolveSafe("job_search_tracker.csv");
    public string SeenJobsPath => ResolveSafe("job_scraper", "seen_jobs.json");
    public string SalaryDataPath => ResolveSafe("salary_data.json");
    public string ClaudeMdPath => ResolveSafe("CLAUDE.md");
    public string SkillAssistantDir => ResolveSafe(".claude", "skills", "job-application-assistant");
    public string DocumentsDir => ResolveSafe("documents");
    public string ApplicationsDir => ResolveSafe("documents", "applications");
    public string PostingsDir => ResolveSafe("documents", "postings");
    public string CvDir => ResolveSafe("cv");
    public string CoverLettersDir => ResolveSafe("cover_letters");
    public string TemplatesDir => ResolveSafe("templates");
    public string UpskillDir => ResolveSafe("upskill");
    public string LocalSettingsPath => ResolveSafe("src", "AiJobSearch.Api", "appsettings.Local.json");
}
