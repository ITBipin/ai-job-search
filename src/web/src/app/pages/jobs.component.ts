import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ApiService } from '../services/api.service';
import { JobCandidateDto, StoreJobsResult } from '../models/api.models';

@Component({
  selector: 'app-jobs-page',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-header">
      <div>
        <h1>Scrape & Rank Shortlist</h1>
        <p>Deduplicates against <code>job_scraper/seen_jobs.json</code> and tracker, checks deadlines, and scores fit.</p>
      </div>
      <div style="display:flex;gap:8px;flex-wrap:wrap;">
        <button class="btn" (click)="sweepExpired()">Sweep Expired</button>
        <button class="btn primary" (click)="showAdd.set(!showAdd())">+ Add / Import Jobs</button>
      </div>
    </div>

    @if (notice()) {
      <div class="alert ok">{{ notice() }}</div>
    }

    @if (showAdd()) {
      <div class="card" style="margin-bottom:16px;">
        <h3 style="margin-top:0;">Add Posting to Seen Jobs</h3>
        <div class="grid-3" style="margin-bottom:10px;">
          <label class="field">Company <input class="input" [(ngModel)]="newJob.company" placeholder="Acme Corp"></label>
          <label class="field">Job Title * <input class="input" [(ngModel)]="newJob.title" placeholder="Senior .NET Engineer"></label>
          <label class="field">Posting URL * <input class="input" [(ngModel)]="newJob.url" placeholder="https://..."></label>
          <label class="field">Portal <input class="input" [(ngModel)]="newJob.portal" placeholder="linkedin / direct"></label>
          <label class="field">Location <input class="input" [(ngModel)]="newJob.location" placeholder="Remote / Copenhagen"></label>
          <label class="field">Deadline <input class="input" type="date" [(ngModel)]="newJob.deadline"></label>
        </div>
        <div style="display:flex;gap:8px;justify-content:flex-end;">
          <button class="btn" (click)="showAdd.set(false)">Close</button>
          <button class="btn primary" (click)="addSingleJob()">Store & Deduplicate</button>
        </div>
      </div>
    }

    <div class="card" style="margin-bottom:16px;display:flex;gap:12px;align-items:center;flex-wrap:wrap;">
      <select class="input" style="max-width:200px;" [ngModel]="statusFilter()" (ngModelChange)="onFilterChange($event)">
        <option value="">All Statuses</option>
        <option value="new">New (Unranked)</option>
        <option value="ranked">Ranked</option>
        <option value="vetoed">Vetoed</option>
        <option value="expired">Expired</option>
      </select>
      <span style="color:var(--muted);font-size:12px;">{{ jobs().length }} posting(s) in queue</span>
    </div>

    <div class="card table-wrap">
      <table class="data-table">
        <thead>
          <tr>
            <th>Fit</th>
            <th>Company & Title</th>
            <th>Gates</th>
            <th>Strengths / Gaps</th>
            <th>Status & Deadline</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          @if (jobs().length === 0) {
            <tr><td colspan="6" style="text-align:center;color:var(--muted);padding:24px;">No jobs in seen_jobs.json yet. Click "+ Add / Import Jobs" to add postings.</td></tr>
          }
          @for (item of jobs(); track item.key) {
            <tr>
              <td style="white-space:nowrap;">
                @if (item.entry.fit_score !== null && item.entry.fit_score !== undefined) {
                  <strong style="font-size:16px;">{{ item.entry.fit_score }}</strong>
                  <div style="font-size:11px;color:var(--muted);">{{ item.entry.fit_band }}</div>
                } @else {
                  <span class="badge">Unranked</span>
                }
              </td>
              <td>
                <strong>{{ item.entry.company || 'Unknown Company' }}</strong> — {{ item.entry.title }}
                <div style="font-size:12px;color:var(--muted);">
                  {{ item.entry.location || 'Unspecified location' }}
                  @if (item.entry.url) {
                    · <a [href]="item.entry.url" target="_blank" rel="noopener">Open URL</a>
                  }
                </div>
                @if (item.alreadyInTracker) {
                  <span class="badge info" style="margin-top:4px;">Already in Tracker</span>
                }
              </td>
              <td>
                @if (item.entry.eligibility_gate || item.entry.language_gate) {
                  <div style="display:flex;flex-direction:column;gap:4px;">
                    <span class="badge" [class.ok]="item.entry.eligibility_gate === 'PASS'" [class.danger]="item.entry.eligibility_gate === 'FAIL'" [class.warn]="item.entry.eligibility_gate === 'FLAG'">
                      Elig: {{ item.entry.eligibility_gate }}
                    </span>
                    <span class="badge" [class.ok]="item.entry.language_gate === 'PASS'" [class.danger]="item.entry.language_gate === 'FAIL'" [class.warn]="item.entry.language_gate === 'FLAG'">
                      Lang: {{ item.entry.language_gate }}
                    </span>
                  </div>
                }
              </td>
              <td style="max-width:280px;font-size:12px;">
                @if (item.entry.strengths?.length) {
                  <div><strong>+</strong> {{ item.entry.strengths![0] }}</div>
                }
                @if (item.entry.gaps?.length) {
                  <div style="color:var(--muted);"><strong>-</strong> {{ item.entry.gaps![0] }}</div>
                }
              </td>
              <td>
                <span class="badge"
                  [class.ok]="item.entry.status === 'ranked'"
                  [class.danger]="item.entry.status === 'vetoed' || item.entry.status === 'expired'">
                  {{ item.entry.status || 'new' }}
                </span>
                @if (item.entry.deadline) {
                  <div style="margin-top:4px;">
                    <span class="badge" [class.danger]="item.deadlineUrgency === 'passed'" [class.warn]="item.deadlineUrgency === 'urgent'">
                      {{ item.entry.deadline }}
                    </span>
                  </div>
                }
              </td>
              <td style="white-space:nowrap;">
                <button class="btn sm" (click)="rank(item)" [disabled]="rankingKey() === item.key">
                  {{ rankingKey() === item.key ? 'Scoring...' : 'Rank' }}
                </button>
                <button class="btn sm primary" (click)="openInStudio(item)">Apply</button>
                <button class="btn sm danger" (click)="remove(item.key)">Del</button>
              </td>
            </tr>
          }
        </tbody>
      </table>
    </div>
  `
})
export class JobsPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  jobs = signal<JobCandidateDto[]>([]);
  statusFilter = signal('');
  showAdd = signal(false);
  notice = signal('');
  rankingKey = signal<string | null>(null);

  newJob = { company: '', title: '', url: '', portal: 'direct', location: '', deadline: '' };

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.api.getJobs(this.statusFilter() || undefined).subscribe(list => this.jobs.set(list));
  }

  onFilterChange(val: string): void {
    this.statusFilter.set(val);
    this.load();
  }

  addSingleJob(): void {
    if (!this.newJob.title || !this.newJob.url) return;
    this.api.importJobs([this.newJob]).subscribe((res: StoreJobsResult) => {
      this.notice.set(`Added: ${res.added}, Already seen: ${res.alreadySeen}, Already applied: ${res.alreadyApplied}`);
      this.newJob = { company: '', title: '', url: '', portal: 'direct', location: '', deadline: '' };
      this.showAdd.set(false);
      this.load();
    });
  }

  sweepExpired(): void {
    this.api.sweepExpiredJobs().subscribe(res => {
      this.notice.set(`Marked ${res.expired} expired job(s).`);
      this.load();
    });
  }

  rank(item: JobCandidateDto): void {
    this.rankingKey.set(item.key);
    this.api.rankJob(item.key).subscribe({
      next: () => {
        this.rankingKey.set(null);
        this.load();
      },
      error: () => {
        this.rankingKey.set(null);
      }
    });
  }

  openInStudio(item: JobCandidateDto): void {
    this.router.navigate(['/apply'], {
      queryParams: {
        company: item.entry.company || '',
        role: item.entry.title || '',
        url: item.entry.url || '',
        city: item.entry.location || ''
      }
    });
  }

  remove(key: string): void {
    this.api.deleteJob(key).subscribe(() => this.load());
  }
}
