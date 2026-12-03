using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

public class AICohortFeatureVector : AuditableEntity
{
    [Key] public Guid CohortId { get; set; } = Guid.NewGuid();
    [Required] public Guid RunId { get; set; }
    [Required] public Guid ProductId { get; set; }
    public Guid? RecipeId { get; set; }
    [MaxLength(80)] public string? LineId { get; set; }
    [MaxLength(40)] public string? ShiftCode { get; set; }
    public DateTime P1StartUtc { get; set; }
    public DateTime P1EndUtc { get; set; }
    public int? P1FirstSeq { get; set; }
    public int? P1LastSeq { get; set; }
    public int P1Count { get; set; }

    public int? P2FirstSeq { get; set; }
    public int? P2LastSeq { get; set; }
    public int P2Count { get; set; }
    public int P1ToP2MatchedCount { get; set; }

    public DateTime? VISFirstTsUtc { get; set; }
    public DateTime? VISLastTsUtc { get; set; }
    public int VISCount { get; set; }
    public int VISDefectCount { get; set; }
    public decimal? VISDefectRatePct { get; set; }

    public DateTime? P3StartTsComputedUtc { get; set; }
    public DateTime? P3EndTsComputedUtc { get; set; }
    public int P3Count { get; set; }
    public int ManualSortLossCount { get; set; }
    public decimal? ManualSortLossPct { get; set; }

    public int? ProductsPerBox { get; set; }
    public int ExpectedFullBoxCount { get; set; }
    public int RemainingLooseProducts { get; set; }
    public decimal? PackagedProductEquivalent { get; set; }
    public int SelectedBoxCount { get; set; }
    public decimal? AverageBoxWeightG { get; set; }
    public decimal? MinimumBoxWeightG { get; set; }
    public decimal? MaximumBoxWeightG { get; set; }
    public decimal? BoxWeightStdDevG { get; set; }
    public int UnderweightBoxCount { get; set; }
    public decimal? UnderweightBoxPct { get; set; }
    public decimal? AverageOverMinimumG { get; set; }
    public decimal? TotalOverMinimumKg { get; set; }
    public decimal? UnderweightFullBoxLossUnits { get; set; }
    public decimal? GiveawayKg { get; set; }
    public decimal? GiveawayValue { get; set; }
    public decimal? KnownPackagingLossValue { get; set; }
    [MaxLength(60)] public string PackagingValueCompleteness { get; set; } = "unknown";

    public decimal? ProducedProductsPerHour { get; set; }
    public decimal? P2ConfirmedProductsPerHour { get; set; }
    public decimal? VISProductsPerHour { get; set; }
    public decimal? P3ProductsPerHour { get; set; }
    public decimal? PackagedProductsPerHour { get; set; }
    public decimal? ExpectedProductsPerHourFromMasterdata { get; set; }
    public decimal? ExpectedProductsPerHourFromHistoricalBaseline { get; set; }
    public decimal? ProductivityLossUnits { get; set; }
    public decimal? ProductivityLossPct { get; set; }
    public decimal? OeeAvailabilityLoss { get; set; }
    public decimal? OeePerformanceLoss { get; set; }
    public decimal? OeeQualityLoss { get; set; }
    public decimal? OeeTotal { get; set; }
    public decimal? DiscardedDoughBatchVirtualProducts { get; set; }

    public decimal? P1AvgLength { get; set; }
    public decimal? P1AvgWidth { get; set; }
    public decimal? P1AvgHeight { get; set; }
    public decimal? P1AvgVolume { get; set; }
    public decimal? P2AvgLength { get; set; }
    public decimal? P2AvgWidth { get; set; }
    public decimal? P2AvgHeight { get; set; }
    public decimal? P2AvgVolume { get; set; }
    public decimal? P3AvgLength { get; set; }
    public decimal? P3AvgWidth { get; set; }
    public decimal? P3AvgHeight { get; set; }
    public decimal? P3AvgVolume { get; set; }
    public decimal? P1ToP2GrowthLength { get; set; }
    public decimal? P1ToP2GrowthWidth { get; set; }
    public decimal? P1ToP2GrowthHeight { get; set; }
    public decimal? P1ToP2GrowthVolume { get; set; }
    public int P3OutOfSpecCount { get; set; }
    public decimal? P3OutOfSpecPct { get; set; }

