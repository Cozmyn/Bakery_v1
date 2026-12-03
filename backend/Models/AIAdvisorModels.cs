using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

public enum AIConfidenceLevel
{
    Low = 1,
    Medium = 2,
    High = 3
}

public enum AISeverity
{
    Info = 1,
    Watch = 2,
    Warning = 3,
    Critical = 4
}

public enum AIDeviationStatus
{
    Open = 1,
    Acknowledged = 2,
    Closed = 3,
    Suppressed = 4
}

public enum AIRecommendationStatus
{
    Pending = 1,
    Acknowledged = 2,
    Approved = 3,
    Rejected = 4,
    Implemented = 5,
    Measured = 6,
    Closed = 7,
    Expired = 8
}

public enum AIRiskLevel
{
    Low = 1,
    Medium = 2,
    High = 3
}

public enum AIActionType
{
    InspectOnly = 1,
    CheckProcessParameter = 2,
    AdjustSpeedWithApproval = 3,
    CheckPackaging = 4,
    CheckMaintenance = 5,
    CheckProofer = 6,
    CheckOven = 7,
    QualityHoldReview = 8,
    MaterialCheckManual = 9,
    EnvironmentalReview = 10
}

public enum AIRootCauseCategory
{
    LineSpeed = 1,
    DowntimeArea = 2,
    Proofer = 3,
    Oven = 4,
    CoolingFreezing = 5,
    Packaging = 6,
    QualityDefect = 7,
    Maintenance = 8,
    Environment = 9,
    BatchTransitionInferred = 10,
    MaterialPossibleUnconfirmed = 11
}

public class AIRunFeatureSnapshot : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    public Guid ProductId { get; set; }

    public Guid? RecipeId { get; set; }

    [MaxLength(80)]
    public string? RecipeVersion { get; set; }

    [MaxLength(80)]
    public string? LineId { get; set; }

    [MaxLength(40)]
    public string? ShiftCode { get; set; }

    public DateTime RunStartUtc { get; set; }
    public DateTime? RunEndUtc { get; set; }
    public decimal? RunDurationMinutes { get; set; }

    public decimal? PlannedQuantity { get; set; }
    /// <summary>Legacy aggregate. New code uses explicit quantity bases below and avoids labeling P1/P2 as sellable output.</summary>
    public decimal? ActualQuantity { get; set; }
    public decimal? ProducedQuantityP1 { get; set; }
    public decimal? ConfirmedQuantityP2 { get; set; }
    public decimal? InspectedQuantityVIS { get; set; }
    public decimal? P3Quantity { get; set; }
    public int? PackagedFullBoxCount { get; set; }
    public decimal? PackagedProductEquivalent { get; set; }
    public decimal? ManualSortLossQuantity { get; set; }

    [MaxLength(80)]
    public string SellableQuantityBasis { get; set; } = "P3Quantity";

    public string QuantityBasisJson { get; set; } = "{}";

    public decimal? ActualProductsPerHour { get; set; }

    public decimal? OeeAvailability { get; set; }
    public decimal? OeePerformance { get; set; }
    public decimal? OeeQuality { get; set; }
    public decimal? OeeTotal { get; set; }

    public decimal? DefectRatePct { get; set; }
    public decimal? RejectRatePct { get; set; }
    public decimal? DowntimeMinutes { get; set; }
    public int? DowntimeEventsCount { get; set; }
    public decimal? UnplannedDowntimeMinutes { get; set; }

    public decimal? AverageLineSpeed { get; set; }
    public decimal? AverageEncoderSpeed { get; set; }
    public decimal? SpeedStabilityScore { get; set; }

    public decimal? AverageP1Length { get; set; }
    public decimal? AverageP1Width { get; set; }
    public decimal? AverageP1Height { get; set; }
    public decimal? AverageP2Length { get; set; }
    public decimal? AverageP2Width { get; set; }
    public decimal? AverageP2Height { get; set; }
    public decimal? AverageP3Length { get; set; }
    public decimal? AverageP3Width { get; set; }
    public decimal? AverageP3Height { get; set; }
    public decimal? AverageEstimatedWeightG { get; set; }

    public decimal? AverageBoxWeightG { get; set; }
    public int? PackagingRejectCount { get; set; }
    public decimal? PackagingRejectRate { get; set; }

    public decimal? AverageProoferTemperature { get; set; }
    public decimal? AverageProoferTime { get; set; }
    public decimal? AverageOvenZone1Temperature { get; set; }
    public decimal? AverageOvenZone2Temperature { get; set; }
    public decimal? AverageOvenZone3Temperature { get; set; }
    public decimal? AverageOvenZone4Temperature { get; set; }
    public decimal? AverageCoolerTemperature { get; set; }
    public decimal? AverageFreezerTemperature { get; set; }

    public decimal? AverageAmbientTemperature { get; set; }
    public decimal? AverageAmbientHumidity { get; set; }
    public decimal? AverageDoughTemperature { get; set; }
    public decimal? AverageWaterTemperature { get; set; }

    public decimal DataCompletenessScore { get; set; }

    public Run? Run { get; set; }
    public Product? Product { get; set; }
}

