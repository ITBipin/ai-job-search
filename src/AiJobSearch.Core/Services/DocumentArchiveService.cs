using System.Text;
using System.Text.RegularExpressions;
using AiJobSearch.Core.Models;

namespace AiJobSearch.Core.Services;

public sealed partial class DocumentArchiveService
{
    private readonly WorkspacePathResolver _paths;

    [GeneratedRegex(@"^- \[( |x|X)\] (.+)$", RegexOptions.Multiline | RegexOptions.Compiled)]
    private static partial Regex ChecklistRegex();

    public DocumentArchiveService(WorkspacePathResolver paths)
    {
        _paths = paths;
    }

    public async Task<ApplicationArchive> GetOrCreateArchiveAsync(string company, string role, CancellationToken ct = default)
    {
        var folderName = JobKeyService.ArchiveFolderName(company, role);
        if (string.IsNullOrEmpty(folderName))
            throw new ArgumentException("Company or role must contain at least one letter or digit.");

        var dir = _paths.ResolveSafe("documents", "applications", folderName);
        Directory.CreateDirectory(dir);

        var archive = new ApplicationArchive
        {
            FolderName = folderName,
            FolderPath = Path.GetRelativePath(_paths.RootPath, dir).Replace('\\', '/')
        };

        var postingPath = Path.Combine(dir, "job_posting.md");
        if (File.Exists(postingPath))
            archive.JobPostingContent = await File.ReadAllTextAsync(postingPath, Encoding.UTF8, ct);

        var outcomePath = Path.Combine(dir, "outcome.md");
        if (File.Exists(outcomePath))
        {
            archive.OutcomeContent = await File.ReadAllTextAsync(outcomePath, Encoding.UTF8, ct);
            foreach (Match m in ChecklistRegex().Matches(archive.OutcomeContent))
            {
                archive.Stages.Add(new StageChecklistItem(m.Groups[2].Value.Trim(), m.Groups[1].Value.Equals("x", StringComparison.OrdinalIgnoreCase)));
            }
        }

        foreach (var file in Directory.GetFiles(dir).OrderBy(f => f))
        {
            var name = Path.GetFileName(file);
            if (name.StartsWith("cv_draft", StringComparison.OrdinalIgnoreCase))
            {
                archive.CvFileName = name;
                archive.CvContent = await File.ReadAllTextAsync(file, Encoding.UTF8, ct);
            }
            else if (name.StartsWith("cover_letter", StringComparison.OrdinalIgnoreCase))
            {
                archive.CoverLetterFileName = name;
                archive.CoverLetterContent = await File.ReadAllTextAsync(file, Encoding.UTF8, ct);
            }
            else if (name is not "job_posting.md" and not "outcome.md")
            {
                archive.ExtraFiles.Add(name);
            }
        }

        return archive;
    }

    public async Task SaveOutcomeAsync(string company, string role, string outcomeMarkdown, string? jobPosting = null, CancellationToken ct = default)
    {
        var folderName = JobKeyService.ArchiveFolderName(company, role);
        if (string.IsNullOrEmpty(folderName))
            throw new ArgumentException("Company or role must contain at least one letter or digit.");

        var dir = _paths.ResolveSafe("documents", "applications", folderName);
        Directory.CreateDirectory(dir);

        await File.WriteAllTextAsync(Path.Combine(dir, "outcome.md"), outcomeMarkdown, new UTF8Encoding(false), ct);
        if (!string.IsNullOrWhiteSpace(jobPosting))
        {
            await File.WriteAllTextAsync(Path.Combine(dir, "job_posting.md"), jobPosting, new UTF8Encoding(false), ct);
        }
    }