    [MaxLength(80)] public string? DominantProblemCode { get; set; }
    [MaxLength(300)] public string? DominantProblemSummary { get; set; }
    public string DecisionPriorityJson { get; set; } = "{}";
    public decimal LineModelConfidence { get; set; }
    public decimal DataCompletenessScore { get; set; }
    [MaxLength(80)] public string ActionReadinessStatus { get; set; } = "CollectMoreData";
    public bool RecommendationAllowed { get; set; }
    [MaxLength(300)] public string? RecommendationBlockedReason { get; set; }
    [MaxLength(80)] public string DataQualityStatus { get; set; } = "Unknown";
    [MaxLength(80)] public string DecisionPolicyStatus { get; set; } = "AdvisoryOnlyHumanApprovalRequired";
    [MaxLength(80)] public string LineModelVersion { get; set; } = "p1_anchored_10m_flow_v1";
    public Guid? LlamaReasoningTraceId { get; set; }
    public string EvidenceJson { get; set; } = "{}";

    public Run? Run { get; set; }
    public Product? Product { get; set; }
}

public class AIProductP1P2Match : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid CohortId { get; set; }
    public int ProductSeqInCohort { get; set; }
    [Required] public Guid P1MeasurementId { get; set; }
    [Required] public Guid P2MeasurementId { get; set; }
    public int? RowIndex { get; set; }
    public int? PosInRow { get; set; }
    [MaxLength(20)] public string SideGroup { get; set; } = "unknown";
    public decimal P1Length { get; set; }
    public decimal P1Width { get; set; }
    public decimal P1Height { get; set; }
    public decimal P1Volume { get; set; }
    public decimal P2Length { get; set; }
    public decimal P2Width { get; set; }
    public decimal P2Height { get; set; }
    public decimal P2Volume { get; set; }
    public decimal DeltaLength { get; set; }
    public decimal DeltaWidth { get; set; }
    public decimal DeltaHeight { get; set; }
    public decimal DeltaVolume { get; set; }
    public decimal? GrowthLengthPct { get; set; }
    public decimal? GrowthWidthPct { get; set; }
    public decimal? GrowthHeightPct { get; set; }
    public decimal? GrowthVolumePct { get; set; }
    public bool IsOutlier { get; set; }
    public decimal? DeviationFromRowAverage { get; set; }
    public decimal? DeviationFromCohortAverage { get; set; }
    public decimal? DeviationFromMasterdataTarget { get; set; }
    public AICohortFeatureVector? Cohort { get; set; }
}

public class AIRowPositionFeatureVector : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid CohortId { get; set; }
    [Required, MaxLength(10)] public string PointCode { get; set; } = string.Empty;
    public int? RowIndex { get; set; }
    public int? PosInRow { get; set; }
    [MaxLength(20)] public string SideGroup { get; set; } = "unknown";
    public int SampleCount { get; set; }
    public decimal? AvgLength { get; set; }
    public decimal? AvgWidth { get; set; }
    public decimal? AvgHeight { get; set; }
    public decimal? AvgVolume { get; set; }
    public decimal? StdLength { get; set; }
    public decimal? StdWidth { get; set; }
    public decimal? StdHeight { get; set; }
    public decimal? StdVolume { get; set; }
    public decimal? CvLength { get; set; }
    public decimal? CvWidth { get; set; }
    public decimal? CvHeight { get; set; }
    public decimal? CvVolume { get; set; }
    public decimal? DeltaFromTargetLength { get; set; }
    public decimal? DeltaFromTargetWidth { get; set; }
    public decimal? DeltaFromTargetHeight { get; set; }
    public decimal? DeltaFromTargetVolume { get; set; }
    public decimal? DeltaFromCohortAvgLength { get; set; }
    public decimal? DeltaFromCohortAvgWidth { get; set; }
    public decimal? DeltaFromCohortAvgHeight { get; set; }
    public decimal? DeltaFromCohortAvgVolume { get; set; }
    public decimal? HistoricalBestBaselineDelta { get; set; }
    public decimal? StabilityScore { get; set; }
    public AICohortFeatureVector? Cohort { get; set; }
}

