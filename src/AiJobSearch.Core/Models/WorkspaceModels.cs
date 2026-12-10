using System.Text.Json.Serialization;

namespace AiJobSearch.Core.Models;

public static class TrackerVocabulary
{
    public static readonly string[] CsvHeaders =
    [
        "date", "company", "sector", "role", "role_type", "channel",
        "status", "contact_person", "fit_rating", "notes", "cv_file",
        "cover_letter_file", "source", "deadline"
    ];

    public static readonly string[] AllStatuses =
    [
        "drafted", "applied", "interview", "offer",
        "hired", "rejected", "no_response", "offer_declined", "withdrawn"
    ];

    public static readonly HashSet<string> FinalStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "hired", "rejected", "no_response", "no response", "offer_declined", "offer declined", "withdrawn"
    };

    public static readonly string[] Stages =
    [
        "Application screen",
        "Recruiter screen",
        "Technical round",
        "Case or presentation",
        "Final round",
        "Offer",
        "Hired"
    ];

    public static readonly string[] StatusBuckets =
    [
        "Drafted", "Active", "Interview", "Offer", "Hired", "Rejected/Closed"
    ];

    public static string NormalizeStatus(string? status)
    {
        var s = (status ?? "").Trim().ToLowerInvariant();
        return s switch
        {
            "no response" => "no_response",
            "offer declined" => "offer_declined",
            "" => "applied",
            _ => s
        };
    }

    public static string BucketFor(string? status)
    {
        return NormalizeStatus(status) switch
        {
            "drafted" => "Drafted",
            "applied" => "Active",
            "interview" => "Interview",
            "offer" => "Offer",
            "hired" => "Hired",
            _ => "Rejected/Closed"
        };
    }

    public static bool IsFinal(string? status) =>
        FinalStatuses.Contains((status ?? "").Trim());
}

public sealed record TrackerRow
{
    public int RowIndex { get; init; }
    public string Date { get; set; } = "";
    public string Company { get; set; } = "";
    public string Sector { get; set; } = "";
    public string Role { get; set; } = "";
    public string RoleType { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Status { get; set; } = "applied";
    public string ContactPerson { get; set; } = "";
    public string FitRating { get; set; } = "";
    public string Notes { get; set; } = "";
    public string CvFile { get; set; } = "";
    public string CoverLetterFile { get; set; } = "";
    public string Source { get; set; } = "";
    public string Deadline { get; set; } = "";

    // Derived properties
    public string Bucket { get; set; } = "Active";
    public int FurthestStageIndex { get; set; }
    public string FurthestStageName { get; set; } = "Application screen";
    public int? DaysQuiet { get; set; }
    public int FollowUpsSent { get; set; }
    public bool NeedsFollowUp { get; set; }
    public bool IsStale { get; set; }
    public string DeadlineUrgency { get; set; } = "none"; // none | urgent | passed
    public string ArchiveFolder { get; set; } = "";
    public bool HasArchive { get; set; }
}

public sealed record ApplicationArchive
{
    public string FolderName { get; init; } = "";
    public string FolderPath { get; init; } = "";
    public string? JobPostingContent { get; set; }
    public string? OutcomeContent { get; set; }
    public string? CvFileName { get; set; }
    public string? CvContent { get; set; }
    public string? CoverLetterFileName { get; set; }
    public string? CoverLetterContent { get; set; }
    public List<StageChecklistItem> Stages { get; set; } = [];
    public List<string> ExtraFiles { get; set; } = [];
}

public sealed record StageChecklistItem(string Label, bool Completed);

public sealed record DashboardReport
{
    public string Today { get; init; } = "";
    public int TotalApplications { get; init; }
    public int TotalSent { get; init; }
    public int ActiveCount { get; init; }
    public int DraftedCount { get; init; }
    public int InterviewCount { get; init; }
    public int OfferCount { get; init; }
    public int HiredCount { get; init; }
    public int ClosedCount { get; init; }
    public string ProgressRate { get; init; } = "n/a";
    public string RejectionRate { get; init; } = "n/a";
    public Dictionary<string, int> StatusCounts { get; init; } = new();
    public List<FunnelStep> Funnel { get; init; } = [];
    public List<LabelCount> Sectors { get; init; } = [];
    public List<LabelCount> Channels { get; init; } = [];
    public string TimelineUnit { get; init; } = "week";
    public List<TimelineBucket> Timeline { get; init; } = [];
    public List<TrackerRow> QuietFollowUps { get; init; } = [];
    public List<TrackerRow> UrgentDeadlines { get; init; } = [];
    public List<TrackerRow> Rows { get; init; } = [];
    public List<string> UnknownStatuses { get; init; } = [];
}

public sealed record FunnelStep(string Label, int Count);
public sealed record LabelCount(string Label, int Count);
public sealed record TimelineBucket(string Label, string IsoDate, int Count);

public sealed class SeenJobsDocument
{
    [JsonPropertyName("seen")]
    public Dictionary<string, SeenJobEntry> Seen { get; set; } = new(StringComparer.Ordinal);
}

public sealed class SeenJobEntry
{
    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("company")]
    public string? Company { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("portal")]
    public string? Portal { get; set; }

