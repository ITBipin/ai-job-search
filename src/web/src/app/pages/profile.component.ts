import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../services/api.service';
import { CandidateProfileDto } from '../models/api.models';

@Component({
  selector: 'app-profile-page',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-header">
      <div>
        <h1>Candidate Profile, Documents & Templates</h1>
        <p>Single source of truth synced directly with <code>CLAUDE.md</code> and <code>.claude/skills/job-application-assistant/</code>.</p>
      </div>
      <div style="display:flex;gap:8px;">
        <button class="btn" [class.primary]="tab() === 'quick'" (click)="tab.set('quick')">Profile Form</button>
        <button class="btn" [class.primary]="tab() === 'markdown'" (click)="tab.set('markdown')">Markdown Files</button>
        <button class="btn" [class.primary]="tab() === 'docs'" (click)="tab.set('docs')">Documents & Templates</button>
      </div>
    </div>

    @if (notice()) {
      <div class="alert ok">{{ notice() }}</div>
    }

    @if (profile(); as p) {
      @if (tab() === 'quick') {
        <div class="card">
          <div class="grid-2" style="margin-bottom:14px;">
            <label class="field">Full Name <input class="input" [(ngModel)]="p.name"></label>
            <label class="field">Location & Commute <input class="input" [(ngModel)]="p.location"></label>
            <label class="field">CV Language <input class="input" [(ngModel)]="p.cvLanguage"></label>
            <label class="field">Employment Status <input class="input" [(ngModel)]="p.status"></label>
            <label class="field">LinkedIn Headline <input class="input" [(ngModel)]="p.linkedInHeadline"></label>
            <label class="field">Work Authorization <input class="input" [(ngModel)]="p.workAuthorization"></label>
          </div>
          <div class="grid-2" style="margin-bottom:14px;">
            <label class="field">Primary Skills <textarea class="input" rows="3" [(ngModel)]="p.primarySkills"></textarea></label>
            <label class="field">Secondary Skills <textarea class="input" rows="3" [(ngModel)]="p.secondarySkills"></textarea></label>
            <label class="field">Domain Expertise <textarea class="input" rows="3" [(ngModel)]="p.domainExpertise"></textarea></label>
            <label class="field">Software & Tools <textarea class="input" rows="3" [(ngModel)]="p.softwareTools"></textarea></label>
          </div>
          <div style="display:flex;justify-content:flex-end;">
            <button class="btn primary" (click)="saveQuick()">Save Quick Fields to CLAUDE.md</button>
          </div>
        </div>
      } @else if (tab() === 'markdown') {
        <div class="card">
          <div style="display:flex;gap:10px;align-items:center;margin-bottom:12px;">
            <select class="input" style="max-width:340px;" [ngModel]="selectedFile()" (ngModelChange)="selectMd($event)">
              <option value="CLAUDE.md">CLAUDE.md (Master Profile)</option>
              @for (fn of skillFileNames(); track fn) {
                <option [value]="fn">.claude/skills/.../{{ fn }}</option>
              }
            </select>
            <button class="btn primary" (click)="saveActiveMd()">Save File</button>
          </div>
          <textarea class="input mono" rows="22" [(ngModel)]="activeMdContent"></textarea>
        </div>
      } @else {
        <div class="grid-2">
          <div class="card">
            <h3 style="margin-top:0;">Workspace Documents (<code>documents/</code>)</h3>
            @for (folder of docFolders(); track folder.key) {
              <div style="margin-bottom:12px;">
                <strong>{{ folder.key }}/</strong>
                @if (folder.files.length === 0) {
                  <span style="color:var(--muted);font-size:12px;margin-left:8px;">(empty)</span>
                } @else {
                  <ul style="margin:4px 0 0 18px;font-size:12px;">
                    @for (f of folder.files; track f) { <li><code>{{ f }}</code></li> }
                  </ul>
                }
              </div>
            }
          </div>
          <div class="card">
            <h3 style="margin-top:0;">Registered Templates</h3>
            @for (t of templates(); track t.path) {
              <div style="padding:8px 0;border-top:1px solid var(--border);display:flex;justify-content:space-between;">
                <div>
                  <strong>{{ t.name }}</strong>
                  <div style="font-size:12px;color:var(--muted);"><code>{{ t.path }}</code></div>
                </div>
                <span class="badge info">{{ t.kind }} · {{ t.engine }}</span>
              </div>
            }
          </div>
        </div>
      }
    }
  `
})
export class ProfilePage implements OnInit {
  private readonly api = inject(ApiService);

  tab = signal<'quick' | 'markdown' | 'docs'>('quick');
  profile = signal<CandidateProfileDto | null>(null);
  selectedFile = signal('CLAUDE.md');
  activeMdContent = '';
  notice = signal('');
  documents = signal<Record<string, string[]>>({});
  templates = signal<Array<{ kind: string; name: string; path: string; engine: string }>>([]);

  ngOnInit(): void {
    this.api.getProfile().subscribe(p => {
      this.profile.set(p);
      this.activeMdContent = p.claudeMdRaw;
    });
    this.api.getDocuments().subscribe(d => this.documents.set(d));
    this.api.getTemplates().subscribe(t => this.templates.set(t));
  }

  skillFileNames(): string[] {
    return Object.keys(this.profile()?.skillFiles ?? {}).sort();
  }

  docFolders(): Array<{ key: string; files: string[] }> {
    return Object.entries(this.documents()).map(([key, files]) => ({ key, files }));
  }

  saveQuick(): void {
    const p = this.profile();
    if (!p) return;
    this.api.updateQuickProfile(p).subscribe(updated => {
      this.profile.set(updated);
      this.notice.set('Updated CLAUDE.md profile fields.');
    });
  }

  selectMd(file: string): void {
    this.selectedFile.set(file);
    const p = this.profile();
    if (!p) return;
    this.activeMdContent = file === 'CLAUDE.md' ? p.claudeMdRaw : (p.skillFiles[file] ?? '');
  }

  saveActiveMd(): void {
    const file = this.selectedFile();
    if (file === 'CLAUDE.md') {
      this.api.saveClaudeMd(this.activeMdContent).subscribe(() => {
        this.notice.set('Saved CLAUDE.md.');
        this.api.getProfile().subscribe(p => this.profile.set(p));
      });
    } else {
      this.api.saveSkillFile(file, this.activeMdContent).subscribe(() => {
        this.notice.set(`Saved ${file}.`);
        this.api.getProfile().subscribe(p => this.profile.set(p));
      });
    }
  }
}