public class AIMinuteProcessFeatureVector : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? CohortId { get; set; }
    [Required] public Guid RunId { get; set; }
    [Required] public Guid ProductId { get; set; }
    [Required, MaxLength(40)] public string StageCode { get; set; } = string.Empty;
    [Required, MaxLength(80)] public string MetricCode { get; set; } = string.Empty;
    public DateTime MinuteUtc { get; set; }
    public decimal? AvgValue { get; set; }
    public decimal? MinValue { get; set; }
    public decimal? MaxValue { get; set; }
    public decimal? TargetValue { get; set; }
    public decimal? LowerLimit { get; set; }
    public decimal? UpperLimit { get; set; }
    public bool OutOfRangeFlag { get; set; }
    public bool SevereOutOfRangeFlag { get; set; }
    [MaxLength(80)] public string? SourceDevice { get; set; }
    public int SampleCount { get; set; }
    public bool MissingDataFlag { get; set; }
    public AICohortFeatureVector? Cohort { get; set; }
}

public class AIProcessStageFeatureVector : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid CohortId { get; set; }
    [Required, MaxLength(40)] public string StageCode { get; set; } = string.Empty;
    [Required, MaxLength(80)] public string MetricCode { get; set; } = string.Empty;
    public int MinuteCount { get; set; }
    public decimal? AvgValue { get; set; }
    public decimal? MinValue { get; set; }
    public decimal? MaxValue { get; set; }
    public decimal? TargetValue { get; set; }
    public decimal? LowerLimit { get; set; }
    public decimal? UpperLimit { get; set; }
    public decimal? OutOfRangeMinutePct { get; set; }
    public decimal? SevereOutOfRangeMinutePct { get; set; }
    public decimal? StepChangeMagnitude { get; set; }
    public DateTime? StepChangeAtUtc { get; set; }
    public int MissingMinuteCount { get; set; }
    [MaxLength(80)] public string DataQualityStatus { get; set; } = "Unknown";
    public string EvidenceJson { get; set; } = "{}";
    public AICohortFeatureVector? Cohort { get; set; }
}

public class AIHistoricalSensitivityModel : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid ProductId { get; set; }
    public Guid? RecipeId { get; set; }
    [MaxLength(80)] public string? LineId { get; set; }
    [MaxLength(40)] public string? ShiftCode { get; set; }
    [Required, MaxLength(40)] public string StageCode { get; set; } = string.Empty;
    [Required, MaxLength(80)] public string InputMetricCode { get; set; } = string.Empty;
    [Required, MaxLength(80)] public string OutputMetricCode { get; set; } = string.Empty;
    public int SampleSize { get; set; }
    [MaxLength(20)] public string EffectDirection { get; set; } = "unknown";
    public decimal? EffectSize { get; set; }
    public decimal? Correlation { get; set; }
    public decimal? Confidence { get; set; }
    public decimal? ResidualError { get; set; }
    public int? LagMinutes { get; set; }
    public decimal? RobustEffectSize { get; set; }
    [MaxLength(80)] public string ModelFamily { get; set; } = "robust-linear";
    public bool UsedByLlama { get; set; }
    public bool SupportsRecommendation { get; set; }
    public int? DriverRank { get; set; }
    [MaxLength(300)] public string ApplicableContext { get; set; } = string.Empty;
    public bool WeakCorrelationWarning { get; set; }
    public bool NotEnoughHistoricalData { get; set; }
    [MaxLength(40)] public string ModelVersion { get; set; } = "sensitivity.linear.v1";
    public string EvidenceJson { get; set; } = "{}";
    public DateTime ComputedAtUtc { get; set; } = DateTime.UtcNow;
    public Product? Product { get; set; }
}

