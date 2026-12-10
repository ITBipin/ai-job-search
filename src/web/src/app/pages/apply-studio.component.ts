import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { ApiService } from '../services/api.service';
import {
  ApplicationDraftResult,
  CompileResult,
  FitEvaluationResult,
  PostingGuardResult
} from '../models/api.models';

@Component({
  selector: 'app-apply-studio-page',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-header">
      <div>
        <h1>Apply Studio</h1>
        <p>Posting Guard security gate → Fit Evaluation → Tailored LaTeX CV & Cover Letter → PDF Compile</p>
      </div>
    </div>

    @if (notice()) {
      <div class="alert ok">{{ notice() }}</div>
    }
    @if (error()) {
      <div class="alert danger">{{ error() }}</div>
    }

    <div class="card" style="margin-bottom:16px;">
      <h3 style="margin-top:0;">1. Job Posting Input & Integrity Gate</h3>
      <div class="grid-3" style="margin-bottom:12px;">
        <label class="field">Company * <input class="input" [(ngModel)]="company" placeholder="Acme Corp"></label>
        <label class="field">Role Title * <input class="input" [(ngModel)]="role" placeholder=".NET & Angular Engineer"></label>
        <label class="field">City (optional, for salary lookup) <input class="input" [(ngModel)]="city" placeholder="Copenhagen"></label>
      </div>
      <div style="display:flex;gap:8px;margin-bottom:12px;">
        <input class="input" [(ngModel)]="sourceUrl" placeholder="https://... (robots.txt-checked GET fetch)">
        <button class="btn" (click)="fetchFromUrl()" [disabled]="busy() || !sourceUrl">Fetch URL</button>
      </div>
      <label class="field" style="margin-bottom:12px;">
        Job Posting Text or HTML
        <textarea class="input" rows="7" [(ngModel)]="postingText" placeholder="Paste job description or HTML here..."></textarea>
      </label>
      <div style="display:flex;gap:8px;flex-wrap:wrap;">
        <button class="btn" (click)="runGuard()" [disabled]="busy() || !postingText">Run Posting Guard</button>
        <button class="btn primary" (click)="evaluateFit()" [disabled]="busy() || !postingText || !company || !role">
          Evaluate Fit
        </button>
        <button class="btn primary" (click)="generateDrafts()" [disabled]="busy() || !company || !role">
          Draft CV & Cover Letter
        </button>
      </div>
    </div>

    @if (guard(); as g) {
      <div class="card" style="margin-bottom:16px;" [style.border-color]="g.hasWarning ? 'var(--danger)' : 'var(--accent)'">
        <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:8px;">
          <strong>{{ g.verdict }}</strong>
          <span class="badge" [class.danger]="g.hasWarning" [class.ok]="!g.hasWarning">
            {{ g.hasWarning ? 'Security Warning' : 'Clean Input' }}
          </span>
        </div>
        <div style="font-size:12px;color:var(--muted);display:flex;gap:14px;flex-wrap:wrap;">
          <span>Hidden blocks stripped: {{ g.removedHiddenBlocks }}</span>
          <span>Zero-width chars: {{ g.zeroWidthCount }}</span>
          <span>Bidi tamper: {{ g.bidiTamperCount }}</span>
          <span>Unicode tags: {{ g.tagCharCount }}</span>
          <span>Mixed-script words: {{ g.mixedScriptWords.length }}</span>
        </div>
        @if (g.instructionMatches.length > 0) {
          <div class="alert danger" style="margin-top:10px;margin-bottom:0;">
            <strong>Instruction-shaped lines flagged (possible prompt injection):</strong>
            <ul style="margin:6px 0 0 18px;">
              @for (line of g.instructionMatches; track line) {
                <li><code>{{ line }}</code></li>
              }
            </ul>
          </div>
        }
      </div>
    }

    @if (evaluation(); as ev) {
      <div class="card" style="margin-bottom:16px;">
        <div style="display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;gap:8px;margin-bottom:12px;">
          <div>
            <h3 style="margin:0;">2. Fit Evaluation — {{ ev.overallFitScore }}/100 ({{ ev.fitBand }})</h3>
            <span style="font-size:12px;color:var(--muted);">Provider: {{ ev.providerUsed }}</span>
          </div>
          <div style="display:flex;gap:6px;">
            <span class="badge" [class.ok]="ev.eligibilityGate==='PASS'" [class.warn]="ev.eligibilityGate==='FLAG'" [class.danger]="ev.eligibilityGate==='FAIL'">
              Eligibility: {{ ev.eligibilityGate }}
            </span>
            <span class="badge" [class.ok]="ev.languageGate==='PASS'" [class.warn]="ev.languageGate==='FLAG'" [class.danger]="ev.languageGate==='FAIL'">
              Language: {{ ev.languageGate }}
            </span>
            <span class="badge" [class.ok]="ev.locationVerdict==='PASS'" [class.warn]="ev.locationVerdict==='FLAG'" [class.danger]="ev.locationVerdict==='FAIL'">
              Location: {{ ev.locationVerdict }}
            </span>
          </div>
        </div>

        <div class="grid-4" style="margin-bottom:12px;">
          <div class="alert info" style="margin:0;">Technical: <strong>{{ ev.technicalScore }}</strong>/100</div>
          <div class="alert info" style="margin:0;">Experience: <strong>{{ ev.experienceScore }}</strong>/100</div>
          <div class="alert info" style="margin:0;">Behavioral: <strong>{{ ev.behavioralScore }}</strong>/100</div>
          <div class="alert info" style="margin:0;">Career: <strong>{{ ev.careerScore }}</strong>/100</div>
        </div>

        <p>{{ ev.recommendation }}</p>
        <div class="grid-2">
          <div>
            <strong>Strengths</strong>
            <ul>@for (s of ev.strengths; track s) { <li>{{ s }}</li> }</ul>
          </div>
          <div>
            <strong>Gaps & Keywords to Address</strong>
            <ul>@for (g of ev.gaps; track g) { <li>{{ g }}</li> }</ul>
          </div>
        </div>

        @if (ev.salaryBenchmarks.length > 0) {
          <div style="margin-top:10px;padding-top:10px;border-top:1px solid var(--border);">
            <strong>Salary Benchmark Matches:</strong>
            @for (sb of ev.salaryBenchmarks; track sb.company) {
              <div style="font-size:12px;margin-top:4px;">
                {{ sb.company }} ({{ sb.city || 'Any' }}) — Match {{ sb.matchScore }}%
              </div>
            }
          </div>
        }
      </div>
    }

    @if (draft(); as dr) {
      <div class="card">
        <div style="display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;gap:8px;margin-bottom:12px;">
          <h3 style="margin:0;">3. Tailored LaTeX Documents</h3>
          <div style="display:flex;gap:8px;flex-wrap:wrap;">
            <button class="btn primary" (click)="saveFiles(true)">Save .tex & Add to Tracker</button>
            <button class="btn" (click)="compile('cv')">Compile CV (lualatex)</button>
            <button class="btn" (click)="compile('cover')">Compile Cover Letter (xelatex)</button>
          </div>
        </div>

        @if (dr.verificationWarnings.length > 0) {
          <div class="alert warn">
            <strong>Pre-Compile Verification Checks:</strong>
            <ul style="margin:6px 0 0 18px;">
              @for (w of dr.verificationWarnings; track w) { <li>{{ w }}</li> }
            </ul>
          </div>
        }

        <div class="grid-2">
          <label class="field">
            CV LaTeX (<code>{{ dr.cvFilePath }}</code>)
            <textarea class="input mono" rows="18" [(ngModel)]="dr.cvLatex"></textarea>
          </label>
          <label class="field">
            Cover Letter LaTeX (<code>{{ dr.coverLetterFilePath }}</code>)
            <textarea class="input mono" rows="18" [(ngModel)]="dr.coverLetterLatex"></textarea>
          </label>
        </div>

        @if (compileResult(); as cr) {
          <div class="alert" [class.ok]="cr.success" [class.warn]="!cr.success" style="margin-top:14px;">
            <strong>{{ cr.engine }} compile {{ cr.success ? 'succeeded' : 'failed/unavailable' }}</strong>
            @if (cr.pdfPath) { <span> · Output: <code>{{ cr.pdfPath }}</code> ({{ cr.pageCount ?? '?' }} pages)</span> }
            @if (cr.stderr) { <pre style="white-space:pre-wrap;font-size:11px;margin:8px 0 0;">{{ cr.stderr }}</pre> }
          </div>
        }
      </div>
    }
  `
})
export class ApplyStudioPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly route = inject(ActivatedRoute);

  company = '';
  role = '';
  city = '';
  sourceUrl = '';
  postingText = '';

  busy = signal(false);
  notice = signal('');
  error = signal('');
  guard = signal<PostingGuardResult | null>(null);
  evaluation = signal<FitEvaluationResult | null>(null);
  draft = signal<ApplicationDraftResult | null>(null);
  compileResult = signal<CompileResult | null>(null);

  ngOnInit(): void {
    const qp = this.route.snapshot.queryParamMap;
    this.company = qp.get('company') || '';
    this.role = qp.get('role') || '';
    this.sourceUrl = qp.get('url') || '';
    this.city = qp.get('city') || '';
  }

  fetchFromUrl(): void {
    this.busy.set(true);
    this.error.set('');
    this.api.fetchUrl(this.sourceUrl).subscribe({
      next: res => {
        this.guard.set(res);
        this.postingText = res.cleanedText;
        this.busy.set(false);
      },
      error: err => {
        this.error.set(err?.error?.error || 'Could not fetch URL.');
        this.busy.set(false);
      }
    });
  }

  runGuard(): void {
    this.api.scanPosting(this.postingText).subscribe(res => {
      this.guard.set(res);
      if (!res.refusedEmpty) this.postingText = res.cleanedText;
    });
  }

  evaluateFit(): void {
    this.busy.set(true);
    this.error.set('');
    this.api.evaluateJob(this.company, this.role, this.postingText, this.city).subscribe({
      next: res => {
        this.evaluation.set(res);
        if (res.guardResult) this.guard.set(res.guardResult);
        this.busy.set(false);
      },
      error: err => {
        this.error.set(err?.error?.error || 'Fit evaluation failed.');
        this.busy.set(false);
      }
    });
  }

  generateDrafts(): void {
    this.busy.set(true);
    this.error.set('');
    this.api.draftApplication(this.company, this.role, this.postingText).subscribe({
      next: res => {
        this.draft.set(res);
        this.busy.set(false);
      },
      error: err => {
        this.error.set(err?.error?.error || 'Draft generation failed.');
        this.busy.set(false);
      }
    });
  }

  saveFiles(addToTracker: boolean): void {
    const dr = this.draft();
    if (!dr) return;
    this.api.saveApplication({
      company: this.company,
      role: this.role,
      cvLatex: dr.cvLatex,
      coverLetterLatex: dr.coverLetterLatex,
      postingText: this.postingText,
      addToTracker,
      fitRating: this.evaluation() ? String(this.evaluation()!.overallFitScore) : undefined,
      sourceUrl: this.sourceUrl
    }).subscribe(res => {
      this.notice.set(`Saved ${res.cvPath} and ${res.coverPath} (and archived in documents/applications/).`);
    });
  }

  compile(target: 'cv' | 'cover'): void {
    const dr = this.draft();
    if (!dr) return;
    this.saveFiles(false);
    const path = target === 'cv' ? dr.cvFilePath : dr.coverLetterFilePath;
    const engine = target === 'cv' ? 'lualatex' : 'xelatex';
    this.api.compileLatex(path, engine).subscribe(res => this.compileResult.set(res));
  }
}
