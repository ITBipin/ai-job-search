# AI Job Search — .NET 11 + Angular 21

This folder provides a full-stack **.NET 11 Web API** and **Angular 21 SPA** that sits directly on top of the existing workspace files (`CLAUDE.md`, `.claude/skills/job-application-assistant/`, `job_search_tracker.csv`, `job_scraper/seen_jobs.json`, `documents/`, `cv/`, `cover_letters/`, `templates/`, `upskill/`, `salary_data.json`).

## Architecture

- **`AiJobSearch.Core`** (`src/AiJobSearch.Core`): Domain models and services for:
  - `JobKeyService`: Canonical `seen_jobs.json` deduplication keys & archive folder slugging.
  - `PostingGuardService`: Prompt-injection, hidden HTML/CSS, Unicode tag/bidi smuggling, and mixed-script detection.
  - `TrackerService` & `ReportAnalyticsService`: `job_search_tracker.csv` persistence, quiet-day & follow-up math, `outcome.md` stage parsing, funnel & timeline analytics.
  - `ScrapeAndRankService`: Atomic `seen_jobs.json` read/write, weighted fit scoring (`30%` Technical, `25%` Experience, `15%` Behavioral, `30%` Career), deadline expiry sweeps.
  - `SalaryLookupService`: Fuzzy company salary matching (`salary_data.json`) with Nordic & legal suffix normalization.
  - `ProfileAndTemplatesService` & `DocumentArchiveService`: Reads/writes `CLAUDE.md`, skill files, `documents/`, `cv/`, `cover_letters/`.
  - `AiAssistantService`: Deterministic heuristic evaluation/drafting out of the box, plus optional LLM integration (Gemini, OpenAI, Anthropic, or custom OpenAI-compatible endpoint) stored locally in gitignored `src/AiJobSearch.Api/appsettings.Local.json`.
  - `WorkspaceToolsService`: `robots.txt`-checked HTTP posting fetcher and optional `lualatex` / `xelatex` compilation.
- **`AiJobSearch.Api`** (`src/AiJobSearch.Api`): ASP.NET Core 11 Minimal APIs under `/api/*` + OpenAPI + static file fallback.
- **`AiJobSearch.Tests`** (`src/AiJobSearch.Tests`): xUnit test suite.
- **`web`** (`src/web`): Angular 21 standalone SPA with Dashboard, Pipeline & Tracker, Scrape & Rank, Apply Studio, Interview & Upskill, Salary Benchmarks, Profile & Docs, and Settings.

## Running Locally (Development)

1. **Start the .NET 11 Web API** (from repo root):
   ```powershell
   dotnet run --project src/AiJobSearch.Api
   ```
   The API listens on `http://localhost:5216`.

2. **Start the Angular 21 UI** (in a second terminal):
   ```powershell
   cd src/web
   npm start
   ```
   Open `http://localhost:4200` (API calls to `/api/*` are proxied to `http://localhost:5216`).

## Running Tests

```powershell
dotnet test src/AiJobSearch.slnx
cd src/web; npx ng test --watch=false
```
