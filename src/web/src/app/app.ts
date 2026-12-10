import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { ApiService } from './services/api.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.scss'
})
export class App implements OnInit {
  private readonly api = inject(ApiService);

  dark = signal(false);
  providerBadge = signal('Deterministic');

  ngOnInit(): void {
    const saved = localStorage.getItem('ai-job-search-theme');
    if (saved === 'dark') {
      this.dark.set(true);
      document.documentElement.setAttribute('data-theme', 'dark');
    }
    this.api.getSettings().subscribe({
      next: s => {
        this.providerBadge.set(s.hasApiKey && s.provider !== 'None' ? `${s.provider}` : 'Deterministic');
      },
      error: () => {}
    });
  }

  toggleTheme(): void {
    const next = !this.dark();
    this.dark.set(next);
    document.documentElement.setAttribute('data-theme', next ? 'dark' : 'light');
    localStorage.setItem('ai-job-search-theme', next ? 'dark' : 'light');
  }
}