public class AILiveWindowFeature : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    public Guid ProductId { get; set; }

    public Guid? RecipeId { get; set; }

    [MaxLength(80)]
    public string? RecipeVersion { get; set; }

    [MaxLength(80)]
    public string? LineId { get; set; }

    [MaxLength(40)]
    public string? ShiftCode { get; set; }

    public DateTime WindowStartUtc { get; set; }
    public DateTime WindowEndUtc { get; set; }

    [MaxLength(40)]
    public string? LineStatus { get; set; }

    public decimal? ProductsPerHour { get; set; }
    public decimal? OeeAvailability { get; set; }
    public decimal? OeePerformance { get; set; }
    public decimal? OeeQuality { get; set; }
    public decimal? OeeTotal { get; set; }

    public decimal? DefectRatePct { get; set; }
    public decimal? RejectRatePct { get; set; }
    public decimal? DowntimeMinutes { get; set; }
    public int? DowntimeEventsCount { get; set; }

    public decimal? AverageLineSpeed { get; set; }
    public decimal? AverageEncoderSpeed { get; set; }
    public decimal? SpeedStabilityScore { get; set; }

    public decimal? AverageP1Length { get; set; }
    public decimal? AverageP1Width { get; set; }
    public decimal? AverageP1Height { get; set; }
    public decimal? AverageP2Length { get; set; }
    public decimal? AverageP2Width { get; set; }
    public decimal? AverageP2Height { get; set; }
    public decimal? AverageP3Length { get; set; }
    public decimal? AverageP3Width { get; set; }
    public decimal? AverageP3Height { get; set; }
    public decimal? AverageEstimatedWeightG { get; set; }

    public decimal? AverageBoxWeightG { get; set; }
    public decimal? PackagingRejectRate { get; set; }

    public decimal? AverageProoferTemperature { get; set; }
    public decimal? AverageProoferTime { get; set; }
    public decimal? AverageOvenZone1Temperature { get; set; }
    public decimal? AverageOvenZone2Temperature { get; set; }
    public decimal? AverageOvenZone3Temperature { get; set; }
    public decimal? AverageOvenZone4Temperature { get; set; }
    public decimal? AverageCoolerTemperature { get; set; }
    public decimal? AverageFreezerTemperature { get; set; }

    public decimal? AverageAmbientTemperature { get; set; }
    public decimal? AverageAmbientHumidity { get; set; }
    public decimal? AverageDoughTemperature { get; set; }
    public decimal? AverageWaterTemperature { get; set; }

    public decimal DataCompletenessScore { get; set; }

    public Run? Run { get; set; }
    public Product? Product { get; set; }
}

