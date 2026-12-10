import { Component, OnInit, inject, signal, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { ApiService } from '../services/api.service';
import { DashboardReport } from '../models/api.models';

@Component({
  selector: 'app-dashboard-page',
  standalone: true,
  imports: [CommonModule, RouterLink],
  template: `
    <div class="page-header">
      <div>
        <h1>Pipeline Dashboard</h1>
        <p>Live analytics from <code>job_search_tracker.csv</code> and <code>documents/applications/*/outcome.md</code></p>
      </div>
      <div style="display:flex;gap:8px;">
        <button class="btn" (click)="reload()" [disabled]="loading()">Refresh</button>
        <a routerLink="/apply" class="btn primary">+ New Application</a>
      </div>
    </div>

    @if (error()) {
      <div class="alert danger">{{ error() }}</div>
    }

    @if (report(); as r) {
      <div class="grid-4" style="margin-bottom:16px;">
        <div class="card kpi">
          <span class="kpi-label">Applications Sent</span>
          <strong class="kpi-value">{{ r.totalSent }}</strong>
          <span class="kpi-sub">{{ r.draftedCount }} drafted</span>
        </div>
        <div class="card kpi">
          <span class="kpi-label">Active / Interviews</span>
          <strong class="kpi-value">{{ r.activeCount + r.interviewCount }}</strong>
          <span class="kpi-sub">{{ r.interviewCount }} in interview stage</span>
        </div>
        <div class="card kpi">
          <span class="kpi-label">Interview Rate</span>
          <strong class="kpi-value">{{ r.progressRate }}</strong>
          <span class="kpi-sub">{{ r.offerCount }} offers · {{ r.hiredCount }} hired</span>
        </div>
        <div class="card kpi">
          <span class="kpi-label">Rejection Rate</span>
          <strong class="kpi-value">{{ r.rejectionRate }}</strong>
          <span class="kpi-sub">{{ r.closedCount }} closed outcomes</span>
        </div>
      </div>

      @if (r.quietFollowUps.length > 0 || r.urgentDeadlines.length > 0) {
        <div class="grid-2" style="margin-bottom:16px;">
          @if (r.quietFollowUps.length > 0) {
            <div class="card">
              <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:8px;">
                <strong>Quiet Applications (10+ days)</strong>
                <a routerLink="/tracker" class="badge warn">{{ r.quietFollowUps.length }} need follow-up</a>
              </div>
              @for (q of r.quietFollowUps.slice(0, 4); track q.rowIndex) {
                <div class="mini-row">
                  <span><strong>{{ q.company }}</strong> — {{ q.role }}</span>
                  <span class="badge warn">{{ q.daysQuiet }}d quiet</span>
                </div>
              }
            </div>
          }
          @if (r.urgentDeadlines.length > 0) {
            <div class="card">
              <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:8px;">
                <strong>Deadline Alerts</strong>
                <a routerLink="/tracker" class="badge danger">{{ r.urgentDeadlines.length }} urgent</a>
              </div>
              @for (d of r.urgentDeadlines.slice(0, 4); track d.rowIndex) {
                <div class="mini-row">
                  <span><strong>{{ d.company }}</strong> — {{ d.role }}</span>
                  <span class="badge" [class.danger]="d.deadlineUrgency === 'passed'" [class.warn]="d.deadlineUrgency === 'urgent'">
                    {{ d.deadlineUrgency === 'passed' ? 'Passed' : 'Due' }} {{ d.deadline }}
                  </span>
                </div>
              }
            </div>
          }
        </div>
      }

      <div class="grid-2" style="margin-bottom:16px;">
        <div class="card">
          <h3 style="margin:0 0 12px;">Application Funnel</h3>
          @for (step of r.funnel; track step.label) {
            <div class="bar-row">
              <span class="bar-lbl">{{ step.label }}</span>
              <div class="bar-track">
                <div class="bar-fill" [style.width.%]="barWidth(step.count, maxFunnel())"></div>
              </div>
              <span class="bar-val">{{ step.count }}</span>
            </div>
          }
        </div>

        <div class="card">
          <h3 style="margin:0 0 12px;">Applications Over Time ({{ r.timelineUnit }})</h3>
          @if (r.timeline.length === 0) {
            <p style="color:var(--muted);">No dated applications yet. Add one in Pipeline & Tracker or Apply Studio.</p>
          } @else {
            <div class="timeline-bars">
              @for (b of r.timeline; track b.isoDate) {
                <div class="tl-col" [title]="b.label + ': ' + b.count">
                  <div class="tl-bar-wrap">
                    <div class="tl-bar" [style.height.%]="barWidth(b.count, maxTimeline())"></div>
                  </div>
                  <span class="tl-cnt">{{ b.count }}</span>
                  <span class="tl-lbl">{{ b.label }}</span>
                </div>
              }
            </div>
          }
        </div>
      </div>

      <div class="grid-2">
        <div class="card">
          <h3 style="margin:0 0 12px;">By Sector</h3>
          @if (r.sectors.length === 0) {
            <p style="color:var(--muted);">No sector data yet.</p>
          } @else {
            @for (s of r.sectors.slice(0, 8); track s.label) {
              <div class="bar-row">
                <span class="bar-lbl">{{ s.label }}</span>
                <div class="bar-track">
                  <div class="bar-fill alt" [style.width.%]="barWidth(s.count, r.sectors[0].count)"></div>
                </div>
                <span class="bar-val">{{ s.count }}</span>
              </div>
            }
          }
        </div>

        <div class="card">
          <h3 style="margin:0 0 12px;">By Channel</h3>
          @if (r.channels.length === 0) {
            <p style="color:var(--muted);">No channel data yet.</p>
          } @else {
            @for (c of r.channels.slice(0, 8); track c.label) {
              <div class="bar-row">
                <span class="bar-lbl">{{ c.label }}</span>
                <div class="bar-track">
                  <div class="bar-fill" [style.width.%]="barWidth(c.count, r.channels[0].count)"></div>
                </div>
                <span class="bar-val">{{ c.count }}</span>
              </div>
            }
          }
        </div>
      </div>
    }
  `,
  styles: [`
    .kpi { display: flex; flex-direction: column; gap: 4px; }
    .kpi-label { font-size: 12px; color: var(--muted); font-weight: 600; text-transform: uppercase; }
    .kpi-value { font-size: 28px; font-weight: 800; color: var(--text); line-height: 1.1; }
    .kpi-sub { font-size: 12px; color: var(--muted); }
    .mini-row { display: flex; justify-content: space-between; align-items: center; padding: 6px 0; border-top: 1px solid var(--border); font-size: 13px; }
    .bar-row { display: grid; grid-template-columns: 120px 1fr 42px; gap: 10px; align-items: center; margin-bottom: 8px; }
    .bar-lbl { font-size: 12px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .bar-track { height: 10px; border-radius: 999px; background: var(--surface-alt); overflow: hidden; }
    .bar-fill { height: 100%; background: var(--accent); border-radius: 999px; transition: width 0.25s; }
    .bar-fill.alt { background: var(--info); }
    .bar-val { text-align: right; font-weight: 600; font-size: 12px; }
    .timeline-bars { display: flex; gap: 8px; align-items: flex-end; height: 150px; overflow-x: auto; padding-top: 8px; }
    .tl-col { flex: 1; min-width: 38px; display: flex; flex-direction: column; align-items: center; gap: 4px; height: 100%; }
    .tl-bar-wrap { flex: 1; width: 100%; display: flex; align-items: flex-end; justify-content: center; }
    .tl-bar { width: 70%; max-width: 28px; background: var(--accent); border-radius: 4px 4px 0 0; min-height: 2px; }
    .tl-cnt { font-size: 11px; font-weight: 700; }
    .tl-lbl { font-size: 10px; color: var(--muted); white-space: nowrap; }
  `]
})
export class DashboardPage implements OnInit {
  private readonly api = inject(ApiService);

  report = signal<DashboardReport | null>(null);
  loading = signal(false);
  error = signal('');

  maxFunnel = computed(() => Math.max(...(this.report()?.funnel.map(f => f.count) ?? [1]), 1));
  maxTimeline = computed(() => Math.max(...(this.report()?.timeline.map(t => t.count) ?? [1]), 1));

  ngOnInit(): void {
    this.reload();
  }

  reload(): void {
    this.loading.set(true);
    this.error.set('');
    this.api.getDashboard().subscribe({
      next: data => {
        this.report.set(data);
        this.loading.set(false);
      },
      error: err => {
        this.error.set(err?.error?.error || 'Could not load dashboard report.');
        this.loading.set(false);
      }
    });
  }

  barWidth(value: number, max: number): number {
    return max > 0 ? Math.max((value / max) * 100, value > 0 ? 4 : 0) : 0;
  }
}