    [JsonPropertyName("location")]
    public string? Location { get; set; }

    [JsonPropertyName("deadline")]
    public string? Deadline { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; } = "new";

    [JsonPropertyName("fit_score")]
    public int? FitScore { get; set; }

    [JsonPropertyName("fit_band")]
    public string? FitBand { get; set; }

    [JsonPropertyName("technical_score")]
    public int? TechnicalScore { get; set; }

    [JsonPropertyName("experience_score")]
    public int? ExperienceScore { get; set; }

    [JsonPropertyName("behavioral_score")]
    public int? BehavioralScore { get; set; }

    [JsonPropertyName("career_score")]
    public int? CareerScore { get; set; }

    [JsonPropertyName("eligibility_gate")]
    public string? EligibilityGate { get; set; }

    [JsonPropertyName("language_gate")]
    public string? LanguageGate { get; set; }

    [JsonPropertyName("language_note")]
    public string? LanguageNote { get; set; }

    [JsonPropertyName("location_verdict")]
    public string? LocationVerdict { get; set; }

    [JsonPropertyName("strengths")]
    public List<string>? Strengths { get; set; }

    [JsonPropertyName("gaps")]
    public List<string>? Gaps { get; set; }

    [JsonPropertyName("summary")]
    public string? Summary { get; set; }

    [JsonPropertyName("first_seen")]
    public string? FirstSeen { get; set; }

    [JsonPropertyName("ranked_at")]
    public string? RankedAt { get; set; }

    [JsonPropertyName("fetch_attempts")]
    public int? FetchAttempts { get; set; }

    [JsonPropertyName("first_unreachable")]
    public string? FirstUnreachable { get; set; }

    [JsonPropertyName("last_fetch_error")]
    public string? LastFetchError { get; set; }

    [JsonExtensionData]
    public Dictionary<string, object?>? Extra { get; set; }
}

public sealed record JobCandidateDto(
    string Key,
    SeenJobEntry Entry,
    bool AlreadyInTracker,
    string DeadlineUrgency
);

public sealed record StoreJobsResult(
    int Added,
    int AlreadySeen,
    int AlreadyApplied,
    int RepeatedInBatch,
    List<string> InvalidErrors,
    List<string> AddedKeys
);

public sealed record PostingGuardResult
{
    public string Verdict { get; init; } = "";
    public bool HasWarning { get; init; }
    public bool RefusedEmpty { get; init; }
    public string CleanedText { get; init; } = "";
    public int RemovedHiddenBlocks { get; init; }
    public int ZeroWidthCount { get; init; }
    public int BidiCount { get; init; }
    public int BidiTamperCount { get; init; }
    public int TagCharCount { get; init; }
    public int VariationCount { get; init; }
    public List<string> InstructionMatches { get; init; } = [];
    public List<string> HiddenBlockExcerpts { get; init; } = [];
    public List<string> HiddenUrls { get; init; } = [];
    public List<string> MixedScriptWords { get; init; } = [];
    public List<string> InvisibleTextExcerpts { get; init; } = [];
}

public sealed class SalaryDataset
{
    [JsonPropertyName("metadata")]
    public SalaryMetadata Metadata { get; set; } = new();

    [JsonPropertyName("companies")]
    public List<SalaryCompanyEntry> Companies { get; set; } = [];
}

public sealed class SalaryMetadata
{
    [JsonPropertyName("source")]
    public string Source { get; set; } = "";

    [JsonPropertyName("index_baseline")]
    public double IndexBaseline { get; set; } = 100;

    [JsonPropertyName("index_label")]
    public string IndexLabel { get; set; } = "Index";