public class AIProductBenchmark : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid ProductId { get; set; }

    public Guid? RecipeId { get; set; }

    [MaxLength(80)]
    public string? RecipeVersion { get; set; }

    [MaxLength(80)]
    public string? LineId { get; set; }

    [MaxLength(40)]
    public string? ShiftCode { get; set; }

    [Required]
    [MaxLength(80)]
    public string MetricCode { get; set; } = string.Empty;

    public int SegmentId { get; set; }
    public int SampleCount { get; set; }
    public decimal? Mean { get; set; }
    public decimal? Median { get; set; }
    public decimal? P10 { get; set; }
    public decimal? P25 { get; set; }
    public decimal? P75 { get; set; }
    public decimal? P90 { get; set; }
    public decimal? StdDev { get; set; }
    public decimal? BestRunMedian { get; set; }
    public decimal DataQualityScore { get; set; }
    public AIConfidenceLevel ConfidenceLevel { get; set; } = AIConfidenceLevel.Low;
    public DateTime ValidFromUtc { get; set; }
    public DateTime? ValidToUtc { get; set; }
    public DateTime ComputedAtUtc { get; set; } = DateTime.UtcNow;

    public Product? Product { get; set; }
}

public class AIDeviationEvent : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    public Guid ProductId { get; set; }

    public Guid? LiveWindowFeatureId { get; set; }
    public Guid? ProductBenchmarkId { get; set; }

    [Required]
    [MaxLength(80)]
    public string MetricCode { get; set; } = string.Empty;

    public decimal? ActualValue { get; set; }
    public decimal? ExpectedValue { get; set; }
    public decimal? BenchmarkMedian { get; set; }
    public decimal? BenchmarkP25 { get; set; }
    public decimal? BenchmarkP75 { get; set; }
    public decimal? DeviationValue { get; set; }
    public decimal? DeviationPercent { get; set; }

    [MaxLength(20)]
    public string Direction { get; set; } = "UNKNOWN";

    public AISeverity Severity { get; set; } = AISeverity.Watch;
    public AIDeviationStatus Status { get; set; } = AIDeviationStatus.Open;
    public decimal ConfidenceScore { get; set; }

    [MaxLength(300)]
    public string DetectionReason { get; set; } = string.Empty;

    public string EvidenceJson { get; set; } = "{}";

    [MaxLength(240)]
    public string DedupeKey { get; set; } = string.Empty;

    [MaxLength(60)]
    public string ReliabilityStatus { get; set; } = "LiveDeviationEvidence";

    public bool RequiresMoreEvidence { get; set; } = false;
    public bool HumanReviewRequired { get; set; } = true;
    public bool BlocksActionableRecommendation { get; set; } = false;

    [MaxLength(80)]
    public string BenchmarkGateStatus { get; set; } = "evaluated";

    [MaxLength(80)]
    public string DataQualityStatus { get; set; } = "unknown";

    [MaxLength(80)]
    public string DecisionPolicyStatus { get; set; } = "advisory_only";

    public DateTime DetectedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? AcknowledgedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }

    public Run? Run { get; set; }
    public Product? Product { get; set; }
    public AILiveWindowFeature? LiveWindowFeature { get; set; }
    public AIProductBenchmark? ProductBenchmark { get; set; }
}

