export interface TrackerRow {
  rowIndex: number;
  date: string;
  company: string;
  sector: string;
  role: string;
  roleType: string;
  channel: string;
  status: string;
  contactPerson: string;
  fitRating: string;
  notes: string;
  cvFile: string;
  coverLetterFile: string;
  source: string;
  deadline: string;
  bucket?: string;
  furthestStageIndex?: number;
  furthestStageName?: string;
  daysQuiet?: number | null;
  followUpsSent?: number;
  needsFollowUp?: boolean;
  isStale?: boolean;
  deadlineUrgency?: 'none' | 'urgent' | 'passed';
  archiveFolder?: string;
  hasArchive?: boolean;
}

export interface FunnelStep {
  label: string;
  count: number;
}

export interface LabelCount {
  label: string;
  count: number;
}

export interface TimelineBucket {
  label: string;
  isoDate: string;
  count: number;
}

export interface DashboardReport {
  today: string;
  totalApplications: number;
  totalSent: number;
  activeCount: number;
  draftedCount: number;
  interviewCount: number;
  offerCount: number;
  hiredCount: number;
  closedCount: number;
  progressRate: string;
  rejectionRate: string;
  statusCounts: Record<string, number>;
  funnel: FunnelStep[];
  sectors: LabelCount[];
  channels: LabelCount[];
  timelineUnit: string;
  timeline: TimelineBucket[];
  quietFollowUps: TrackerRow[];
  urgentDeadlines: TrackerRow[];
  rows: TrackerRow[];
  unknownStatuses: string[];
}

export interface StageChecklistItem {
  label: string;
  completed: boolean;
}

export interface ApplicationArchive {
  folderName: string;
  folderPath: string;
  jobPostingContent?: string;
  outcomeContent?: string;
  cvFileName?: string;
  cvContent?: string;
  coverLetterFileName?: string;
  coverLetterContent?: string;
  stages: StageChecklistItem[];
  extraFiles: string[];
}

export interface SeenJobEntry {
  title?: string;
  company?: string;
  url?: string;
  portal?: string;
  location?: string;
  deadline?: string;
  status?: string;
  fit_score?: number;
  fit_band?: string;
  technical_score?: number;
  experience_score?: number;
  behavioral_score?: number;
  career_score?: number;
  eligibility_gate?: string;
  language_gate?: string;
  language_note?: string;
  location_verdict?: string;
  strengths?: string[];
  gaps?: string[];
  summary?: string;
  first_seen?: string;
  ranked_at?: string;
}

export interface JobCandidateDto {
  key: string;
  entry: SeenJobEntry;
  alreadyInTracker: boolean;
  deadlineUrgency: 'none' | 'urgent' | 'passed';
}

export interface StoreJobsResult {
  added: number;
  alreadySeen: number;
  alreadyApplied: number;
  repeatedInBatch: number;
  invalidErrors: string[];
  addedKeys: string[];
}

export interface PostingGuardResult {
  verdict: string;
  hasWarning: boolean;
  refusedEmpty: boolean;
  cleanedText: string;
  removedHiddenBlocks: number;
  zeroWidthCount: number;
  bidiCount: number;
  bidiTamperCount: number;
  tagCharCount: number;
  variationCount: number;
  instructionMatches: string[];
  hiddenBlockExcerpts: string[];
  hiddenUrls: string[];
  mixedScriptWords: string[];
  invisibleTextExcerpts: string[];
}

export interface SalaryCategoryMetric {
  count?: number;
  index?: number | string;
}

export interface SalaryMatchResult {
  company: string;
  city?: string;
  matchScore: number;
  categories: Record<string, SalaryCategoryMetric>;
  baseline: number;
  indexLabel: string;
}

export interface SalaryDataset {
  metadata: {
    source: string;
    index_baseline: number;
    index_label: string;
    baseline_description: string;
  };
  companies: Array<{
    company: string;
    city?: string;
    categories: Record<string, SalaryCategoryMetric>;
  }>;
}

export interface FitEvaluationResult {
  company: string;
  role: string;
  eligibilityGate: string;
  eligibilityReason: string;
  languageGate: string;
  languageNote: string;
  locationVerdict: string;
  technicalScore: number;
  experienceScore: number;
  behavioralScore: number;
  careerScore: number;
  overallFitScore: number;
  fitBand: string;
  matchedKeywords: string[];
  missingKeywords: string[];
  strengths: string[];
  gaps: string[];
  recommendation: string;
  usedAi: boolean;
  providerUsed: string;
  guardResult?: PostingGuardResult;
  salaryBenchmarks: SalaryMatchResult[];
}

export interface ApplicationDraftResult {
  company: string;
  role: string;
  cvFilePath: string;
  coverLetterFilePath: string;
  cvLatex: string;
  coverLetterLatex: string;
  verificationWarnings: string[];
  usedAi: boolean;
}

export interface CompileResult {
  success: boolean;
  engine: string;
  pdfPath?: string;
  pageCount?: number;
  stdout: string;
  stderr: string;
  extractedText?: string;
}

export interface CandidateProfileDto {
  name: string;
  location: string;
  cvLanguage: string;
  status: string;
  linkedInHeadline: string;
  workAuthorization: string;
  permitLimits: string;
  primarySkills: string;
  secondarySkills: string;
  domainExpertise: string;
  softwareTools: string;
  languages: Array<{ language: string; level: string }>;
  claudeMdRaw: string;
  skillFiles: Record<string, string>;
}

export interface InterviewPrepDto {
  company: string;
  role: string;
  stage: string;
  markdownPack: string;
  questions: Array<{ question: string; category: string; suggestedAngle: string }>;
  savedPath?: string;
  usedAi: boolean;
}

export interface UpskillReportDto {
  generatedAt: string;
  analyzedPostings: number;
  topGaps: Array<{ skill: string; demandCount: number; priority: string; recommendation: string }>;
  markdownReport: string;
  savedPath?: string;
  usedAi: boolean;
}

export interface AiSettingsView {
  provider: string;
  model: string;
  baseUrl: string;
  hasApiKey: boolean;
  maskedApiKey: string;
  workspaceRoot: string;
}
