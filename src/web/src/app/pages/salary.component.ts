import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../services/api.service';
import { SalaryMatchResult } from '../models/api.models';

@Component({
  selector: 'app-salary-page',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-header">
      <div>
        <h1>Salary Benchmarks</h1>
        <p>Fuzzy company salary lookup backed by <code>salary_data.json</code> (Nordic & suffix normalization supported).</p>
      </div>
    </div>

    @if (status(); as st) {
      <div class="alert" [class.ok]="st.exists" [class.info]="!st.exists">
        @if (st.exists) {
          <strong>Dataset loaded:</strong> {{ st.companyCount }} companies · Source: {{ st.metadata?.source || 'Custom' }}
          (Baseline: {{ st.metadata?.index_baseline }} {{ st.metadata?.index_label }})
        } @else {
          <code>salary_data.json</code> is not created yet. You can create a sample dataset below or place your own JSON file in the repository root.
          <button class="btn sm primary" style="margin-left:10px;" (click)="createSample()">Initialize Sample salary_data.json</button>
        }
      </div>
    }

    <div class="card" style="margin-bottom:16px;">
      <div style="display:flex;gap:10px;flex-wrap:wrap;align-items:flex-end;">
        <label class="field" style="flex:1;min-width:220px;">
          Company Name
          <input class="input" [(ngModel)]="query" (keyup.enter)="search()" placeholder="e.g. Novo Nordisk, Ørsted">
        </label>
        <label class="field" style="width:200px;">
          City Filter (optional)
          <input class="input" [(ngModel)]="city" (keyup.enter)="search()" placeholder="e.g. Copenhagen">
        </label>
        <button class="btn primary" (click)="search()" [disabled]="!query">Lookup</button>
      </div>
    </div>

    @if (searched()) {
      <div class="card">
        <h3 style="margin-top:0;">Results ({{ matches().length }})</h3>
        @if (matches().length === 0) {
          <p style="color:var(--muted);">No matching companies found in <code>salary_data.json</code>.</p>
        } @else {
          @for (m of matches(); track m.company) {
            <div style="padding:12px 0;border-top:1px solid var(--border);">
              <div style="display:flex;justify-content:space-between;align-items:center;">
                <strong>{{ m.company }} @if (m.city) { <span style="color:var(--muted);font-weight:400;">— {{ m.city }}</span> }</strong>
                <span class="badge ok">Match {{ m.matchScore }}%</span>
              </div>
              <div style="display:flex;gap:12px;flex-wrap:wrap;margin-top:8px;">
                @for (cat of categoryEntries(m.categories); track cat.key) {
                  <div class="badge info">
                    {{ cat.key }}: {{ m.indexLabel }} {{ cat.val.index ?? 'n/a' }}
                    @if (cat.val.count) { (n={{ cat.val.count }}) }
                  </div>
                }
              </div>
            </div>
          }
        }
      </div>
    }
  `
})
export class SalaryPage implements OnInit {
  private readonly api = inject(ApiService);

  status = signal<any>(null);
  query = '';
  city = '';
  matches = signal<SalaryMatchResult[]>([]);
  searched = signal(false);

  ngOnInit(): void {
    this.loadStatus();
  }

  loadStatus(): void {
    this.api.getSalaryStatus().subscribe(s => this.status.set(s));
  }

  search(): void {
    if (!this.query.trim()) return;
    this.api.lookupSalary(this.query.trim(), this.city.trim() || undefined).subscribe(res => {
      this.matches.set(res);
      this.searched.set(true);
    });
  }

  createSample(): void {
    this.api.saveSalaryDataset({
      metadata: {
        source: 'Sample Benchmark Dataset',
        index_baseline: 100,
        index_label: 'Index',
        baseline_description: 'Index 100 = market median'
      },
      companies: [
        {
          company: 'Example Tech A/S',
          city: 'Copenhagen',
          categories: {
            all_employees: { count: 240, index: 106.4 },
            engineering: { count: 85, index: 111.2 }
          }
        }
      ]
    }).subscribe(() => this.loadStatus());
  }

  categoryEntries(cats: Record<string, any>): Array<{ key: string; val: any }> {
    return Object.entries(cats || {}).map(([key, val]) => ({ key, val }));
  }
}
