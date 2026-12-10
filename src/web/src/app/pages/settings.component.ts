import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../services/api.service';
import { AiSettingsView } from '../models/api.models';

@Component({
  selector: 'app-settings-page',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-header">
      <div>
        <h1>Workspace & AI Provider Settings</h1>
        <p>Optional LLM integration (saved locally in gitignored <code>appsettings.Local.json</code>). Works offline without an API key too.</p>
      </div>
    </div>

    @if (notice()) {
      <div class="alert ok">{{ notice() }}</div>
    }

    @if (view(); as v) {
      <div class="card" style="max-width:680px;">
        <div class="alert info" style="margin-bottom:16px;">
          <strong>Workspace Root:</strong> <code>{{ v.workspaceRoot }}</code><br>
          <strong>Current Key Status:</strong> {{ v.hasApiKey ? ('Configured (' + v.maskedApiKey + ')') : 'Not configured (Deterministic mode)' }}
        </div>

        <div style="display:flex;flex-direction:column;gap:14px;">
          <label class="field">
            AI Provider
            <select class="input" [(ngModel)]="provider">
              <option value="None">None (Deterministic Tools Only)</option>
              <option value="Gemini">Google Gemini</option>
              <option value="OpenAI">OpenAI</option>
              <option value="Anthropic">Anthropic Claude</option>
              <option value="Custom">Custom OpenAI-Compatible Endpoint</option>
            </select>
          </label>

          <label class="field">
            Model Name
            <input class="input" [(ngModel)]="model" placeholder="e.g. gemini-2.5-flash, gpt-4o-mini, claude-3-5-sonnet-latest">
          </label>

          @if (provider === 'Custom') {
            <label class="field">
              Base URL
              <input class="input" [(ngModel)]="baseUrl" placeholder="https://api.example.com/v1">
            </label>
          }

          <label class="field">
            API Key (leave blank to keep existing key)
            <input class="input" type="password" [(ngModel)]="apiKey" placeholder="Paste API key...">
          </label>

          <div style="display:flex;justify-content:flex-end;gap:8px;">
            <button class="btn primary" (click)="save()">Save Settings</button>
          </div>
        </div>
      </div>
    }
  `
})
export class SettingsPage implements OnInit {
  private readonly api = inject(ApiService);

  view = signal<AiSettingsView | null>(null);
  notice = signal('');
  provider = 'None';
  model = '';
  baseUrl = '';
  apiKey = '';

  ngOnInit(): void {
    this.api.getSettings().subscribe(v => {
      this.view.set(v);
      this.provider = v.provider || 'None';
      this.model = v.model || '';
      this.baseUrl = v.baseUrl || '';
    });
  }

  save(): void {
    this.api.saveSettings({
      provider: this.provider,
      model: this.model,
      apiKey: this.apiKey,
      baseUrl: this.baseUrl
    }).subscribe(v => {
      this.view.set(v);
      this.apiKey = '';
      this.notice.set('Settings saved to src/AiJobSearch.Api/appsettings.Local.json');
    });
  }
}