public class AINumericRecommendationCandidate : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid CohortId { get; set; }
    [Required] public Guid ProductId { get; set; }
    public Guid? SensitivityModelId { get; set; }
    [Required, MaxLength(80)] public string RecommendationType { get; set; } = string.Empty;
    [Required, MaxLength(120)] public string ParameterCode { get; set; } = string.Empty;
    public decimal? CurrentObservedValue { get; set; }
    public decimal? TargetValue { get; set; }
    public decimal? ProposedAdjustment { get; set; }
    [MaxLength(20)] public string? Unit { get; set; }
    public int HistoricalSampleSize { get; set; }
    public decimal Confidence { get; set; }
    public decimal? ExpectedOeeImprovement { get; set; }
    public decimal? ExpectedProductivityImprovement { get; set; }
    public decimal? ExpectedManualSortLossReduction { get; set; }
    public decimal? ExpectedVISDefectReduction { get; set; }
    public decimal? ExpectedPackagingGiveawayReductionKg { get; set; }
    public decimal? ExpectedEconomicValue { get; set; }
    public decimal? ExpectedP3ComplianceChange { get; set; }
    public decimal? ExpectedAverageBoxWeightChangeG { get; set; }
    public decimal? ExpectedUnderweightRiskChangePct { get; set; }
    public decimal? SuccessProbability { get; set; }
    public Guid? LlamaReasoningTraceId { get; set; }
    [MaxLength(500)] public string? OperatorSummary { get; set; }
    [MaxLength(1200)] public string? EngineerAuditSummary { get; set; }
    [MaxLength(80)] public string OperatorSummarySource { get; set; } = "Deterministic";
    public Guid? OperatorSummaryLlamaTraceId { get; set; }
    [MaxLength(80)] public string EngineerAuditSummarySource { get; set; } = "Deterministic";
    public Guid? EngineerAuditSummaryLlamaTraceId { get; set; }
    [MaxLength(80)] public string EvidenceGovernanceStatus { get; set; } = "NotAssessed";
    public decimal? EvidenceQualityScore { get; set; }
    public decimal? PoisoningRiskScore { get; set; }
    public int LlmDerivedEvidenceCount { get; set; }
    public bool LlmGeneratedTextApprovedForEvidence { get; set; }
    [MaxLength(500)] public string? EvidenceGovernanceWarning { get; set; }
    [MaxLength(40)] public string UnderweightSafetyStatus { get; set; } = "Unknown";
    [MaxLength(40)] public string RiskLevel { get; set; } = "Medium";
    [MaxLength(40)] public string Reversibility { get; set; } = "HumanReviewRequired";
    [MaxLength(80)] public string Status { get; set; } = "Draft";
    public bool HumanApprovalRequired { get; set; } = true;
    public bool AdvisoryOnly { get; set; } = true;
    [MaxLength(300)] public string? BlockedReason { get; set; }
    public int VerificationWindowCohorts { get; set; } = 3;
    [MaxLength(40)] public string RecommendationVersion { get; set; } = "numeric-recommendation.v1";
    public string HistoricalBasisJson { get; set; } = "{}";
    public string RiskJson { get; set; } = "{}";
    public string EvidenceJson { get; set; } = "{}";
    public DateTime CreatedAtModelUtc { get; set; } = DateTime.UtcNow;
    public AICohortFeatureVector? Cohort { get; set; }
    public AIHistoricalSensitivityModel? SensitivityModel { get; set; }
}

