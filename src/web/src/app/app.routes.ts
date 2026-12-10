import { Routes } from '@angular/router';
import { DashboardPage } from './pages/dashboard.component';
import { TrackerPage } from './pages/tracker.component';
import { JobsPage } from './pages/jobs.component';
import { ApplyStudioPage } from './pages/apply-studio.component';
import { InterviewUpskillPage } from './pages/interview-upskill.component';
import { SalaryPage } from './pages/salary.component';
import { ProfilePage } from './pages/profile.component';
import { SettingsPage } from './pages/settings.component';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  { path: 'dashboard', component: DashboardPage },
  { path: 'tracker', component: TrackerPage },
  { path: 'jobs', component: JobsPage },
  { path: 'apply', component: ApplyStudioPage },
  { path: 'interview-upskill', component: InterviewUpskillPage },
  { path: 'salary', component: SalaryPage },
  { path: 'profile', component: ProfilePage },
  { path: 'settings', component: SettingsPage },
  { path: '**', redirectTo: 'dashboard' }
];
