using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Bakery.Api.Models;

public enum AICohortMatchingMode { Strict = 1, Linked = 2, Inferred = 3, Partial = 4, NotAvailable = 5 }

public class AICohortFlowWindow : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid RunId { get; set; }
    [Required] public Guid ProductId { get; set; }
    public Guid? RecipeId { get; set; }
    [MaxLength(80)] public string? RecipeVersion { get; set; }
    [MaxLength(80)] public string? LineId { get; set; }
    [MaxLength(40)] public string? ShiftCode { get; set; }
    public DateTime BucketStartUtc { get; set; }
    public DateTime BucketEndUtc { get; set; }
    public int WindowMinutes { get; set; } = 10;
    public int? PieceSeqStart { get; set; }
    public int? PieceSeqEnd { get; set; }
    public int P1Count { get; set; }
    public int P2Count { get; set; }
    public int VisTotalCount { get; set; }
    public int VisDefectCount { get; set; }
    public decimal? VisDefectRatePct { get; set; }
    public int P3Count { get; set; }
    public int P3RejectCount { get; set; }
    public decimal? P3RejectRatePct { get; set; }
    public int PackagingMatchedProductCount { get; set; }
    public int PackagingMatchedBoxCount { get; set; }
    public decimal? AverageP1LengthMm { get; set; }
    public decimal? AverageP1WidthMm { get; set; }
    public decimal? AverageP1HeightMm { get; set; }
    public decimal? AverageP1EstimatedWeightG { get; set; }
    public decimal? AverageP2LengthMm { get; set; }
    public decimal? AverageP2WidthMm { get; set; }
    public decimal? AverageP2HeightMm { get; set; }
    public decimal? AverageP2EstimatedWeightG { get; set; }
    public decimal? AverageP3LengthMm { get; set; }
    public decimal? AverageP3WidthMm { get; set; }
    public decimal? AverageP3HeightMm { get; set; }
    public decimal? AverageP3EstimatedWeightG { get; set; }
    public decimal? AverageBoxWeightG { get; set; }
    public decimal? MinimumBoxWeightG { get; set; }
    public int UnderweightBoxCount { get; set; }
    public decimal? UnderweightRiskPct { get; set; }
    public decimal? GiveawayKg { get; set; }
    public decimal? GiveawayValue { get; set; }
    public decimal? UnderweightFullBoxLossKg { get; set; }
    public decimal? UnderweightFullBoxLossValue { get; set; }
    public decimal? PackagingRejectValue { get; set; }
    public decimal? NetPackagingLossValue { get; set; }
    public decimal? KnownPackagingLossValue { get; set; }
    [MaxLength(40)] public string PackagingLossValueCompleteness { get; set; } = "unknown";
    public decimal? ProductsPerHour { get; set; }
    public decimal? SellableProductsPerHour { get; set; }
    // Explicit downstream-output KPI split. These prevent the legacy SellableProductsPerHour
    // field from being interpreted as final packed output after manual sorting.
    public decimal? ProducedProductsPerHour { get; set; }
    public decimal? P2ConfirmedProductsPerHour { get; set; }
    public decimal? VisInspectedProductsPerHour { get; set; }
    public decimal? PreManualSortSellableProductsPerHour { get; set; }
    public int? ManualSortLossEstimate { get; set; }
    public decimal? ManualSortLossPct { get; set; }
    public decimal? InferredP3OutputPerHour { get; set; }
    public decimal? InferredPackagedSellableProductsPerHour { get; set; }
    public decimal DataCompletenessScore { get; set; }
    public decimal TrustRate { get; set; }
    public string TrustExplanation { get; set; } = string.Empty;
    public AICohortMatchingMode MatchingMode { get; set; } = AICohortMatchingMode.NotAvailable;
    public bool IsMatured { get; set; }
    public bool IsPartial { get; set; }
    public DateTime? ExpectedDownstreamReadyAtUtc { get; set; }
    public string EvidenceJson { get; set; } = "{}";
    public string RowBalanceJson { get; set; } = "{}";
    public string PackagingMatchJson { get; set; } = "{}";
    public string BenchmarkComparisonJson { get; set; } = "{}";
    public string PredictionJson { get; set; } = "{}";
    [MaxLength(80)] public string? DominantProblemCode { get; set; }
    [MaxLength(220)] public string? DominantProblemSummary { get; set; }
    [MaxLength(80)] public string ReliabilityStatus { get; set; } = "Unknown";
    public bool RequiresMoreEvidence { get; set; }
    public bool HumanReviewRequired { get; set; } = true;
    public bool BlocksActionableRecommendation { get; set; }
    [MaxLength(80)] public string BenchmarkGateStatus { get; set; } = "Unknown";
    [MaxLength(80)] public string DataQualityStatus { get; set; } = "Unknown";
    [MaxLength(80)] public string DecisionPolicyStatus { get; set; } = "AdvisoryOnlyHumanApprovalRequired";
    [MaxLength(80)] public string? DominantPriority { get; set; }
    [MaxLength(160)] public string? NoAdviceReasonCode { get; set; }
    public string DecisionPriorityJson { get; set; } = "{}";
    public string AlertJson { get; set; } = "[]";
    public Run? Run { get; set; }
    public Product? Product { get; set; }
}

