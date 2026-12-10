import { Component, OnInit, inject, signal, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../services/api.service';
import { ApplicationArchive, TrackerRow } from '../models/api.models';

@Component({
  selector: 'app-tracker-page',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-header">
      <div>
        <h1>Pipeline & Outcome Tracker</h1>
        <p>Manage <code>job_search_tracker.csv</code>, follow-ups, stale sweeps, and per-application <code>outcome.md</code> archives.</p>
      </div>
      <div style="display:flex;gap:8px;flex-wrap:wrap;">
        <button class="btn" (click)="runStaleSweep()">Sweep Stale (60d+)</button>
        <button class="btn primary" (click)="openNewForm()">+ Add Application</button>
      </div>
    </div>

    @if (notice()) {
      <div class="alert ok">{{ notice() }}</div>
    }

    <div class="card" style="margin-bottom:16px;">
      <div style="display:flex;gap:12px;flex-wrap:wrap;align-items:center;">
        <input class="input" style="max-width:280px;" placeholder="Filter by company, role, sector..."
               [ngModel]="search()" (ngModelChange)="search.set($event)">
        <select class="input" style="max-width:190px;" [ngModel]="statusFilter()" (ngModelChange)="statusFilter.set($event)">
          <option value="">All Statuses</option>
          @for (st of statuses; track st) {
            <option [value]="st">{{ st }}</option>
          }
        </select>
        <span style="color:var(--muted);font-size:12px;">Showing {{ filteredRows().length }} of {{ rows().length }} applications</span>
      </div>
    </div>

    <div class="card table-wrap">
      <table class="data-table">
        <thead>
          <tr>
            <th>Date</th>
            <th>Company & Role</th>
            <th>Status</th>
            <th>Stage</th>
            <th>Quiet / Deadline</th>
            <th>Notes</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          @if (filteredRows().length === 0) {
            <tr><td colspan="7" style="text-align:center;color:var(--muted);padding:24px;">No applications match this filter.</td></tr>
          }
          @for (r of filteredRows(); track r.rowIndex) {
            <tr>
              <td style="white-space:nowrap;">{{ r.date }}</td>
              <td>
                <strong>{{ r.company }}</strong><br>
                <span>{{ r.role }}</span>
                @if (r.sector) { <span class="badge" style="margin-left:6px;">{{ r.sector }}</span> }
              </td>
              <td>
                <span class="badge"
                  [class.ok]="r.status === 'offer' || r.status === 'hired' || r.status === 'interview'"
                  [class.info]="r.status === 'applied'"
                  [class.warn]="r.status === 'drafted'"
                  [class.danger]="r.status === 'rejected' || r.status === 'no_response'">
                  {{ r.status }}
                </span>
              </td>
              <td>{{ r.furthestStageName }}</td>
              <td>
                @if (r.daysQuiet !== null && r.daysQuiet !== undefined) {
                  <span class="badge" [class.warn]="r.needsFollowUp">{{ r.daysQuiet }}d quiet ({{ r.followUpsSent }} f/u)</span>
                }
                @if (r.deadline) {
                  <div style="margin-top:4px;">
                    <span class="badge" [class.danger]="r.deadlineUrgency === 'passed'" [class.warn]="r.deadlineUrgency === 'urgent'">
                      Due {{ r.deadline }}
                    </span>
                  </div>
                }
              </td>
              <td style="max-width:240px;font-size:12px;color:var(--muted);">{{ r.notes }}</td>
              <td style="white-space:nowrap;">
                <button class="btn sm" (click)="editRow(r)">Edit</button>
                <button class="btn sm" (click)="openArchive(r)">Archive</button>
                <button class="btn sm" (click)="draftFollowUp(r)">Follow-up</button>
                <button class="btn sm danger" (click)="deleteRow(r)">Del</button>
              </td>
            </tr>
          }
        </tbody>
      </table>
    </div>

    @if (editingRow(); as ed) {
      <div class="modal-backdrop" (click)="editingRow.set(null)">
        <div class="card modal-box" (click)="$event.stopPropagation()">
          <h3 style="margin-top:0;">{{ ed.rowIndex ? 'Edit Application' : 'Add Application' }}</h3>
          <div class="grid-2" style="margin-bottom:12px;">
            <label class="field">Company * <input class="input" [(ngModel)]="ed.company"></label>
            <label class="field">Role * <input class="input" [(ngModel)]="ed.role"></label>
            <label class="field">Date Applied <input class="input" type="date" [(ngModel)]="ed.date"></label>
            <label class="field">Status
              <select class="input" [(ngModel)]="ed.status">
                @for (st of statuses; track st) { <option [value]="st">{{ st }}</option> }
              </select>
            </label>
            <label class="field">Sector <input class="input" [(ngModel)]="ed.sector"></label>
            <label class="field">Channel <input class="input" [(ngModel)]="ed.channel" placeholder="direct, linkedin, referral"></label>
            <label class="field">Contact Person <input class="input" [(ngModel)]="ed.contactPerson"></label>
            <label class="field">Deadline <input class="input" type="date" [(ngModel)]="ed.deadline"></label>
            <label class="field">Fit Rating <input class="input" [(ngModel)]="ed.fitRating" placeholder="e.g. 82"></label>
            <label class="field">Source URL <input class="input" [(ngModel)]="ed.source"></label>
          </div>
          <label class="field" style="margin-bottom:14px;">Notes <textarea class="input" rows="2" [(ngModel)]="ed.notes"></textarea></label>
          <div style="display:flex;justify-content:flex-end;gap:8px;">
            <button class="btn" (click)="editingRow.set(null)">Cancel</button>
            <button class="btn primary" (click)="saveRow()">Save</button>
          </div>
        </div>
      </div>
    }

    @if (followUpModal(); as fu) {
      <div class="modal-backdrop" (click)="followUpModal.set(null)">
        <div class="card modal-box" (click)="$event.stopPropagation()">
          <h3 style="margin-top:0;">Follow-Up Draft — {{ fu.row.company }} ({{ fu.row.role }})</h3>
          <p style="font-size:12px;color:var(--muted);">
            Generated using {{ fu.usedAi ? 'AI Provider' : 'Workspace Template' }}. Logging saves <code>followup_YYYY-MM-DD.md</code> and appends to tracker notes.
          </p>
          <textarea class="input mono" rows="10" [(ngModel)]="fu.draft" style="margin-bottom:12px;"></textarea>
          <div style="display:flex;justify-content:flex-end;gap:8px;">
            <button class="btn" (click)="followUpModal.set(null)">Close</button>
            <button class="btn primary" (click)="confirmLogFollowUp()">Mark Sent & Log</button>
          </div>
        </div>
      </div>
    }

    @if (archiveModal(); as ar) {
      <div class="modal-backdrop" (click)="archiveModal.set(null)">
        <div class="card modal-box" (click)="$event.stopPropagation()">
          <h3 style="margin-top:0;">Archive & Outcome — {{ ar.row.company }} ({{ ar.row.role }})</h3>
          <p style="font-size:12px;color:var(--muted);">Folder: <code>{{ ar.archive.folderPath }}</code></p>
          <label class="field" style="margin-bottom:12px;">
            <code>outcome.md</code>
            <textarea class="input mono" rows="12" [(ngModel)]="ar.outcomeText"></textarea>
          </label>
          <div style="display:flex;justify-content:flex-end;gap:8px;">
            <button class="btn" (click)="archiveModal.set(null)">Close</button>
            <button class="btn primary" (click)="saveArchiveOutcome()">Save outcome.md</button>
          </div>
        </div>
      </div>
    }
  `,
  styles: [`
    .modal-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.45);
      display: flex; align-items: center; justify-content: center; padding: 20px; z-index: 100;
    }
    .modal-box { width: 100%; max-width: 720px; max-height: 90vh; overflow-y: auto; }
  `]
})
export class TrackerPage implements OnInit {
  private readonly api = inject(ApiService);

  readonly statuses = [
    'drafted', 'applied', 'interview', 'offer', 'hired',
    'rejected', 'no_response', 'offer_declined', 'withdrawn'
  ];

  rows = signal<TrackerRow[]>([]);
  search = signal('');
  statusFilter = signal('');
  notice = signal('');
  editingRow = signal<Partial<TrackerRow> | null>(null);
  followUpModal = signal<{ row: TrackerRow; draft: string; usedAi: boolean } | null>(null);
  archiveModal = signal<{ row: TrackerRow; archive: ApplicationArchive; outcomeText: string } | null>(null);

  filteredRows = computed(() => {
    const q = this.search().trim().toLowerCase();
    const st = this.statusFilter();
    return this.rows().filter(r => {
      if (st && r.status !== st) return false;
      if (!q) return true;
      return `${r.company} ${r.role} ${r.sector} ${r.notes}`.toLowerCase().includes(q);
    });
  });

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.api.getTracker().subscribe(rows => this.rows.set(rows));
  }

  openNewForm(): void {
    this.editingRow.set({
      rowIndex: 0,
      date: new Date().toISOString().slice(0, 10),
      status: 'applied',
      channel: 'direct'
    });
  }

  editRow(row: TrackerRow): void {
    this.editingRow.set({ ...row });
  }

  saveRow(): void {
    const ed = this.editingRow();
    if (!ed || !ed.company || !ed.role) return;
    this.api.upsertTrackerRow(ed).subscribe(() => {
      this.editingRow.set(null);
      this.notice.set('Saved application to job_search_tracker.csv');
      this.load();
    });
  }

  deleteRow(row: TrackerRow): void {
    this.api.deleteTrackerRow(row.rowIndex).subscribe(() => {
      this.notice.set(`Deleted ${row.company} — ${row.role}`);
      this.load();
    });
  }

  runStaleSweep(): void {
    this.api.staleSweep(60, 'no_response').subscribe(res => {
      this.notice.set(`Stale sweep updated ${res.updated} application(s) to no_response.`);
      this.load();
    });
  }

  draftFollowUp(row: TrackerRow): void {
    this.api.draftFollowUp(row.rowIndex).subscribe(res => {
      this.followUpModal.set({ row, draft: res.draft, usedAi: res.usedAi });
    });
  }

  confirmLogFollowUp(): void {
    const fu = this.followUpModal();
    if (!fu) return;
    this.api.logFollowUp(fu.row.rowIndex, fu.draft).subscribe(() => {
      this.followUpModal.set(null);
      this.notice.set(`Logged follow-up for ${fu.row.company}.`);
      this.load();
    });
  }

  openArchive(row: TrackerRow): void {
    this.api.getArchive(row.company, row.role).subscribe(arch => {
      const defaultOutcome = `# ${row.company} — ${row.role}\n\nStatus: in_progress\nApplied: ${row.date}\n\n## Interview stages reached\n- [ ] Application screen\n- [ ] Recruiter screen\n- [ ] Technical round\n- [ ] Case or presentation\n- [ ] Final round\n- [ ] Offer\n\n## Notes & Feedback\n`;
      this.archiveModal.set({
        row,
        archive: arch,
        outcomeText: arch.outcomeContent || defaultOutcome
      });
    });
  }

  saveArchiveOutcome(): void {
    const ar = this.archiveModal();
    if (!ar) return;
    this.api.saveOutcome(ar.row.company, ar.row.role, ar.outcomeText).subscribe(() => {
      this.archiveModal.set(null);
      this.notice.set(`Saved outcome.md for ${ar.row.company}.`);
      this.load();
    });
  }
}