public class AIRootCauseCandidate : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid DeviationEventId { get; set; }

    public AIRootCauseCategory Category { get; set; }

    [Required]
    [MaxLength(80)]
    public string CauseCode { get; set; } = string.Empty;

    [Required]
    [MaxLength(240)]
    public string CauseTitle { get; set; } = string.Empty;

    public string EvidenceJson { get; set; } = "{}";
    public decimal ContributionScore { get; set; }
    public decimal ConfidenceScore { get; set; }
    public AIConfidenceLevel ConfidenceLevel { get; set; } = AIConfidenceLevel.Low;
    public int Rank { get; set; }

    public Guid CandidateBatchId { get; set; } = Guid.NewGuid();
    public int CandidateBatchVersion { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;
    public bool IsSuperseded { get; set; } = false;
    public DateTime? SupersededAtUtc { get; set; }

    [MaxLength(240)]
    public string? SupersededReason { get; set; }

    [MaxLength(80)]
    public string RootCauseScoringVersion { get; set; } = "root-cause-scoring.v2";

    public bool RequiresMoreEvidence { get; set; } = false;
    public bool RequiresExpertValidation { get; set; } = true;

    [MaxLength(60)]
    public string ReliabilityStatus { get; set; } = "HumanReviewRequired";

    public bool HumanReviewRequired { get; set; } = true;
    public bool BlocksActionableRecommendation { get; set; } = false;

    [MaxLength(80)]
    public string BenchmarkGateStatus { get; set; } = "not_applicable";

    [MaxLength(80)]
    public string DataQualityStatus { get; set; } = "unknown";

    [MaxLength(80)]
    public string DecisionPolicyStatus { get; set; } = "advisory_only";

    public AIActionType? RecommendedActionType { get; set; }

    public AIDeviationEvent? DeviationEvent { get; set; }
}

public class AIRecommendation : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? DeviationEventId { get; set; }

    [Required]
    public Guid RunId { get; set; }

    [Required]
    public Guid ProductId { get; set; }

    [Required]
    [MaxLength(220)]
    public string Title { get; set; } = string.Empty;

    [Required]
    public string Summary { get; set; } = string.Empty;

    [Required]
    public string RecommendedAction { get; set; } = string.Empty;

    public string? ExpectedImpact { get; set; }

    [MaxLength(120)]
    public string? FollowUpKpi { get; set; }

    public AIActionType ActionType { get; set; } = AIActionType.InspectOnly;
    public AIRiskLevel RiskLevel { get; set; } = AIRiskLevel.Low;
    public decimal ConfidenceScore { get; set; }
    public AIConfidenceLevel ConfidenceLevel { get; set; } = AIConfidenceLevel.Low;
    public bool ApprovalRequired { get; set; } = true;
    public AIRecommendationStatus Status { get; set; } = AIRecommendationStatus.Pending;

    public string EvidenceJson { get; set; } = "{}";
    public string StructuredActionsJson { get; set; } = "[]";

    public bool PracticalAdviceAvailable { get; set; } = false;
    public bool FeedbackAllowed { get; set; } = false;

    [MaxLength(300)]
    public string? PracticalAdviceReason { get; set; }

    public string PracticalMeasureJson { get; set; } = "{}";

    [MaxLength(60)]
    public string ReliabilityStatus { get; set; } = "NeedsMoreEvidence";

    public bool RequiresMoreEvidence { get; set; } = true;
    public bool HumanReviewRequired { get; set; } = true;
    public bool BlocksActionableRecommendation { get; set; } = true;

    [MaxLength(80)]
    public string BenchmarkGateStatus { get; set; } = "unknown";

    public int RecommendationVersion { get; set; } = 1;

    public int RootCauseScoringVersion { get; set; } = 1;

    [MaxLength(80)]
    public string DataQualityStatus { get; set; } = "unknown";

    [MaxLength(80)]
    public string DecisionPolicyStatus { get; set; } = "advisory_only";

    [MaxLength(120)]
    public string? SuggestedParameter { get; set; }

    public decimal? CurrentValue { get; set; }
    public decimal? TargetValue { get; set; }
    public decimal? MinAllowedValue { get; set; }
    public decimal? MaxAllowedValue { get; set; }

    [MaxLength(20)]
    public string? MeasureUnit { get; set; }

    public decimal TrustRate { get; set; }

    [MaxLength(40)]
    public string? TrustLabel { get; set; }

    public string? TrustExplanation { get; set; }

    public string? SafetyNotes { get; set; }
    public string? RejectedReason { get; set; }

    public DateTime RecommendationCreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? AcknowledgedAtUtc { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public DateTime? RejectedAtUtc { get; set; }
    public DateTime? ImplementedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }

    [MaxLength(200)]
    public string? AcknowledgedBy { get; set; }

    [MaxLength(200)]
    public string? ApprovedBy { get; set; }

    [MaxLength(200)]
    public string? RejectedBy { get; set; }

    [MaxLength(200)]
    public string? ImplementedBy { get; set; }

    public AIDeviationEvent? DeviationEvent { get; set; }
    public Run? Run { get; set; }
    public Product? Product { get; set; }
}

