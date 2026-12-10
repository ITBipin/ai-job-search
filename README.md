# AI Job Search (.NET 11 + Angular 21)

A full-stack **AI-assisted Job Search & Application Workspace** built with **.NET 11 (ASP.NET Core Web API)** and **Angular 21**, designed to manage the end-to-end job search lifecycle directly over local workspace files (`CLAUDE.md`, `.claude/`, `job_search_tracker.csv`, `job_scraper/seen_jobs.json`, `documents/`, `cv/`, `cover_letters/`, `salary_data.json`, and `upskill/`).

Works completely **offline/deterministically out of the box**, with optional LLM integration (**Google Gemini**, **OpenAI**, **Anthropic Claude**, or custom OpenAI-compatible endpoints) configurable in Settings.

---

## Features

- **Pipeline Dashboard** — Real-time KPIs (applications sent, active, interviews, offers, hired, progress & rejection rates), application funnel, timeline bar chart, sector/channel breakdowns, quiet follow-up alerts (10+ days), and deadline warnings.
- **Pipeline & Outcome Tracker** — Full CRUD over `job_search_tracker.csv`, CSV formula-injection protection, follow-up message drafter & logger (`followup_YYYY-MM-DD.md`), stale application batch sweep (60+ days), and per-application `outcome.md` stage checklist editor.
- **Scrape & Rank Shortlist** — Manages `job_scraper/seen_jobs.json` with canonical deduplication keys (Nordic transliteration, `C#`/`C++` safe slugging, SHA-1 length capping), expired deadline sweeps, and 4-dimension weighted fit scoring (`30%` Technical, `25%` Experience, `15%` Behavioral, `30%` Career).
- **Apply Studio** —
  - **Posting Guard**: Deterministic security gate that strips hidden HTML/CSS (`display:none`, `opacity:0`, `font-size:0`, off-screen elements), detects invisible Unicode tags/bidi tampering, flags mixed-script homoglyphs, and surfaces prompt-injection lines.
  - **Fit Evaluation**: Runs Eligibility, Language, and Location gates alongside skill-keyword matching and salary benchmarking.
  - **LaTeX CV & Cover Letter Drafting**: Generates tailored `.tex` files in `cv/` and `cover_letters/`, checks for common LaTeX/ATS pitfalls, archives drafts under `documents/applications/`, and optionally compiles PDFs with `lualatex` / `xelatex`.
- **Interview Prep & Upskill** — Generates stage-specific interview prep packs (`interview_prep_<stage>.md`) grounded in your profile and aggregates recurring skill gaps across ranked postings into prioritized `upskill/` markdown reports.
- **Salary Benchmarks** — Fuzzy company salary lookup over `salary_data.json` with Nordic spelling normalization, legal suffix stripping (`A/S`, `ApS`, `GmbH`, `Inc`, etc.), city filtering, and dataset validation.
- **Profile, Documents & Settings** — View and edit `CLAUDE.md` and `.claude/skills/job-application-assistant/*.md` files, browse `documents/` and registered templates, switch Light/Dark themes, and configure your optional AI provider key locally.

---

## Tech Stack

| Layer | Technology |
|---|---|
| **Backend API** | .NET 11 (`net11.0`), ASP.NET Core Minimal APIs, OpenAPI |
| **Core Domain** | C# 14 / .NET 11 class library (`AiJobSearch.Core`) |
| **Frontend UI** | Angular 21 (Standalone Components, Signals, SCSS, Vitest) |
| **Testing** | xUnit (`AiJobSearch.Tests`) + Angular Vitest (`ng test`) |
| **Documents (Optional)** | LaTeX (`lualatex` for CV, `xelatex` for cover letters) |

---

## Project Structure