public class AIRecommendationSimulationResult : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid RecommendationCandidateId { get; set; }
    [Required] public Guid CohortId { get; set; }
    public decimal? ExpectedOeeChangeMin { get; set; }
    public decimal? ExpectedOeeChangeMax { get; set; }
    public decimal? ExpectedProductsPerHourChange { get; set; }
    public decimal? ExpectedManualSortLossChangePct { get; set; }
    public decimal? ExpectedVISDefectRateChangePct { get; set; }
    public decimal? ExpectedP3ComplianceChangePct { get; set; }
    public decimal? ExpectedAverageBoxWeightChangeG { get; set; }
    public decimal? ExpectedGiveawayChangeKg { get; set; }
    public decimal? ExpectedUnderweightRiskChangePct { get; set; }
    public decimal? ExpectedEconomicValue { get; set; }
    public decimal Confidence { get; set; }
    public int VerificationWindowCohorts { get; set; } = 3;
    [MaxLength(40)] public string SimulationVersion { get; set; } = "what-if.v1";
    public string SimulationJson { get; set; } = "{}";
    public AINumericRecommendationCandidate? RecommendationCandidate { get; set; }
    public AICohortFeatureVector? Cohort { get; set; }
}

public class AIRecommendationVerificationResult : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid RecommendationCandidateId { get; set; }
    [Required] public Guid BaselineCohortId { get; set; }
    public Guid? AppliedByUserId { get; set; }
    public DateTime? HumanApprovedAtUtc { get; set; }
    public DateTime VerificationStartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? VerificationCompletedAtUtc { get; set; }
    public int PlannedVerificationCohorts { get; set; } = 3;
    public int CompletedVerificationCohorts { get; set; }
    [MaxLength(40)] public string VerificationStatus { get; set; } = "PendingHumanAction";
    public bool Success { get; set; }
    public decimal? ObservedOeeChange { get; set; }
    public decimal? ObservedManualSortLossChangePct { get; set; }
    public decimal? ObservedVISDefectRateChangePct { get; set; }
    public decimal? ObservedGiveawayChangeKg { get; set; }
    public decimal? ObservedUnderweightRiskChangePct { get; set; }
    public string VerificationJson { get; set; } = "{}";
    public AINumericRecommendationCandidate? RecommendationCandidate { get; set; }
    public AICohortFeatureVector? BaselineCohort { get; set; }
}


public class AILlamaReasoningTrace : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? CohortId { get; set; }
    public Guid? RecommendationCandidateId { get; set; }
    public bool LlamaEnabled { get; set; }
    public bool ProviderCallAttempted { get; set; }
    public bool FallbackUsed { get; set; }
    public bool UsedInDecision { get; set; }
    [MaxLength(40)] public string Provider { get; set; } = "DeterministicOnly";
    [MaxLength(160)] public string? Endpoint { get; set; }
    [MaxLength(120)] public string? Model { get; set; }
    [MaxLength(80)] public string ReasoningMode { get; set; } = "DeterministicEvidenceOnly";
    [MaxLength(80)] public string OutputSchemaVersion { get; set; } = "llama-reasoning-output.v1";
    [MaxLength(120)] public string PromptVersion { get; set; } = "ai_llama_system_prompt.v2";
    [MaxLength(80)] public string ValidatorVersion { get; set; } = "llama-reasoning-output-validator.v2";
    [MaxLength(128)] public string? SystemPromptHash { get; set; }
    [MaxLength(128)] public string? EvidencePacketHash { get; set; }
    public int? ContextBudgetTokens { get; set; }
    public bool EvidenceReducedForTokenBudget { get; set; }
    [MaxLength(80)] public string ValidationStatus { get; set; } = "NotRun";
    [MaxLength(80)] public string SafetyStatus { get; set; } = "AdvisoryOnly";
    [MaxLength(300)] public string? RejectionReason { get; set; }
    public int? PromptTokenEstimate { get; set; }
    public int? ResponseTokenEstimate { get; set; }
    public long? DurationMs { get; set; }
    public string EvidencePacketJson { get; set; } = "{}";
    public string PromptJson { get; set; } = "{}";
    public string RawResponseJson { get; set; } = "{}";
    public string ParsedResponseJson { get; set; } = "{}";
    public string MissingEvidenceJson { get; set; } = "[]";
    public string SchemaValidationErrorsJson { get; set; } = "[]";
    [MaxLength(80)] public string EvidenceGovernanceVersion { get; set; } = "ai-evidence-governance.v1";
    public decimal? EvidenceQualityScore { get; set; }
    public decimal? PoisoningRiskScore { get; set; }
    public int LlmDerivedEvidenceCount { get; set; }
    public int ReviewEvidenceCount { get; set; }
    public bool ReviewEvidenceIncluded { get; set; }
    public bool PrimaryEvidenceEligible { get; set; } = true;
    public string EvidenceSourceBreakdownJson { get; set; } = "{}";
    public string EvidenceGovernanceWarningsJson { get; set; } = "[]";
    public DateTime ReasonedAtUtc { get; set; } = DateTime.UtcNow;
    public AICohortFeatureVector? Cohort { get; set; }
    public AINumericRecommendationCandidate? RecommendationCandidate { get; set; }
}