public class AIRecommendationFeedback : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RecommendationId { get; set; }

    public bool? Accepted { get; set; }
    public bool? ActionImplemented { get; set; }

    [MaxLength(120)]
    public string? FeedbackType { get; set; }

    [MaxLength(80)]
    public string? SpecialistRole { get; set; }

    [MaxLength(120)]
    public string? FeedbackOutcome { get; set; }

    public string? RejectedReason { get; set; }
    public string? ResultAfterAction { get; set; }
    public string? ManagerOperatorComment { get; set; }

    [MaxLength(80)]
    public string? OutcomeMetricCode { get; set; }

    public decimal? ValueBefore { get; set; }
    public decimal? ValueAfter { get; set; }
    public bool? OutcomeSuccess { get; set; }
    public bool StoredForLearning { get; set; } = true;

    [MaxLength(200)]
    public string? UserEmail { get; set; }

    public DateTime FeedbackAtUtc { get; set; } = DateTime.UtcNow;

    public AIRecommendation? Recommendation { get; set; }
}


public class AIRecommendationWorkflowAudit : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RecommendationId { get; set; }

    [Required]
    [MaxLength(80)]
    public string TransitionType { get; set; } = string.Empty;

    [Required]
    [MaxLength(30)]
    public string PreviousStatus { get; set; } = string.Empty;

    [Required]
    [MaxLength(30)]
    public string NewStatus { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string Actor { get; set; } = string.Empty;

    public DateTime TransitionedAtUtc { get; set; } = DateTime.UtcNow;

    public bool AdvisoryOnly { get; set; } = true;
    public bool MachineControlAllowed { get; set; } = false;
    public bool ExternalManualActionOnly { get; set; } = true;

    [MaxLength(80)]
    public string PolicyDecision { get; set; } = "Allowed";

    public string? ActorComment { get; set; }
    public string? RejectedReason { get; set; }
    public string? ResultAfterExternalAction { get; set; }
    public string? SafetyBoundary { get; set; }

    public string EvidenceJson { get; set; } = "{}";

    public AIRecommendation? Recommendation { get; set; }
}

public class AIRecommendationOutcome : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RecommendationId { get; set; }

    [Required]
    [MaxLength(80)]
    public string MetricCode { get; set; } = string.Empty;

    public decimal? MetricBefore { get; set; }
    public decimal? MetricAfter { get; set; }
    public decimal? Delta { get; set; }
    public int MeasuredWindowMinutes { get; set; }
    public bool? Successful { get; set; }
    public string? Comment { get; set; }
    public DateTime MeasuredAtUtc { get; set; } = DateTime.UtcNow;

    public AIRecommendation? Recommendation { get; set; }
}

public class AIDataQualityIssue : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? RunId { get; set; }
    public Guid? ProductId { get; set; }
    public Guid? LiveWindowFeatureId { get; set; }

    [Required]
    [MaxLength(80)]
    public string IssueCode { get; set; } = string.Empty;

    [Required]
    [MaxLength(220)]
    public string IssueTitle { get; set; } = string.Empty;

    public string? IssueDetail { get; set; }

    public AISeverity Severity { get; set; } = AISeverity.Watch;

    [MaxLength(40)]
    public string Status { get; set; } = "OPEN";

    [MaxLength(80)]
    public string? DataSource { get; set; }

    [MaxLength(80)]
    public string? MetricCode { get; set; }

    public DateTime ObservedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAtUtc { get; set; }
    public string EvidenceJson { get; set; } = "{}";

    public Run? Run { get; set; }
    public Product? Product { get; set; }
    public AILiveWindowFeature? LiveWindowFeature { get; set; }
}