public class AICohortPackagingMatch : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid CohortFlowWindowId { get; set; }
    [Required] public Guid RunId { get; set; }
    [Required] public Guid ProductId { get; set; }
    public DateTime EstimatedPackagingStartUtc { get; set; }
    public DateTime EstimatedPackagingEndUtc { get; set; }
    public int SourceP3Count { get; set; }
    public int MatchedProductCount { get; set; }
    public int MatchedBoxCount { get; set; }
    public decimal CoveragePct { get; set; }
    public int AttemptNo { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;
    public DateTime? SupersededAtUtc { get; set; }
    public AICohortMatchingMode MatchingMode { get; set; } = AICohortMatchingMode.Inferred;
    [MaxLength(80)] public string PackagingStatus { get; set; } = "NotAvailable";
    public string Explanation { get; set; } = string.Empty;
    public string MatchJson { get; set; } = "{}";
    public AICohortFlowWindow? CohortFlowWindow { get; set; }
}

public class AIFineTuneRecommendation : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid CohortFlowWindowId { get; set; }
    [Required] public Guid RunId { get; set; }
    [Required] public Guid ProductId { get; set; }
    [MaxLength(220)] public string Problem { get; set; } = string.Empty;
    public string ProbableCause { get; set; } = string.Empty;
    [MaxLength(120)] public string? SuggestedParameter { get; set; }
    public decimal? CurrentValue { get; set; }
    public decimal? SuggestedValue { get; set; }
    public decimal? MasterdataMin { get; set; }
    public decimal? MasterdataMax { get; set; }
    public bool IsOutsideMasterdataLimit { get; set; }
    public bool MasterdataLimitBreached { get; set; }
    public string? OverrideReason { get; set; }
    public bool OverrideApprovalRequired { get; set; }
    public decimal? ExpectedRiskIfApplied { get; set; }
    public decimal? ExpectedRiskIfNotApplied { get; set; }
    public bool ApprovalRequired { get; set; } = true;
    public bool AdvisoryOnly { get; set; } = true;
    public bool AdviceAvailable { get; set; }
    [MaxLength(300)] public string? NoAdviceReason { get; set; }
    [MaxLength(80)] public string DecisionPolicyStatus { get; set; } = "advisory_only";
    [MaxLength(80)] public string DataQualityStatus { get; set; } = "unknown";
    [MaxLength(80)] public string RecommendationVersion { get; set; } = "fine-tune.v2";
    public decimal TrustRate { get; set; }
    public int VerificationWindowMinutes { get; set; } = 40;
    public string TrustExplanation { get; set; } = string.Empty;
    public string CurrentJson { get; set; } = "{}";
    public string SuggestionJson { get; set; } = "{}";
    public string ExpectedAfterAdjustmentJson { get; set; } = "{}";
    public string DeltaJson { get; set; } = "{}";
    public string LimitationsJson { get; set; } = "[]";
    public string EvidenceJson { get; set; } = "{}";
    public DateTime RecommendationCreatedAtUtc { get; set; } = DateTime.UtcNow;
    [JsonIgnore] public AICohortFlowWindow? CohortFlowWindow { get; set; }
    [JsonIgnore] public Run? Run { get; set; }
    [JsonIgnore] public Product? Product { get; set; }
}
