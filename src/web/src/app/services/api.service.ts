import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import {
  AiSettingsView,
  ApplicationArchive,
  ApplicationDraftResult,
  CandidateProfileDto,
  CompileResult,
  DashboardReport,
  FitEvaluationResult,
  InterviewPrepDto,
  JobCandidateDto,
  PostingGuardResult,
  SalaryDataset,
  SalaryMatchResult,
  SeenJobEntry,
  StoreJobsResult,
  TrackerRow,
  UpskillReportDto
} from '../models/api.models';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api';

  getHealth(): Observable<{ status: string; workspaceRoot: string; timestampUtc: string }> {
    return this.http.get<{ status: string; workspaceRoot: string; timestampUtc: string }>(`${this.base}/health`);
  }

  getDashboard(): Observable<DashboardReport> {
    return this.http.get<DashboardReport>(`${this.base}/dashboard`);
  }

  getTracker(): Observable<TrackerRow[]> {
    return this.http.get<TrackerRow[]>(`${this.base}/tracker`);
  }

  upsertTrackerRow(row: Partial<TrackerRow>): Observable<TrackerRow> {
    return this.http.post<TrackerRow>(`${this.base}/tracker`, row);
  }

  deleteTrackerRow(rowIndex: number): Observable<void> {
    return this.http.delete<void>(`${this.base}/tracker/${rowIndex}`);
  }

  staleSweep(thresholdDays = 60, targetStatus = 'no_response'): Observable<{ updated: number }> {
    return this.http.post<{ updated: number }>(`${this.base}/tracker/stale-sweep`, { thresholdDays, targetStatus });
  }

  getArchive(company: string, role: string): Observable<ApplicationArchive> {
    const params = new HttpParams().set('company', company).set('role', role);
    return this.http.get<ApplicationArchive>(`${this.base}/tracker/archive`, { params });
  }

  saveOutcome(company: string, role: string, outcomeMarkdown: string, jobPosting?: string): Observable<{ saved: boolean }> {
    return this.http.post<{ saved: boolean }>(`${this.base}/tracker/archive/outcome`, {
      company,
      role,
      outcomeMarkdown,
      jobPosting
    });
  }

  draftFollowUp(rowIndex: number): Observable<{ draft: string; usedAi: boolean }> {
    return this.http.post<{ draft: string; usedAi: boolean }>(`${this.base}/tracker/${rowIndex}/followup/draft`, {});
  }

  logFollowUp(rowIndex: number, body: string): Observable<TrackerRow> {
    return this.http.post<TrackerRow>(`${this.base}/tracker/${rowIndex}/followup/log`, { body });
  }

  getJobs(status?: string): Observable<JobCandidateDto[]> {
    let params = new HttpParams();
    if (status) params = params.set('status', status);
    return this.http.get<JobCandidateDto[]>(`${this.base}/jobs`, { params });
  }

  importJobs(jobs: SeenJobEntry[]): Observable<StoreJobsResult> {
    return this.http.post<StoreJobsResult>(`${this.base}/jobs/import`, jobs);
  }

  sweepExpiredJobs(): Observable<{ expired: number }> {
    return this.http.post<{ expired: number }>(`${this.base}/jobs/sweep`, {});
  }

  rankJob(key: string, postingText?: string): Observable<{ job: SeenJobEntry; evaluation: FitEvaluationResult }> {
    return this.http.post<{ job: SeenJobEntry; evaluation: FitEvaluationResult }>(
      `${this.base}/jobs/${encodeURIComponent(key)}/rank`,
      { postingText }
    );
  }

  deleteJob(key: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/jobs/${encodeURIComponent(key)}`);
  }

  scanPosting(content: string, forceHtml?: boolean): Observable<PostingGuardResult> {
    return this.http.post<PostingGuardResult>(`${this.base}/posting-guard/scan`, { content, forceHtml });
  }

  fetchUrl(url: string): Observable<PostingGuardResult> {
    return this.http.post<PostingGuardResult>(`${this.base}/posting-guard/fetch`, { url });
  }

  evaluateJob(company: string, role: string, postingText: string, city?: string): Observable<FitEvaluationResult> {
    return this.http.post<FitEvaluationResult>(`${this.base}/apply/evaluate`, { company, role, postingText, city });
  }

  draftApplication(company: string, role: string, postingText: string): Observable<ApplicationDraftResult> {
    return this.http.post<ApplicationDraftResult>(`${this.base}/apply/draft`, { company, role, postingText });
  }

  saveApplication(payload: {
    company: string;
    role: string;
    cvLatex: string;
    coverLetterLatex: string;
    postingText?: string;
    addToTracker: boolean;
    status?: string;
    sector?: string;
    roleType?: string;
    channel?: string;
    fitRating?: string;
    sourceUrl?: string;
    deadline?: string;
  }): Observable<{ cvPath: string; coverPath: string }> {
    return this.http.post<{ cvPath: string; coverPath: string }>(`${this.base}/apply/save`, payload);
  }

  compileLatex(relativeTexPath: string, engine: 'lualatex' | 'xelatex' | 'pdflatex'): Observable<CompileResult> {
    return this.http.post<CompileResult>(`${this.base}/apply/compile`, { relativeTexPath, engine });
  }

  generateInterviewPrep(company: string, role: string, stage: string): Observable<InterviewPrepDto> {
    return this.http.post<InterviewPrepDto>(`${this.base}/interview/prep`, { company, role, stage });
  }

  getUpskillReports(): Observable<Array<{ fileName: string; path: string; modifiedUtc: string }>> {
    return this.http.get<Array<{ fileName: string; path: string; modifiedUtc: string }>>(`${this.base}/upskill/reports`);
  }

  generateUpskillReport(): Observable<UpskillReportDto> {
    return this.http.post<UpskillReportDto>(`${this.base}/upskill/generate`, {});
  }

  readUpskillReport(path: string): Observable<{ path: string; content: string }> {
    return this.http.get<{ path: string; content: string }>(`${this.base}/upskill/report`, {
      params: new HttpParams().set('path', path)
    });
  }

  getSalaryStatus(): Observable<{
    exists: boolean;
    companyCount: number;
    metadata?: SalaryDataset['metadata'];
    errors?: string[];
    warnings?: string[];
  }> {
    return this.http.get<any>(`${this.base}/salary/status`);
  }

  lookupSalary(query: string, city?: string): Observable<SalaryMatchResult[]> {
    let params = new HttpParams().set('query', query);
    if (city) params = params.set('city', city);
    return this.http.get<SalaryMatchResult[]>(`${this.base}/salary/lookup`, { params });
  }

  saveSalaryDataset(dataset: SalaryDataset): Observable<{ saved: boolean; companyCount: number }> {
    return this.http.post<{ saved: boolean; companyCount: number }>(`${this.base}/salary/dataset`, dataset);
  }

  getProfile(): Observable<CandidateProfileDto> {
    return this.http.get<CandidateProfileDto>(`${this.base}/profile`);
  }

  updateQuickProfile(dto: Partial<CandidateProfileDto>): Observable<CandidateProfileDto> {
    return this.http.put<CandidateProfileDto>(`${this.base}/profile/quick`, dto);
  }

  saveClaudeMd(content: string): Observable<{ saved: boolean }> {
    return this.http.put<{ saved: boolean }>(`${this.base}/profile/claude-md`, { content });
  }

  saveSkillFile(fileName: string, content: string): Observable<{ saved: boolean }> {
    return this.http.put<{ saved: boolean }>(`${this.base}/profile/skill/${encodeURIComponent(fileName)}`, { content });
  }

  getTemplates(): Observable<Array<{ kind: string; name: string; path: string; engine: string }>> {
    return this.http.get<Array<{ kind: string; name: string; path: string; engine: string }>>(`${this.base}/templates`);
  }

  getDocuments(): Observable<Record<string, string[]>> {
    return this.http.get<Record<string, string[]>>(`${this.base}/documents`);
  }

  getSettings(): Observable<AiSettingsView> {
    return this.http.get<AiSettingsView>(`${this.base}/settings`);
  }

  saveSettings(payload: { provider: string; model: string; apiKey: string; baseUrl: string }): Observable<AiSettingsView> {
    return this.http.put<AiSettingsView>(`${this.base}/settings`, payload);
  }
}