```text
ai-job-search/
├── src/
│   ├── AiJobSearch.slnx              # .NET 11 solution
│   ├── AiJobSearch.Core/             # Domain models & services
│   │   ├── Models/WorkspaceModels.cs
│   │   └── Services/
│   │       ├── AiAssistantService.cs
│   │       ├── DocumentArchiveService.cs
│   │       ├── JobKeyService.cs
│   │       ├── PostingGuardService.cs
│   │       ├── ProfileAndTemplatesService.cs
│   │       ├── ReportAnalyticsService.cs
│   │       ├── SalaryLookupService.cs
│   │       ├── ScrapeAndRankService.cs
│   │       ├── TrackerService.cs
│   │       ├── WorkspacePathResolver.cs
│   │       └── WorkspaceToolsService.cs
│   ├── AiJobSearch.Api/              # ASP.NET Core 11 Web API
│   │   └── Program.cs
│   ├── AiJobSearch.Tests/            # xUnit unit tests
│   │   └── CoreServicesTests.cs
│   └── web/                          # Angular 21 SPA
│       ├── proxy.conf.json
│       └── src/app/
│           ├── models/api.models.ts
│           ├── services/api.service.ts
│           └── pages/
├── CLAUDE.md                         # Candidate profile (single source of truth)
├── .claude/                          # Canonical workflow & skill specs
├── cv/                               # LaTeX CV templates & tailored outputs
├── cover_letters/                    # LaTeX cover.cls class, fonts & letters
├── documents/                        # Career source materials & app archives
├── job_scraper/                      # Seen & ranked jobs state
├── templates/                        # Custom CV / cover letter templates
└── upskill/                          # Generated skill-gap reports
```

---

## Getting Started

### Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/) (`11.0.100+`)
- [Node.js](https://nodejs.org/) (`v22+`) & npm
- [Angular CLI 21](https://angular.dev/) (used via local project dependencies)
- *(Optional)* TeX Live / MiKTeX / TinyTeX with `lualatex` and `xelatex` for PDF compilation

### 1. Clone the repository

```bash
git clone https://github.com/ITBipin/ai-job-search.git
cd ai-job-search
```

### 2. Run the .NET 11 Backend API

```powershell
dotnet run --project src/AiJobSearch.Api
```

The API listens on `http://localhost:5216`.

### 3. Run the Angular 21 Frontend

In a second terminal:

```powershell
cd src/web
npm install
npm start
```

Open **`http://localhost:4200`** in your browser. API requests to `/api/*` are automatically proxied to `http://localhost:5216` via `src/web/proxy.conf.json`.

---

## API Overview

| Endpoint Group | Purpose |
|---|---|
| `GET /api/health` | Workspace root & API health check |
| `GET /api/dashboard` | Funnel, timeline, sector/channel analytics & alerts |
| `GET/POST/DELETE /api/tracker` | Application tracker CRUD, stale sweep, follow-ups & `outcome.md` |
| `GET/POST/DELETE /api/jobs` | `seen_jobs.json` import/dedup, deadline sweep & fit ranking |
| `POST /api/posting-guard/scan`, `/fetch` | Prompt-injection / hidden-HTML scan & `robots.txt`-checked URL fetch |
| `POST /api/apply/evaluate`, `/draft`, `/save`, `/compile` | Fit scoring, LaTeX drafting, saving & optional PDF compile |
| `POST /api/interview/prep`, `GET/POST /api/upskill/*` | Interview prep packs & skill-gap reports |
| `GET/POST /api/salary/*` | Salary dataset validation & fuzzy company lookup |
| `GET/PUT /api/profile/*`, `GET /api/documents`, `/templates` | Candidate profile, skill markdowns, documents & templates |
| `GET/PUT /api/settings` | Configure optional AI provider (stored in gitignored `appsettings.Local.json`) |

---

## Running Tests & Production Build

```powershell
# Run .NET Core & API unit tests
dotnet test src/AiJobSearch.slnx

# Run Angular unit tests
cd src/web
npx ng test --watch=false

# Build Angular production bundle
npm run build
```

---

## Security & Privacy

- Personal files (`job_search_tracker.csv`, `salary_data.json`, `seen_jobs.json`, `documents/applications/**`, generated `.tex`/`.pdf` outputs) and local API keys (`src/AiJobSearch.Api/appsettings.Local.json`) are excluded via `.gitignore` and `src/.gitignore`.
- Job postings fetched from URLs or pasted manually are sanitized by `PostingGuardService` before evaluation to defend against hidden text and prompt-injection payloads.

---

## License

MIT License — see [LICENSE](LICENSE). Built upon the open-source [ai-job-search](https://github.com/ai-job-search-dev/ai-job-search) workspace specifications.