    [JsonPropertyName("baseline_description")]
    public string BaselineDescription { get; set; } = "";
}

public sealed class SalaryCompanyEntry
{
    [JsonPropertyName("company")]
    public string Company { get; set; } = "";

    [JsonPropertyName("city")]
    public string? City { get; set; }

    [JsonPropertyName("categories")]
    public Dictionary<string, SalaryCategoryMetric> Categories { get; set; } = new();
}

public sealed class SalaryCategoryMetric
{
    [JsonPropertyName("count")]
    public double? Count { get; set; }

    [JsonPropertyName("index")]
    public object? Index { get; set; }
}

public sealed record SalaryMatchResult(
    string Company,
    string? City,
    int MatchScore,
    Dictionary<string, SalaryCategoryMetric> Categories,
    double Baseline,
    string IndexLabel
);

public sealed record CandidateProfileDto
{
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    public string CvLanguage { get; set; } = "English";
    public string Status { get; set; } = "";
    public string LinkedInHeadline { get; set; } = "";
    public string WorkAuthorization { get; set; } = "";
    public string PermitLimits { get; set; } = "";
    public string PrimarySkills { get; set; } = "";
    public string SecondarySkills { get; set; } = "";
    public string DomainExpertise { get; set; } = "";
    public string SoftwareTools { get; set; } = "";
    public List<LanguageSkill> Languages { get; set; } = [];
    public string ClaudeMdRaw { get; set; } = "";
    public Dictionary<string, string> SkillFiles { get; set; } = new();
}

public sealed record LanguageSkill(string Language, string Level);

public sealed record FitEvaluationResult
{
    public string Company { get; init; } = "";
    public string Role { get; init; } = "";
    public string EligibilityGate { get; init; } = "PASS";
    public string EligibilityReason { get; init; } = "";
    public string LanguageGate { get; init; } = "PASS";
    public string LanguageNote { get; init; } = "";
    public string LocationVerdict { get; init; } = "PASS";
    public int TechnicalScore { get; init; }
    public int ExperienceScore { get; init; }
    public int BehavioralScore { get; init; }
    public int CareerScore { get; init; }
    public int OverallFitScore { get; init; }
    public string FitBand { get; init; } = "";
    public List<string> MatchedKeywords { get; init; } = [];
    public List<string> MissingKeywords { get; init; } = [];
    public List<string> Strengths { get; init; } = [];
    public List<string> Gaps { get; init; } = [];
    public string Recommendation { get; init; } = "";
    public bool UsedAi { get; init; }
    public string ProviderUsed { get; init; } = "Heuristic";
    public PostingGuardResult? GuardResult { get; init; }
    public List<SalaryMatchResult> SalaryBenchmarks { get; init; } = [];
}

public sealed record ApplicationDraftResult
{
    public string Company { get; init; } = "";
    public string Role { get; init; } = "";
    public string CvFilePath { get; init; } = "";
    public string CoverLetterFilePath { get; init; } = "";
    public string CvLatex { get; init; } = "";
    public string CoverLetterLatex { get; init; } = "";
    public List<string> VerificationWarnings { get; init; } = [];
    public bool UsedAi { get; init; }
}

public sealed record CompileResult(
    bool Success,
    string Engine,
    string? PdfPath,
    int? PageCount,
    string Stdout,
    string Stderr,
    string? ExtractedText
);

public sealed record UpskillReportDto(
    string GeneratedAt,
    int AnalyzedPostings,
    List<SkillGapItem> TopGaps,
    string MarkdownReport,
    string? SavedPath,
    bool UsedAi
);

public sealed record SkillGapItem(string Skill, int DemandCount, string Priority, string Recommendation);

public sealed record InterviewPrepDto(
    string Company,
    string Role,
    string Stage,
    string MarkdownPack,
    List<InterviewQuestionItem> Questions,
    string? SavedPath,
    bool UsedAi
);

public sealed record InterviewQuestionItem(string Question, string Category, string SuggestedAngle);

public sealed class AiProviderSettings
{
    public string Provider { get; set; } = "None"; // None | Gemini | OpenAI | Anthropic
    public string Model { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "";
    public bool HasApiKey => !string.IsNullOrWhiteSpace(ApiKey);
}

public sealed record AiSettingsView(
    string Provider,
    string Model,
    string BaseUrl,
    bool HasApiKey,
    string MaskedApiKey,
    string WorkspaceRoot
);
