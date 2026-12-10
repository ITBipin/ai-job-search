using System.Diagnostics;
using System.Net;
using System.Text;
using AiJobSearch.Core.Models;

namespace AiJobSearch.Core.Services;

public sealed class WorkspaceToolsService
{
    private readonly HttpClient _http;
    private readonly WorkspacePathResolver _paths;
    private readonly PostingGuardService _guard;

    public WorkspaceToolsService(HttpClient http, WorkspacePathResolver paths, PostingGuardService guard)
    {
        _http = http;
        _paths = paths;
        _guard = guard;
    }

    public async Task<(bool Allowed, string Reason)> CheckRobotsTxtAsync(Uri targetUri, CancellationToken ct = default)
    {
        try
        {
            var robotsUri = new Uri(targetUri.GetLeftPart(UriPartial.Authority) + "/robots.txt");
            using var req = new HttpRequestMessage(HttpMethod.Get, robotsUri);
            req.Headers.UserAgent.ParseAdd("AiJobSearchBot/1.0");
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                return (true, "No restrictive robots.txt found.");

            var content = await resp.Content.ReadAsStringAsync(ct);
            var activeStar = false;
            foreach (var rawLine in content.Split('\n'))
            {
                var line = rawLine.Split('#')[0].Trim();
                if (line.Length == 0) continue;

                if (line.StartsWith("User-agent:", StringComparison.OrdinalIgnoreCase))
                {
                    var agent = line["User-agent:".Length..].Trim();
                    activeStar = agent == "*";
                }
                else if (activeStar && line.StartsWith("Disallow:", StringComparison.OrdinalIgnoreCase))
                {
                    var rule = line["Disallow:".Length..].Trim();
                    if (!string.IsNullOrEmpty(rule) &&
                        targetUri.AbsolutePath.StartsWith(rule, StringComparison.OrdinalIgnoreCase))
                    {
                        return (false, $"Blocked by robots.txt rule: Disallow: {rule}");
                    }
                }
            }

            return (true, "Allowed by robots.txt.");
        }
        catch (Exception ex)
        {
            return (true, $"robots.txt check skipped ({ex.Message}).");
        }
    }

    public async Task<(bool Success, string? Error, PostingGuardResult? Guard)> FetchAndGuardUrlAsync(string url, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return (false, "Invalid HTTP/HTTPS URL.", null);
        }

        if (IsPrivateOrLoopbackHost(uri.Host))
        {
            return (false, "Refusing to fetch private or loopback host.", null);
        }

        var (allowed, reason) = await CheckRobotsTxtAsync(uri, ct);
        if (!allowed)
        {
            return (false, reason, null);
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
            req.Headers.Accept.ParseAdd("text/html,application/xhtml+xml,text/plain;q=0.9,*/*;q=0.8");

            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase}). Paste the job text manually if the board blocks bots.", null);
            }

            var html = await resp.Content.ReadAsStringAsync(ct);
            var guardResult = _guard.Scan(html, forceHtml: true);
            return (true, null, guardResult);
        }
        catch (Exception ex)
        {
            return (false, $"Fetch failed: {ex.Message}", null);
        }
    }

    public async Task<CompileResult> CompileLatexAsync(string relativeTexPath, string engine = "lualatex", CancellationToken ct = default)
    {
        if (engine is not ("lualatex" or "xelatex" or "pdflatex"))
            throw new ArgumentException("Unsupported LaTeX engine.");

        var texFull = _paths.ResolveSafe(relativeTexPath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries));
        if (!File.Exists(texFull))
            return new CompileResult(false, engine, null, null, "", $"File not found: {relativeTexPath}", null);

        var workDir = Path.GetDirectoryName(texFull)!;
        var fileName = Path.GetFileName(texFull);

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = engine,
                Arguments = $"-interaction=nonstopmode -halt-on-error \"{fileName}\"",
                WorkingDirectory = workDir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return new CompileResult(false, engine, null, null, "", $"Failed to start {engine}.", null);

            var stdout = await proc.StandardOutput.ReadToEndAsync(ct);
            var stderr = await proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);

            var pdfPath = Path.ChangeExtension(texFull, ".pdf");
            var pdfRel = File.Exists(pdfPath) ? Path.GetRelativePath(_paths.RootPath, pdfPath).Replace('\\', '/') : null;
            int? pages = null;
            string? extracted = null;

            if (proc.ExitCode == 0 && File.Exists(pdfPath))
            {
                pages = await TryGetPdfPagesAsync(pdfPath, ct);
                extracted = await TryExtractPdfTextAsync(pdfPath, ct);
            }

            return new CompileResult(proc.ExitCode == 0, engine, pdfRel, pages, stdout, stderr, extracted);
        }
        catch (Exception ex)
        {
            return new CompileResult(false, engine, null, null, "",
                $"LaTeX compiler '{engine}' not available on PATH ({ex.Message}). The .tex file was still saved and can be compiled once TinyTeX/MiKTeX is installed.",
                null);
        }
    }

    private static async Task<int?> TryGetPdfPagesAsync(string pdfPath, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo("pdfinfo", $"\"{pdfPath}\"")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return null;
            var outTxt = await proc.StandardOutput.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            var m = System.Text.RegularExpressions.Regex.Match(outTxt, @"^Pages:\s+(\d+)", System.Text.RegularExpressions.RegexOptions.Multiline);
            return m.Success && int.TryParse(m.Groups[1].Value, out var p) ? p : null;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<string?> TryExtractPdfTextAsync(string pdfPath, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo("pdftotext", $"-layout -enc UTF-8 \"{pdfPath}\" -")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return null;
            var outTxt = await proc.StandardOutput.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            return proc.ExitCode == 0 ? outTxt : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsPrivateOrLoopbackHost(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        if (IPAddress.TryParse(host, out var ip))
        {
            if (IPAddress.IsLoopback(ip)) return true;
            var bytes = ip.GetAddressBytes();
            if (bytes.Length == 4)
            {
                if (bytes[0] == 10) return true;
                if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true;
                if (bytes[0] == 192 && bytes[1] == 168) return true;
                if (bytes[0] == 169 && bytes[1] == 254) return true;
            }
        }
        return false;
    }
}