    public async Task<(string CvPath, string CoverPath)> SaveApplicationTexAsync(
        string company,
        string role,
        string cvLatex,
        string coverLetterLatex,
        string? postingText = null,
        CancellationToken ct = default)
    {
        var slug = JobKeyService.ArchiveFolderName(company, role);
        if (string.IsNullOrEmpty(slug))
            throw new ArgumentException("Company or role must contain at least one letter or digit.");

        var cvFile = _paths.ResolveSafe("cv", $"main_{slug}.tex");
        var coverFile = _paths.ResolveSafe("cover_letters", $"cover_{slug}.tex");
        Directory.CreateDirectory(Path.GetDirectoryName(cvFile)!);
        Directory.CreateDirectory(Path.GetDirectoryName(coverFile)!);

        await File.WriteAllTextAsync(cvFile, cvLatex, new UTF8Encoding(false), ct);
        await File.WriteAllTextAsync(coverFile, coverLetterLatex, new UTF8Encoding(false), ct);

        var archiveDir = _paths.ResolveSafe("documents", "applications", slug);
        Directory.CreateDirectory(archiveDir);
        await File.WriteAllTextAsync(Path.Combine(archiveDir, "cv_draft.tex"), cvLatex, new UTF8Encoding(false), ct);
        await File.WriteAllTextAsync(Path.Combine(archiveDir, "cover_letter.tex"), coverLetterLatex, new UTF8Encoding(false), ct);
        if (!string.IsNullOrWhiteSpace(postingText))
        {
            await File.WriteAllTextAsync(Path.Combine(archiveDir, "job_posting.md"), postingText, new UTF8Encoding(false), ct);
        }

        return (
            Path.GetRelativePath(_paths.RootPath, cvFile).Replace('\\', '/'),
            Path.GetRelativePath(_paths.RootPath, coverFile).Replace('\\', '/')
        );
    }

    public Dictionary<string, List<string>> ListWorkspaceDocuments()
    {
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var folders = new[] { "cv", "linkedin", "diplomas", "references", "projects", "postings", "applications" };

        foreach (var folder in folders)
        {
            var full = Path.Combine(_paths.DocumentsDir, folder);
            if (!Directory.Exists(full))
            {
                result[folder] = [];
                continue;
            }

            if (folder == "applications")
            {
                result[folder] = Directory.GetDirectories(full)
                    .Select(Path.GetFileName)
                    .Where(n => !string.IsNullOrEmpty(n))
                    .OrderBy(n => n)
                    .ToList()!;
            }
            else
            {
                result[folder] = Directory.GetFiles(full)
                    .Select(Path.GetFileName)
                    .Where(n => n is not ".gitkeep" and not null)
                    .OrderBy(n => n)
                    .ToList()!;
            }
        }

        return result;
    }

    public async Task<string> SaveDroppedPostingAsync(string company, string title, string text, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_paths.PostingsDir);
        var safeName = Regex.Replace($"{company} - {title}", @"[<>:""/\\|?*]+", "_").Trim();
        if (string.IsNullOrWhiteSpace(safeName)) safeName = $"posting_{DateTime.UtcNow:yyyyMMddHHmmss}";
        var filePath = _paths.ResolveSafe("documents", "postings", $"{safeName}.txt");
        await File.WriteAllTextAsync(filePath, text, new UTF8Encoding(false), ct);
        return Path.GetRelativePath(_paths.RootPath, filePath).Replace('\\', '/');
    }

    public List<object> ListUpskillReports()
    {
        if (!Directory.Exists(_paths.UpskillDir)) return [];
        return Directory.GetFiles(_paths.UpskillDir, "*.md")
            .OrderByDescending(f => f)
            .Select(f => (object)new
            {
                fileName = Path.GetFileName(f),
                path = Path.GetRelativePath(_paths.RootPath, f).Replace('\\', '/'),
                modifiedUtc = File.GetLastWriteTimeUtc(f)
            })
            .ToList();
    }

    public async Task<string?> ReadWorkspaceRelativeTextAsync(string relativePath, CancellationToken ct = default)
    {
        var full = _paths.ResolveSafe(relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries));
        if (!File.Exists(full)) return null;
        return await File.ReadAllTextAsync(full, Encoding.UTF8, ct);
    }
}
