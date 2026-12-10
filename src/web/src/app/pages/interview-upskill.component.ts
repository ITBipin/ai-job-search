import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../services/api.service';
import { InterviewPrepDto, TrackerRow, UpskillReportDto } from '../models/api.models';

@Component({
  selector: 'app-interview-upskill-page',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-header">
      <div>
        <h1>Interview Prep & Upskill</h1>
        <p>Stage-specific interview packs and prioritized skill-gap learning plans.</p>
      </div>
      <div style="display:flex;gap:8px;">
        <button class="btn" [class.primary]="tab() === 'interview'" (click)="tab.set('interview')">Interview Prep</button>
        <button class="btn" [class.primary]="tab() === 'upskill'" (click)="tab.set('upskill')">Upskill Gaps</button>
      </div>
    </div>

    @if (tab() === 'interview') {
      <div class="card" style="margin-bottom:16px;">
        <h3 style="margin-top:0;">Generate Interview Prep Pack</h3>
        @if (trackerRows().length > 0) {
          <label class="field" style="margin-bottom:10px;max-width:420px;">
            Quick-fill from tracked application
            <select class="input" (change)="pickApplication($event)">
              <option value="">-- Select application --</option>
              @for (r of trackerRows(); track r.rowIndex) {
                <option [value]="r.rowIndex">{{ r.company }} — {{ r.role }} ({{ r.status }})</option>
              }
            </select>
          </label>
        }
        <div class="grid-3" style="margin-bottom:12px;">
          <label class="field">Company * <input class="input" [(ngModel)]="company"></label>
          <label class="field">Role * <input class="input" [(ngModel)]="role"></label>
          <label class="field">Stage
            <select class="input" [(ngModel)]="stage">
              <option value="Recruiter Screen">Recruiter Screen</option>
              <option value="Technical Round">Technical Round</option>
              <option value="System Design / Case">System Design / Case</option>
              <option value="Final / Hiring Manager">Final / Hiring Manager</option>
            </select>
          </label>
        </div>
        <button class="btn primary" (click)="generatePrep()" [disabled]="busy() || !company || !role">
          {{ busy() ? 'Generating...' : 'Generate Prep Pack' }}
        </button>
      </div>

      @if (prep(); as p) {
        <div class="card">
          <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:10px;">
            <h3 style="margin:0;">{{ p.company }} — {{ p.role }} ({{ p.stage }})</h3>
            <span class="badge ok">{{ p.usedAi ? 'AI Generated' : 'Grounded Template' }}</span>
          </div>
          @if (p.savedPath) {
            <p style="font-size:12px;color:var(--muted);">Saved to <code>{{ p.savedPath }}</code></p>
          }
          @if (p.questions.length > 0) {
            <div style="margin-bottom:14px;">
              @for (q of p.questions; track q.question) {
                <div class="alert info" style="margin-bottom:8px;">
                  <span class="badge">{{ q.category }}</span>
                  <strong style="margin-left:6px;">{{ q.question }}</strong>
                  <div style="font-size:12px;margin-top:4px;color:var(--muted);">{{ q.suggestedAngle }}</div>
                </div>
              }
            </div>
          }
          <pre class="mono" style="white-space:pre-wrap;font-size:12px;background:var(--surface-alt);padding:14px;border-radius:8px;">{{ p.markdownPack }}</pre>
        </div>
      }
    } @else {
      <div class="card" style="margin-bottom:16px;display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;gap:12px;">
        <div>
          <h3 style="margin:0;">Skill Gap Analysis (<code>upskill/</code>)</h3>
          <p style="margin:2px 0 0;font-size:12px;color:var(--muted);">Aggregates gaps across ranked postings in <code>seen_jobs.json</code>.</p>
        </div>
        <button class="btn primary" (click)="generateUpskill()" [disabled]="busy()">
          {{ busy() ? 'Analyzing...' : 'Generate New Report' }}
        </button>
      </div>

      @if (upskill(); as u) {
        <div class="card" style="margin-bottom:16px;">
          <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:10px;">
            <strong>Report ({{ u.generatedAt }}) — {{ u.analyzedPostings }} postings analyzed</strong>
            @if (u.savedPath) { <code>{{ u.savedPath }}</code> }
          </div>
          <div class="table-wrap" style="margin-bottom:14px;">
            <table class="data-table">
              <thead><tr><th>Skill Gap</th><th>Demand</th><th>Priority</th><th>Recommendation</th></tr></thead>
              <tbody>
                @for (g of u.topGaps; track g.skill) {
                  <tr>
                    <td><strong>{{ g.skill }}</strong></td>
                    <td>{{ g.demandCount }}</td>
                    <td><span class="badge" [class.danger]="g.priority==='High'" [class.warn]="g.priority==='Medium'">{{ g.priority }}</span></td>
                    <td>{{ g.recommendation }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <pre class="mono" style="white-space:pre-wrap;font-size:12px;background:var(--surface-alt);padding:14px;border-radius:8px;">{{ u.markdownReport }}</pre>
        </div>
      }

      @if (pastReports().length > 0) {
        <div class="card">
          <h3 style="margin-top:0;">Saved Upskill Reports</h3>
          @for (rep of pastReports(); track rep.path) {
            <div style="display:flex;justify-content:space-between;padding:6px 0;border-top:1px solid var(--border);">
              <span><code>{{ rep.fileName }}</code></span>
              <button class="btn sm" (click)="openReport(rep.path)">View</button>
            </div>
          }
          @if (selectedPastContent()) {
            <pre class="mono" style="white-space:pre-wrap;font-size:12px;background:var(--surface-alt);padding:14px;border-radius:8px;margin-top:12px;">{{ selectedPastContent() }}</pre>
          }
        </div>
      }
    }
  `
})
export class InterviewUpskillPage implements OnInit {
  private readonly api = inject(ApiService);

  tab = signal<'interview' | 'upskill'>('interview');
  trackerRows = signal<TrackerRow[]>([]);
  busy = signal(false);

  company = '';
  role = '';
  stage = 'Technical Round';
  prep = signal<InterviewPrepDto | null>(null);

  upskill = signal<UpskillReportDto | null>(null);
  pastReports = signal<Array<{ fileName: string; path: string; modifiedUtc: string }>>([]);
  selectedPastContent = signal('');

  ngOnInit(): void {
    this.api.getTracker().subscribe(rows => this.trackerRows.set(rows));
    this.loadPastReports();
  }

  pickApplication(event: Event): void {
    const id = Number((event.target as HTMLSelectElement).value);
    const row = this.trackerRows().find(r => r.rowIndex === id);
    if (row) {
      this.company = row.company;
      this.role = row.role;
    }
  }

  generatePrep(): void {
    this.busy.set(true);
    this.api.generateInterviewPrep(this.company, this.role, this.stage).subscribe({
      next: res => {
        this.prep.set(res);
        this.busy.set(false);
      },
      error: () => this.busy.set(false)
    });
  }

  generateUpskill(): void {
    this.busy.set(true);
    this.api.generateUpskillReport().subscribe({
      next: res => {
        this.upskill.set(res);
        this.busy.set(false);
        this.loadPastReports();
      },
      error: () => this.busy.set(false)
    });
  }

  loadPastReports(): void {
    this.api.getUpskillReports().subscribe(list => this.pastReports.set(list));
  }

  openReport(path: string): void {
    this.api.readUpskillReport(path).subscribe(res => this.selectedPastContent.set(res.content));
  }
}