public class AIEvidenceGovernanceAssessment : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? CohortId { get; set; }
    public Guid? RecommendationCandidateId { get; set; }
    public Guid? LlamaReasoningTraceId { get; set; }
    [MaxLength(80)] public string GovernanceVersion { get; set; } = "ai-evidence-governance.v1";
    public decimal EvidenceQualityScore { get; set; }
    public decimal PoisoningRiskScore { get; set; }
    public int TotalEvidenceItems { get; set; }
    public int ApprovedEvidenceCount { get; set; }
    public int ReviewEvidenceCount { get; set; }
    public int LlmDerivedEvidenceCount { get; set; }
    public bool ReviewEvidenceIncluded { get; set; }
    public bool PrimaryEvidenceEligible { get; set; }
    [MaxLength(80)] public string Status { get; set; } = "Assessed";
    public string SourceBreakdownJson { get; set; } = "{}";
    public string WarningsJson { get; set; } = "[]";
    public DateTime AssessedAtUtc { get; set; } = DateTime.UtcNow;
    public AICohortFeatureVector? Cohort { get; set; }
    public AINumericRecommendationCandidate? RecommendationCandidate { get; set; }
    public AILlamaReasoningTrace? LlamaReasoningTrace { get; set; }
}

public class AIRecommendationOutcomeVerification : AuditableEntity
{
    [Key] public Guid Id { get; set; } = Guid.NewGuid();
    [Required] public Guid RecommendationCandidateId { get; set; }
    public bool AppliedByHuman { get; set; }
    public Guid? AppliedByUserId { get; set; }
    public DateTime? AppliedAtUtc { get; set; }
    [MaxLength(500)] public string? ClaimedAdjustment { get; set; }
    public Guid? VerificationStartCohortId { get; set; }
    public Guid? VerificationEndCohortId { get; set; }
    public string ExpectedMetricChangesJson { get; set; } = "{}";
    public string ActualMetricChangesJson { get; set; } = "{}";
    [MaxLength(80)] public string SuccessStatus { get; set; } = "PendingHumanAction";
    public decimal? SuccessRate { get; set; }
    [MaxLength(500)] public string? ReasonIfFailed { get; set; }
    [MaxLength(1200)] public string? LlamaPostMortemSummary { get; set; }
    [MaxLength(1200)] public string? EngineerNotes { get; set; }
    public Guid? LlamaReasoningTraceId { get; set; }
    public AINumericRecommendationCandidate? RecommendationCandidate { get; set; }
    public AICohortFeatureVector? VerificationStartCohort { get; set; }
    public AICohortFeatureVector? VerificationEndCohort { get; set; }
    public AILlamaReasoningTrace? LlamaReasoningTrace { get; set; }
}
