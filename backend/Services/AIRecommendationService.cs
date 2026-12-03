using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Step 7 prompt and terminology controlled advisory-only recommendation service.
///
/// This service converts deterministic root-cause evidence into safe text recommendations.
/// It writes only to AI-owned database tables. It does not connect to, command, or modify
/// production equipment, PLCs, SCADA, HMIs, machine settings, recipes, or run records.
/// </summary>
public class AIRecommendationService
{
    private const string SourceName = "ai-advisor-step7-prompt-terminology-control";
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AIRecommendationService> _logger;

    public AIRecommendationService(
        AppDbContext db,
        IConfiguration configuration,
        ILogger<AIRecommendationService> logger)
    {
        _db = db;
        _configuration = configuration;
        _logger = logger;
    }

    public record GenerateRequest(Guid? DeviationEventId, Guid? RunId, bool Force = false, int MaxDeviations = 50);

    public record GenerateResult(
        int DeviationsRequested,
        int DeviationsProcessed,
        int RecommendationsCreated,
        int DeviationsSkipped,
        DateTime GeneratedAtUtc,
        List<GeneratedRecommendationResult> Recommendations);

    public record GeneratedRecommendationResult(
        Guid? RecommendationId,
        Guid DeviationEventId,
        Guid RunId,
        string MetricCode,
        string Status,
        string Title,
        string ActionType,
        string RiskLevel,
        decimal ConfidenceScore,
        string ConfidenceLevel,
        decimal TrustRate,
        string TrustLabel,
        string TrustExplanation,
        string ReliabilityStatus,
        string Message,
        string? Advice = null,
        string? SuggestedAction = null,
        string? ExpectedBenefit = null);

    private sealed record RecommendationDraft(
        string Title,
        string Summary,
        string RecommendedAction,
        string ExpectedImpact,
        string FollowUpKpi,
        AIActionType ActionType,
        AIRiskLevel RiskLevel,
        decimal ConfidenceScore,
        AIConfidenceLevel ConfidenceLevel,
        decimal TrustRate,
        string TrustLabel,
        string TrustExplanation,
        List<string> Evidence,
        bool RequiresMoreEvidence,
        string ReliabilityStatus,
        object ReliabilityAssessment,
        object BenchmarkQualityGate,
        RecommendationLanguageValidation LanguageValidation,
        object PromptAndTerminologyPolicy,
        object StructuredActions,
        string SafetyNotes,
        bool PracticalAdviceAvailable,
        string? PracticalAdviceReason,
        object? ExactPracticalMeasure);

    private sealed record PracticalRecommendationPlan(
        bool IsPractical,
        string Title,
        string ProfessionalExplanation,
        string ExactAction,
        string ExpectedBenefit,
        string FollowUpKpi,
        string Reason,
        object? ExactMeasure);

    private sealed record PracticalMeasureColumns(
        string? SuggestedParameter,
        decimal? CurrentValue,
        decimal? TargetValue,
        decimal? MinAllowedValue,
        decimal? MaxAllowedValue,
        string? Unit);

    private sealed record BenchmarkActionPolicy(
        int MinSampleCountForActionableRecommendation,
        decimal MinDataQualityForActionableRecommendation,
        AIConfidenceLevel MinConfidenceForActionableRecommendation);

    private sealed record BenchmarkActionabilityAssessment(
        bool BlocksActionableRecommendation,
        string Status,
        string Message,
        Guid? BenchmarkId,
        int? SampleCount,
        decimal? DataQualityScore,
        string? ConfidenceLevel,
        int MinSampleCountForActionableRecommendation,
        decimal MinDataQualityForActionableRecommendation,
        string MinConfidenceForActionableRecommendation);

    private sealed record RecommendationReliabilityPolicy(
        decimal MinConfidenceForRecommendation,
        decimal MinActionableConfidence,
        int MinEvidenceItemsForRecommendation,
        bool BlockMissingActualOrBenchmarkValues,
        bool BlockUnavailableEvidenceDomains,
        bool RequireHumanReviewForMediumRiskActions);

    private sealed record RecommendationReliabilityAssessment(
        string ReliabilityStatus,
        bool RequiresMoreEvidence,
        bool ApprovalAllowed,
        bool SafeToSuggest,
        bool HumanOnly,
        bool MachineControlAllowed,
        string Message,
        List<string> Reasons,
        List<string> MissingValues,
        List<string> UnavailableEvidenceDomains,
        decimal CombinedConfidenceScore,
        string CombinedConfidenceLevel,
        decimal DeviationConfidenceScore,
        decimal TopRootCauseConfidenceScore,
        int EvidenceItemCount,
        string ActionType,
        string RiskLevel,
        RecommendationReliabilityPolicy Policy);

    private sealed record PromptAndTerminologyPolicy(
        bool ExplanationLlmEnabled,
        string ExplanationLlmMode,
        bool StructuredEvidenceOnly,
        bool RequireJsonSchemaOutput,
        bool ValidateRecommendationLanguage,
        bool FallbackToInspectOnlyOnLanguageViolation,
        string MandatoryBackgroundPrompt,
        string[] ApprovedTerms,
        string[] RestrictedTerms,
        string[] BlockedMachineControlPhrases,
        string[] ValidationScope,
        string FailureFallback,
        string JsonSchemaPath,
        string SchemaVersion,
        bool ValidateBeforePersistence,
        bool TrackTokenUsageAndCost,
        bool CacheByDeviationFingerprint);

    private sealed record RecommendationLanguageValidation(
        bool Passed,
        string Status,
        string Message,
        string[] Violations,
        string[] CheckedFields,
        PromptAndTerminologyPolicy Policy);

    public object GetPromptAndTerminologyPolicySummary()
    {
        return GetPromptAndTerminologyPolicy();
    }

    public async Task<GenerateResult> GenerateAsync(GenerateRequest request, CancellationToken ct)
    {
        var maxDeviations = Math.Clamp(request.MaxDeviations <= 0 ? 150 : request.MaxDeviations, 1, 250);

        IQueryable<AIDeviationEvent> query = _db.AIDeviationEvents
            .AsNoTracking()
            .Where(x => x.Status == AIDeviationStatus.Open || x.Status == AIDeviationStatus.Acknowledged);

        if (request.DeviationEventId is not null)
            query = query.Where(x => x.Id == request.DeviationEventId.Value);
        if (request.RunId is not null)
            query = query.Where(x => x.RunId == request.RunId.Value);

        var deviations = await query
            .OrderByDescending(x => x.DetectedAtUtc)
            .Take(maxDeviations)
            .ToListAsync(ct);

        var results = new List<GeneratedRecommendationResult>();
        var processed = 0;
        var skipped = 0;
        var created = 0;

        foreach (var deviation in deviations)
        {
            ct.ThrowIfCancellationRequested();

            var existing = await _db.AIRecommendations
                .Where(x => x.DeviationEventId == deviation.Id)
                .ToListAsync(ct);

            if (existing.Count > 0 && !request.Force)
            {
                skipped++;
                var latest = existing.OrderByDescending(x => x.RecommendationCreatedAtUtc).First();
                results.Add(new GeneratedRecommendationResult(
                    latest.Id,
                    deviation.Id,
                    deviation.RunId,
                    deviation.MetricCode,
                    "skipped_existing_recommendation",
                    latest.Title,
                    latest.ActionType.ToString(),
                    latest.RiskLevel.ToString(),
                    latest.ConfidenceScore,
                    latest.ConfidenceLevel.ToString(),
                    ToTrustRate(latest.ConfidenceScore),
                    TrustLabel(latest.ConfidenceScore, latest.ConfidenceLevel),
                    BuildTrustExplanation(latest.ConfidenceScore, latest.ConfidenceLevel, StructuredReliabilityStatus(latest)),
                    StructuredReliabilityStatus(latest),
                    "A recommendation already exists for this deviation. Use force=true to regenerate pending advisory text.",
                    latest.Summary,
                    latest.RecommendedAction,
                    latest.ExpectedImpact));
                continue;
            }

            // Step 6.4: keep all previous advice for later specialist review.
            // Force now means "create a fresh version from the latest data", not "delete history".
            // Old recommendations remain visible in the Advice history section and workflow audit.

            var causes = await _db.AIRootCauseCandidates
                .AsNoTracking()
                .Where(x => x.DeviationEventId == deviation.Id && x.IsCurrent && !x.IsSuperseded)
                .OrderBy(x => x.Rank)
                .ThenByDescending(x => x.ContributionScore)
                .Take(5)
                .ToListAsync(ct);

            if (causes.Count == 0)
            {
                skipped++;
                results.Add(new GeneratedRecommendationResult(
                    null,
                    deviation.Id,
                    deviation.RunId,
                    deviation.MetricCode,
                    "skipped_missing_root_cause",
                    "No recommendation generated",
                    AIActionType.InspectOnly.ToString(),
                    AIRiskLevel.Low.ToString(),
                    0m,
                    AIConfidenceLevel.Low.ToString(),
                    0m,
                    "Low trust",
                    "No trust score is available because no evidence was found yet.",
                    "NeedsMoreEvidence",
                    "No root-cause candidates exist yet. Score root causes before generating recommendations."));
                continue;
            }

            try
            {
                var draft = await BuildRecommendationDraftAsync(deviation, causes, ct);
                var measureColumns = ExtractPracticalMeasureColumns(draft.ExactPracticalMeasure);
                var feedbackAllowed = draft.PracticalAdviceAvailable && !draft.RequiresMoreEvidence;
                var benchmarkGateStatus = ExtractBenchmarkGateStatus(draft.BenchmarkQualityGate);
                var blocksActionableRecommendation = draft.RequiresMoreEvidence
                    || benchmarkGateStatus.StartsWith("blocked", StringComparison.OrdinalIgnoreCase)
                    || !draft.LanguageValidation.Passed;
                var recommendationVersion = existing.Select(x => x.RecommendationVersion).DefaultIfEmpty(0).Max() + 1;
                var rootCauseScoringVersion = causes.Select(x => x.CandidateBatchVersion).DefaultIfEmpty(1).Max();
                var practicalMeasureJson = draft.ExactPracticalMeasure is null
                    ? "{}"
                    : JsonSerializer.Serialize(draft.ExactPracticalMeasure);

                var recommendation = new AIRecommendation
                {
                    Id = Guid.NewGuid(),
                    DeviationEventId = deviation.Id,
                    RunId = deviation.RunId,
                    ProductId = deviation.ProductId,
                    Title = draft.Title,
                    Summary = draft.Summary,
                    RecommendedAction = draft.RecommendedAction,
                    ExpectedImpact = draft.ExpectedImpact,
                    FollowUpKpi = draft.FollowUpKpi,
                    ActionType = draft.ActionType,
                    RiskLevel = draft.RiskLevel,
                    ConfidenceScore = Clamp01(draft.ConfidenceScore),
                    ConfidenceLevel = draft.ConfidenceLevel,
                    ApprovalRequired = !draft.RequiresMoreEvidence,
                    Status = AIRecommendationStatus.Pending,
                    ReliabilityStatus = draft.ReliabilityStatus,
                    RequiresMoreEvidence = draft.RequiresMoreEvidence,
                    HumanReviewRequired = true,
                    BlocksActionableRecommendation = blocksActionableRecommendation,
                    BenchmarkGateStatus = benchmarkGateStatus,
                    RecommendationVersion = recommendationVersion,
                    RootCauseScoringVersion = rootCauseScoringVersion,
                    DataQualityStatus = draft.RequiresMoreEvidence ? "NeedsMoreEvidence" : "EvidenceAvailable",
                    DecisionPolicyStatus = draft.RequiresMoreEvidence ? "InspectOnlyBlockedByReliabilityGate" : "AdvisoryOnlyHumanApprovalRequired",
                    EvidenceJson = JsonSerializer.Serialize(new
                    {
                        evidence = draft.Evidence,
                        operatorAdvice = new
                        {
                            problem = draft.Summary,
                            suggestedAction = draft.RecommendedAction,
                            expectedBenefit = draft.ExpectedImpact,
                            monitor = draft.FollowUpKpi,
                            practicalAdviceAvailable = draft.PracticalAdviceAvailable,
                            practicalAdviceReason = draft.PracticalAdviceReason,
                            exactPracticalMeasure = draft.ExactPracticalMeasure,
                            feedbackAllowed = draft.PracticalAdviceAvailable && !draft.RequiresMoreEvidence,
                            benchmarkGateStatus,
                            blocksActionableRecommendation,
                            recommendationVersion,
                            rootCauseScoringVersion,
                            trustRate = draft.TrustRate,
                            trustLabel = draft.TrustLabel,
                            trustExplanation = draft.TrustExplanation
                        },
                        practicalAdviceAvailable = draft.PracticalAdviceAvailable,
                        practicalAdviceReason = draft.PracticalAdviceReason,
                        exactPracticalMeasure = draft.ExactPracticalMeasure,
                        feedbackAllowed = draft.PracticalAdviceAvailable && !draft.RequiresMoreEvidence,
                        requiresMoreEvidence = draft.RequiresMoreEvidence,
                        reliabilityStatus = draft.ReliabilityStatus,
                        trust = new
                        {
                            rate = draft.TrustRate,
                            label = draft.TrustLabel,
                            explanation = draft.TrustExplanation,
                            isProbability = false,
                            meaning = "Trust rate is an evidence-confidence score for the advice, not a guaranteed probability of success."
                        },
                        reliabilityAssessment = draft.ReliabilityAssessment,
                        benchmarkQualityGate = draft.BenchmarkQualityGate,
                        structuredReporting = new
                        {
                            draft.ReliabilityStatus,
                            draft.RequiresMoreEvidence,
                            humanReviewRequired = true,
                            blocksActionableRecommendation,
                            benchmarkGateStatus,
                            recommendationVersion,
                            rootCauseScoringVersion,
                            dataQualityStatus = draft.RequiresMoreEvidence ? "NeedsMoreEvidence" : "EvidenceAvailable",
                            decisionPolicyStatus = draft.RequiresMoreEvidence ? "InspectOnlyBlockedByReliabilityGate" : "AdvisoryOnlyHumanApprovalRequired"
                        },
                        promptAndTerminologyPolicy = draft.PromptAndTerminologyPolicy,
                        languageValidation = draft.LanguageValidation,
                        rootCauseCandidateIds = causes.Select(x => x.Id).ToArray(),
                        topRootCause = new
                        {
                            causes[0].Id,
                            category = causes[0].Category.ToString(),
                            causes[0].CauseCode,
                            causes[0].CauseTitle,
                            causes[0].ContributionScore,
                            causes[0].ConfidenceScore,
                            confidenceLevel = causes[0].ConfidenceLevel.ToString()
                        },
                        deviation = new
                        {
                            deviation.Id,
                            deviation.RunId,
                            deviation.MetricCode,
                            deviation.ActualValue,
                            deviation.ExpectedValue,
                            deviation.DeviationPercent,
                            deviation.Direction,
                            severity = deviation.Severity.ToString(),
                            deviation.DetectionReason,
                            deviation.DetectedAtUtc
                        },
                        advisoryOnly = true,
                        explanationLlmUsed = false,
                        generatedFrom = "deterministic_recommendation_templates_with_language_validation"
                    }),
                    StructuredActionsJson = JsonSerializer.Serialize(draft.StructuredActions),
                    PracticalAdviceAvailable = draft.PracticalAdviceAvailable,
                    FeedbackAllowed = feedbackAllowed,
                    PracticalAdviceReason = draft.PracticalAdviceReason,
                    PracticalMeasureJson = practicalMeasureJson,
                    SuggestedParameter = measureColumns.SuggestedParameter,
                    CurrentValue = measureColumns.CurrentValue,
                    TargetValue = measureColumns.TargetValue,
                    MinAllowedValue = measureColumns.MinAllowedValue,
                    MaxAllowedValue = measureColumns.MaxAllowedValue,
                    MeasureUnit = measureColumns.Unit,
                    TrustRate = draft.TrustRate,
                    TrustLabel = draft.TrustLabel,
                    TrustExplanation = draft.TrustExplanation,
                    SafetyNotes = draft.SafetyNotes,
                    RecommendationCreatedAtUtc = DateTime.UtcNow,
                    CreatedAtUtc = DateTime.UtcNow,
                    Source = SourceName
                };

                _db.AIRecommendations.Add(recommendation);
                await _db.SaveChangesAsync(ct);

                processed++;
                created++;
                results.Add(new GeneratedRecommendationResult(
                    recommendation.Id,
                    deviation.Id,
                    deviation.RunId,
                    deviation.MetricCode,
                    draft.ReliabilityStatus == "NeedsMoreEvidence" ? "created_inspect_only_needs_more_evidence" : draft.ReliabilityStatus == "HumanReviewRequired" ? "created_human_review_required" : "created_actionable_with_human_approval",
                    recommendation.Title,
                    recommendation.ActionType.ToString(),
                    recommendation.RiskLevel.ToString(),
                    recommendation.ConfidenceScore,
                    recommendation.ConfidenceLevel.ToString(),
                    draft.TrustRate,
                    draft.TrustLabel,
                    draft.TrustExplanation,
                    draft.ReliabilityStatus,
                    draft.RequiresMoreEvidence
                        ? "Inspect-only NeedsMoreEvidence guidance created because the reliability gate blocked operational advice."
                        : draft.ReliabilityStatus == "HumanReviewRequired"
                            ? "Advisory text created, but the reliability gate requires explicit human review before approval or implementation recording."
                            : "ActionableWithHumanApproval advisory text created. It remains human-only and cannot control machines.",
                    draft.Summary,
                    draft.RecommendedAction,
                    draft.ExpectedImpact));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to generate AI recommendation for deviation {DeviationEventId}", deviation.Id);
                skipped++;
                results.Add(new GeneratedRecommendationResult(
                    null,
                    deviation.Id,
                    deviation.RunId,
                    deviation.MetricCode,
                    "error",
                    "Recommendation generation failed",
                    AIActionType.InspectOnly.ToString(),
                    AIRiskLevel.Low.ToString(),
                    0m,
                    AIConfidenceLevel.Low.ToString(),
                    0m,
                    "Low trust",
                    "No trust score is available because recommendation generation failed.",
                    "NeedsMoreEvidence",
                    ex.Message));
            }
        }

        return new GenerateResult(
            DeviationsRequested: deviations.Count,
            DeviationsProcessed: processed,
            RecommendationsCreated: created,
            DeviationsSkipped: skipped,
            GeneratedAtUtc: DateTime.UtcNow,
            Recommendations: results);
    }

    public async Task<object> GetSummaryAsync(CancellationToken ct)
    {
        var total = await _db.AIRecommendations.AsNoTracking().CountAsync(ct);
        var createdSince = DateTime.UtcNow.AddHours(-24);

        var byStatusRaw = await _db.AIRecommendations.AsNoTracking()
            .GroupBy(x => x.Status)
            .Select(g => new { key = g.Key, count = g.Count() })
            .ToListAsync(ct);

        var byRiskRaw = await _db.AIRecommendations.AsNoTracking()
            .GroupBy(x => x.RiskLevel)
            .Select(g => new { key = g.Key, count = g.Count() })
            .ToListAsync(ct);

        var byConfidenceRaw = await _db.AIRecommendations.AsNoTracking()
            .GroupBy(x => x.ConfidenceLevel)
            .Select(g => new { key = g.Key, count = g.Count() })
            .ToListAsync(ct);

        var byStatus = byStatusRaw.Select(x => new { status = x.key.ToString(), x.count }).ToList();
        var byRisk = byRiskRaw.Select(x => new { riskLevel = x.key.ToString(), x.count }).ToList();
        var byConfidence = byConfidenceRaw.Select(x => new { confidenceLevel = x.key.ToString(), x.count }).ToList();

        var deviationsWithRecommendations = await _db.AIRecommendations.AsNoTracking()
            .Where(x => x.DeviationEventId != null)
            .Select(x => x.DeviationEventId)
            .Distinct()
            .CountAsync(ct);

        var openDeviationsWithRootCause = await _db.AIRootCauseCandidates.AsNoTracking()
            .Where(x => x.IsCurrent && !x.IsSuperseded && x.DeviationEvent != null && x.DeviationEvent.Status == AIDeviationStatus.Open)
            .Select(x => x.DeviationEventId)
            .Distinct()
            .CountAsync(ct);

        var openDeviationsWithRecommendations = await _db.AIRecommendations.AsNoTracking()
            .Where(x => x.DeviationEvent != null && x.DeviationEvent.Status == AIDeviationStatus.Open)
            .Select(x => x.DeviationEventId)
            .Distinct()
            .CountAsync(ct);

        var latest = await _db.AIRecommendations.AsNoTracking()
            .OrderByDescending(x => x.RecommendationCreatedAtUtc)
            .Take(50)
            .Select(x => new
            {
                x.Id,
                x.DeviationEventId,
                x.RunId,
                x.ProductId,
                ProductCode = x.Product == null ? null : x.Product.Code,
                ProductName = x.Product == null ? null : x.Product.Name,
                x.Title,
                x.Summary,
                x.RecommendedAction,
                x.ExpectedImpact,
                x.ActionType,
                x.RiskLevel,
                x.ConfidenceScore,
                x.ConfidenceLevel,
                x.ApprovalRequired,
                x.Status,
                x.FollowUpKpi,
                x.EvidenceJson,
                x.ReliabilityStatus,
                x.RequiresMoreEvidence,
                x.HumanReviewRequired,
                x.BlocksActionableRecommendation,
                x.BenchmarkGateStatus,
                x.RecommendationVersion,
                x.RootCauseScoringVersion,
                x.DataQualityStatus,
                x.DecisionPolicyStatus,
                x.TrustRate,
                x.TrustLabel,
                x.TrustExplanation,
                x.PracticalAdviceAvailable,
                x.FeedbackAllowed,
                x.PracticalAdviceReason,
                x.PracticalMeasureJson,
                x.SuggestedParameter,
                x.CurrentValue,
                x.TargetValue,
                x.MinAllowedValue,
                x.MaxAllowedValue,
                x.MeasureUnit,
                x.RecommendationCreatedAtUtc
            })
            .ToListAsync(ct);

        return new
        {
            totalRecommendations = total,
            pendingRecommendations = await _db.AIRecommendations.AsNoTracking().CountAsync(x => x.Status == AIRecommendationStatus.Pending, ct),
            acknowledgedRecommendations = await _db.AIRecommendations.AsNoTracking().CountAsync(x => x.Status == AIRecommendationStatus.Acknowledged, ct),
            approvedRecommendations = await _db.AIRecommendations.AsNoTracking().CountAsync(x => x.Status == AIRecommendationStatus.Approved, ct),
            implementedRecommendations = await _db.AIRecommendations.AsNoTracking().CountAsync(x => x.Status == AIRecommendationStatus.Implemented, ct),
            rejectedRecommendations = await _db.AIRecommendations.AsNoTracking().CountAsync(x => x.Status == AIRecommendationStatus.Rejected, ct),
            needsMoreEvidenceRecommendations = await _db.AIRecommendations.AsNoTracking().CountAsync(x => x.RequiresMoreEvidence || x.ReliabilityStatus == "NeedsMoreEvidence", ct),
            humanReviewRequiredRecommendations = await _db.AIRecommendations.AsNoTracking().CountAsync(x => x.HumanReviewRequired || x.ReliabilityStatus == "HumanReviewRequired", ct),
            actionableWithHumanApprovalRecommendations = await _db.AIRecommendations.AsNoTracking().CountAsync(x => x.ReliabilityStatus == "ActionableWithHumanApproval" && !x.BlocksActionableRecommendation, ct),
            createdLast24h = await _db.AIRecommendations.AsNoTracking().CountAsync(x => x.RecommendationCreatedAtUtc >= createdSince, ct),
            deviationsWithRecommendations,
            openDeviationsWithRootCauseButNoRecommendation = Math.Max(0, openDeviationsWithRootCause - openDeviationsWithRecommendations),
            byStatus,
            byRisk,
            byConfidence,
            latest = latest.Select(x => new
            {
                x.Id,
                x.DeviationEventId,
                x.RunId,
                x.ProductId,
                x.ProductCode,
                x.ProductName,
                productLabel = string.IsNullOrWhiteSpace(x.ProductCode) && string.IsNullOrWhiteSpace(x.ProductName)
                    ? x.ProductId.ToString()
                    : $"{x.ProductCode} - {x.ProductName}",
                x.Title,
                advice = x.Summary,
                suggestedAction = x.RecommendedAction,
                expectedBenefit = x.ExpectedImpact,
                actionType = x.ActionType.ToString(),
                riskLevel = x.RiskLevel.ToString(),
                x.ConfidenceScore,
                confidenceLevel = x.ConfidenceLevel.ToString(),
                trustRate = x.TrustRate > 0 ? x.TrustRate : ToTrustRate(x.ConfidenceScore),
                trustLabel = string.IsNullOrWhiteSpace(x.TrustLabel) ? TrustLabel(x.ConfidenceScore, x.ConfidenceLevel) : x.TrustLabel,
                trustExplanation = string.IsNullOrWhiteSpace(x.TrustExplanation) ? BuildTrustExplanation(x.ConfidenceScore, x.ConfidenceLevel, StructuredReliabilityStatus(x.ReliabilityStatus)) : x.TrustExplanation,
                x.ApprovalRequired,
                status = x.Status.ToString(),
                x.FollowUpKpi,
                reliabilityStatus = StructuredReliabilityStatus(x.ReliabilityStatus),
                requiresMoreEvidence = x.RequiresMoreEvidence,
                x.HumanReviewRequired,
                x.BlocksActionableRecommendation,
                x.BenchmarkGateStatus,
                x.RecommendationVersion,
                x.RootCauseScoringVersion,
                x.DataQualityStatus,
                x.DecisionPolicyStatus,
                practicalAdviceAvailable = x.PracticalAdviceAvailable,
                feedbackAllowed = x.FeedbackAllowed,
                x.PracticalAdviceReason,
                x.PracticalMeasureJson,
                x.SuggestedParameter,
                x.CurrentValue,
                x.TargetValue,
                x.MinAllowedValue,
                x.MaxAllowedValue,
                x.MeasureUnit,
                evidenceJson = x.EvidenceJson,
                decisionExplanation = ExtractDecisionExplanation(x.EvidenceJson),
                x.RecommendationCreatedAtUtc
            }).ToList(),
            reliabilityGatePolicy = GetRecommendationReliabilityPolicy(),
            promptAndTerminologyPolicy = GetPromptAndTerminologyPolicy(),
            reliabilityStatusDefinitions = new[]
            {
                new { status = "NeedsMoreEvidence", meaning = "Evidence is too weak, incomplete, missing, or unsupported. The item is inspect-only and cannot be approved as operational advice." },
                new { status = "HumanReviewRequired", meaning = "Evidence is sufficient for advisory text, but action risk or confidence requires explicit human approval before implementation is recorded." },
                new { status = "ActionableWithHumanApproval", meaning = "Evidence passes the reliability gate. The item remains text-only and requires human authority before any external action." }
            },
            advisoryOnly = true,
            safetyBoundary = "Recommendations are text-only decision support. The AI Advisor cannot modify machines, equipment settings, PLCs, SCADA, recipes, or production records.",
            generatedAtUtc = DateTime.UtcNow
        };
    }

    private async Task<RecommendationDraft> BuildRecommendationDraftAsync(AIDeviationEvent deviation, List<AIRootCauseCandidate> causes, CancellationToken ct)
    {
        var top = causes[0];
        var product = await _db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == deviation.ProductId, ct);
        var productLabel = product is null ? deviation.ProductId.ToString() : $"{product.Code} - {product.Name}";
        var metricLabel = HumanMetric(deviation.MetricCode);
        var evidence = BuildEvidence(deviation, causes, productLabel, metricLabel);
        var benchmarkAssessment = await AssessBenchmarkActionabilityAsync(deviation, ct);
        var processLimits = await _db.ProductProcessLimits.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == deviation.ProductId, ct);
        var productTolerances = await _db.ProductTolerances.AsNoTracking()
            .Where(x => x.ProductId == deviation.ProductId)
            .ToListAsync(ct);

        var originalActionType = top.RecommendedActionType ?? AIActionType.InspectOnly;
        var actionType = originalActionType;
        var followUpKpi = FollowUpKpiFor(deviation.MetricCode, actionType);
        var summary = BuildSummary(productLabel, metricLabel, deviation, top);
        var expectedImpact = ExpectedImpactFor(deviation.MetricCode, top.Category);
        var title = BuildTitle(metricLabel, top);
        var riskLevel = DetermineRisk(actionType, top.Category, deviation);
        var confidenceScore = Clamp01((deviation.ConfidenceScore * 0.45m) + (top.ConfidenceScore * 0.55m));
        var confidenceLevel = ToConfidenceLevel(confidenceScore);
        var trustRate = ToTrustRate(confidenceScore);
        var trustLabel = TrustLabel(confidenceScore, confidenceLevel);
        var trustExplanation = BuildTrustExplanation(confidenceScore, confidenceLevel, "Pending");

        var reliabilityAssessment = AssessRecommendationReliability(
            deviation,
            causes,
            evidence,
            benchmarkAssessment,
            actionType,
            riskLevel,
            confidenceScore,
            confidenceLevel);

        trustExplanation = BuildTrustExplanation(confidenceScore, confidenceLevel, reliabilityAssessment.ReliabilityStatus);
        var requiresMoreEvidence = reliabilityAssessment.RequiresMoreEvidence;

        if (requiresMoreEvidence)
        {
            actionType = AIActionType.InspectOnly;
            riskLevel = AIRiskLevel.Low;
            confidenceScore = Math.Min(confidenceScore, Math.Min(0.39m, reliabilityAssessment.Policy.MinConfidenceForRecommendation - 0.01m));
            confidenceScore = Clamp01(confidenceScore);
            confidenceLevel = AIConfidenceLevel.Low;
            trustRate = ToTrustRate(confidenceScore);
            trustLabel = TrustLabel(confidenceScore, confidenceLevel);
            trustExplanation = BuildTrustExplanation(confidenceScore, confidenceLevel, reliabilityAssessment.ReliabilityStatus);
            followUpKpi = FollowUpKpiFor(deviation.MetricCode, actionType);
            title = $"Needs more evidence for {metricLabel}";
            summary = $"{summary} Reliability gate: {reliabilityAssessment.Message}";
            expectedImpact = "Expected impact: improve evidence quality and review the signal before any operational recommendation is considered.";
            evidence.Add($"Recommendation reliability gate: {reliabilityAssessment.Message}");
        }
        else if (reliabilityAssessment.ReliabilityStatus == "HumanReviewRequired")
        {
            summary = $"{summary} Reliability gate: {reliabilityAssessment.Message}";
            evidence.Add($"Recommendation reliability gate: {reliabilityAssessment.Message}");
        }
        else
        {
            evidence.Add($"Recommendation reliability gate: {reliabilityAssessment.Message}");
        }

        var practicalPlan = BuildPracticalRecommendationPlan(
            productLabel,
            metricLabel,
            actionType,
            top,
            deviation,
            processLimits,
            productTolerances,
            followUpKpi);

        if (!requiresMoreEvidence && !practicalPlan.IsPractical)
        {
            requiresMoreEvidence = true;
            actionType = AIActionType.InspectOnly;
            riskLevel = AIRiskLevel.Low;
            confidenceScore = Math.Min(confidenceScore, 0.39m);
            confidenceScore = Clamp01(confidenceScore);
            confidenceLevel = AIConfidenceLevel.Low;
            trustRate = ToTrustRate(confidenceScore);
            trustLabel = TrustLabel(confidenceScore, confidenceLevel);
            reliabilityAssessment = reliabilityAssessment with
            {
                ReliabilityStatus = "NeedsMoreEvidence",
                RequiresMoreEvidence = true,
                ApprovalAllowed = false,
                SafeToSuggest = false,
                Message = practicalPlan.Reason,
                Reasons = reliabilityAssessment.Reasons.Concat(new[] { practicalPlan.Reason }).Distinct().ToList(),
                ActionType = AIActionType.InspectOnly.ToString(),
                RiskLevel = AIRiskLevel.Low.ToString()
            };
            trustExplanation = BuildTrustExplanation(confidenceScore, confidenceLevel, reliabilityAssessment.ReliabilityStatus);
            title = $"No exact practical advice for {metricLabel}";
            summary = $"{productLabel}: the Advisor detected a signal for {metricLabel}, but it cannot calculate an exact professional setting or target from the approved product data.";
            expectedImpact = "No production advice is shown because exact values are missing. Add the missing product target, tolerance, or process limit, then regenerate the advice.";
            evidence.Add($"Practical advice gate: {practicalPlan.Reason}");
        }
        else if (!requiresMoreEvidence && practicalPlan.IsPractical)
        {
            title = practicalPlan.Title;
            summary = practicalPlan.ProfessionalExplanation;
            expectedImpact = practicalPlan.ExpectedBenefit;
            followUpKpi = practicalPlan.FollowUpKpi;
            evidence.Add($"Practical advice gate: exact measure available. {practicalPlan.Reason}");
        }

        var action = requiresMoreEvidence
            ? $"No practical production advice is available for this signal yet. {reliabilityAssessment.Message} Add the missing approved target, tolerance, or process limit, then regenerate the advice. Follow-up KPI: {followUpKpi}."
            : practicalPlan.ExactAction;

        var promptPolicy = GetPromptAndTerminologyPolicy();
        var languageValidation = ValidateRecommendationLanguage(promptPolicy, title, summary, action, expectedImpact);

        if (!languageValidation.Passed && promptPolicy.FallbackToInspectOnlyOnLanguageViolation)
        {
            var validationReason = $"Recommendation wording failed controlled-language validation: {string.Join(", ", languageValidation.Violations)}.";
            var reasons = reliabilityAssessment.Reasons.Concat(new[] { validationReason }).Distinct().ToList();
            reliabilityAssessment = reliabilityAssessment with
            {
                ReliabilityStatus = "NeedsMoreEvidence",
                RequiresMoreEvidence = true,
                ApprovalAllowed = false,
                SafeToSuggest = false,
                Message = "Recommendation wording did not pass the approved language policy. Use inspect-only guidance and review the source evidence before regenerating advisory text.",
                Reasons = reasons
            };

            requiresMoreEvidence = true;
            actionType = AIActionType.InspectOnly;
            riskLevel = AIRiskLevel.Low;
            confidenceScore = Math.Min(confidenceScore, Math.Min(0.39m, reliabilityAssessment.Policy.MinConfidenceForRecommendation - 0.01m));
            confidenceScore = Clamp01(confidenceScore);
            confidenceLevel = AIConfidenceLevel.Low;
            trustRate = ToTrustRate(confidenceScore);
            trustLabel = TrustLabel(confidenceScore, confidenceLevel);
            trustExplanation = BuildTrustExplanation(confidenceScore, confidenceLevel, reliabilityAssessment.ReliabilityStatus);
            title = $"Needs language review for {metricLabel}";
            summary = "The AI Advisor detected a signal, but the generated wording did not pass the approved terminology policy. Review the stored evidence and regenerate only after the wording issue is corrected.";
            action = $"Review and verify the live signal and source evidence only. Do not treat this as an operational recommendation. Follow-up KPI: {followUpKpi}.";
            expectedImpact = "Expected impact: prevent unsupported or unsafe wording from being stored as operational advice.";
            evidence.Add($"Prompt and terminology control: {validationReason}");
            languageValidation = ValidateRecommendationLanguage(promptPolicy, title, summary, action, expectedImpact);
        }

        var structuredActions = new[]
        {
            new
            {
                actionType = actionType.ToString(),
                originalActionType = originalActionType.ToString(),
                description = action,
                userProblem = summary,
                suggestedAction = action,
                expectedBenefit = expectedImpact,
                monitor = followUpKpi,
                productionGoal = "Keep products inside target dimensions, reduce waste, avoid VIES/quality problems, and keep boxes close to but never under the minimum weight.",
                practicalAdviceAvailable = practicalPlan.IsPractical && !requiresMoreEvidence,
                practicalAdviceReason = practicalPlan.Reason,
                exactPracticalMeasure = practicalPlan.ExactMeasure,
                feedbackAllowed = practicalPlan.IsPractical && !requiresMoreEvidence,
                approvalRequired = !requiresMoreEvidence,
                approvalAllowed = reliabilityAssessment.ApprovalAllowed,
                requiresMoreEvidence,
                reliabilityStatus = reliabilityAssessment.ReliabilityStatus,
                safeToSuggest = reliabilityAssessment.SafeToSuggest,
                humanOnly = reliabilityAssessment.HumanOnly,
                machineControlAllowed = reliabilityAssessment.MachineControlAllowed,
                noAutomaticSettingChange = true,
                riskLevel = riskLevel.ToString(),
                trustRate,
                trustLabel,
                trustExplanation,
                followUpKpi,
                reliabilityAssessment,
                benchmarkQualityGate = benchmarkAssessment,
                languageValidation,
                promptAndTerminologyPolicy = promptPolicy,
                limitations = reliabilityAssessment.Reasons,
                safetyBoundary = requiresMoreEvidence
                    ? "Inspect-only guidance. The recommendation reliability gate blocked operational advice, so this item cannot be approved or marked implemented."
                    : "The AI Advisor provides text guidance only. Authorized personnel must decide and perform any production action outside this system."
            }
        };

        return new RecommendationDraft(
            Title: title,
            Summary: summary,
            RecommendedAction: action,
            ExpectedImpact: expectedImpact,
            FollowUpKpi: followUpKpi,
            ActionType: actionType,
            RiskLevel: riskLevel,
            ConfidenceScore: confidenceScore,
            ConfidenceLevel: confidenceLevel,
            TrustRate: trustRate,
            TrustLabel: trustLabel,
            TrustExplanation: trustExplanation,
            Evidence: evidence,
            RequiresMoreEvidence: requiresMoreEvidence,
            ReliabilityStatus: reliabilityAssessment.ReliabilityStatus,
            ReliabilityAssessment: reliabilityAssessment,
            BenchmarkQualityGate: benchmarkAssessment,
            LanguageValidation: languageValidation,
            PromptAndTerminologyPolicy: promptPolicy,
            StructuredActions: structuredActions,
            SafetyNotes: requiresMoreEvidence
                ? "Inspect-only NeedsMoreEvidence guidance. The reliability gate found weak, missing, unsupported, or non-practical evidence; do not approve as operational advice. No automatic machine control is implemented or allowed."
                : reliabilityAssessment.ReliabilityStatus == "HumanReviewRequired"
                    ? "HumanReviewRequired advisory-only recommendation. A human must review and approve before any external/manual action is recorded. No automatic machine control is implemented or allowed."
                    : "ActionableWithHumanApproval advisory-only recommendation with exact practical measures. No automatic machine control is implemented or allowed. Use this as decision-support text and follow normal plant procedures.",
            PracticalAdviceAvailable: practicalPlan.IsPractical && !requiresMoreEvidence,
            PracticalAdviceReason: practicalPlan.Reason,
            ExactPracticalMeasure: practicalPlan.ExactMeasure);
    }

    private static PracticalRecommendationPlan BuildPracticalRecommendationPlan(
        string productLabel,
        string metricLabel,
        AIActionType actionType,
        AIRootCauseCandidate top,
        AIDeviationEvent deviation,
        ProductProcessLimits? limits,
        IReadOnlyCollection<ProductTolerance> tolerances,
        string followUpKpi)
    {
        var metric = deviation.MetricCode.ToUpperInvariant();
        var actual = deviation.ActualValue;
        var expected = deviation.ExpectedValue ?? deviation.BenchmarkMedian;
        var direction = string.Equals(deviation.Direction, "LOW", StringComparison.OrdinalIgnoreCase) ? "low" :
            string.Equals(deviation.Direction, "HIGH", StringComparison.OrdinalIgnoreCase) ? "high" : "off target";

        PracticalRecommendationPlan Plan(string title, string explanation, string exactAction, string benefit, string reason, object measure, string? kpi = null)
        {
            return new PracticalRecommendationPlan(
                IsPractical: true,
                Title: title,
                ProfessionalExplanation: explanation,
                ExactAction: exactAction,
                ExpectedBenefit: benefit,
                FollowUpKpi: kpi ?? followUpKpi,
                Reason: reason,
                ExactMeasure: measure);
        }

        PracticalRecommendationPlan NoPlan(string reason)
        {
            return new PracticalRecommendationPlan(
                IsPractical: false,
                Title: $"No exact practical advice for {metricLabel}",
                ProfessionalExplanation: string.Empty,
                ExactAction: string.Empty,
                ExpectedBenefit: string.Empty,
                FollowUpKpi: followUpKpi,
                Reason: reason,
                ExactMeasure: null);
        }

        if (TryDimensionTarget(metric, tolerances, out var point, out var dimension, out var target, out var min, out var max))
        {
            var unit = "mm";
            var targetText = FormatMeasure(target, unit);
            var rangeText = RangeText(min, max, unit);
            var currentText = FormatMeasure(actual, unit);
            var expectedText = FormatMeasure(expected ?? target, unit);
            var action = point == "P1"
                ? $"Use {point} {dimension.ToLowerInvariant()} target {targetText} for the next specialist-approved correction. Approved tolerance: {rangeText}. Current value: {currentText}. Do not reduce box safety margin; monitor P3 dimensions and waste after the correction."
                : top.Category == AIRootCauseCategory.Proofer
                    ? $"Use {point} {dimension.ToLowerInvariant()} target {targetText} as the product result target. If proofing is adjusted, keep proofer at the approved recipe target {FormatMeasure(limits?.ProoferTemperatureTargetC, "°C")} and {FormatMeasure(limits?.ProoferTimeTargetMinutes, "min")} when those values are available. Approved {point} tolerance: {rangeText}. Current value: {currentText}."
                    : $"Use {point} {dimension.ToLowerInvariant()} target {targetText} for the next specialist-approved correction. Approved tolerance: {rangeText}. Current value: {currentText}. Monitor the same dimension and waste in the next window.";

            if (point != "P1" && top.Category == AIRootCauseCategory.Proofer && limits?.ProoferTemperatureTargetC is null && limits?.ProoferTimeTargetMinutes is null)
                return NoPlan($"{point} {dimension} target exists, but proofer target temperature/time is missing, so no exact proofing advice can be calculated.");

            return Plan(
                title: $"Correct {point} {dimension.ToLowerInvariant()} to {targetText}",
                explanation: $"{productLabel}: {metricLabel} is {direction}. Current value is {currentText}; professional target is {targetText}; expected/benchmark is {expectedText}. The advice is practical because the product tolerance gives an exact target and allowed range.",
                exactAction: action,
                benefit: $"Expected benefit: more products inside {point} {dimension.ToLowerInvariant()} target, lower waste from size variation, and better final product stability.",
                reason: $"Exact {point} {dimension.ToLowerInvariant()} target and tolerance are available.",
                measure: new
                {
                    kind = "dimension_target",
                    point,
                    dimension,
                    currentValue = actual,
                    targetValue = target,
                    minAllowed = min,
                    maxAllowed = max,
                    unit,
                    expectedOrBenchmark = expected,
                    direction,
                    prooferTemperatureTargetC = limits?.ProoferTemperatureTargetC,
                    prooferTimeTargetMinutes = limits?.ProoferTimeTargetMinutes
                },
                kpi: $"{point} {dimension.ToLowerInvariant()} and waste in the next live window");
        }

        if ((metric is "PROOFER_TEMPERATURE" or "PROOFER_TIME") || actionType == AIActionType.CheckProofer || top.Category == AIRootCauseCategory.Proofer)
        {
            if (limits?.ProoferTemperatureTargetC is null || limits.ProoferTemperatureMinC is null || limits.ProoferTemperatureMaxC is null ||
                limits.ProoferTimeTargetMinutes is null || limits.ProoferTimeMinMinutes is null || limits.ProoferTimeMaxMinutes is null)
                return NoPlan("Approved proofer temperature and time target/range are missing for this product.");

            var tempTarget = FormatMeasure(limits.ProoferTemperatureTargetC, "°C");
            var timeTarget = FormatMeasure(limits.ProoferTimeTargetMinutes, "min");
            var action = $"For the next specialist-approved correction, keep proofer temperature toward {tempTarget} (approved range {RangeText(limits.ProoferTemperatureMinC, limits.ProoferTemperatureMaxC, "°C")}) and proofing time toward {timeTarget} (approved range {RangeText(limits.ProoferTimeMinMinutes, limits.ProoferTimeMaxMinutes, "min")}). Monitor P2/P3 height, VIES defects, and waste after the correction.";
            return Plan(
                title: $"Proof toward {tempTarget} and {timeTarget}",
                explanation: $"{productLabel}: {metricLabel} is {direction}. Current value is {FormatMeasure(actual, UnitForMetric(metric))}; benchmark/target is {FormatMeasure(expected, UnitForMetric(metric))}. A practical proofing correction is available from approved product limits.",
                exactAction: action,
                benefit: "Expected benefit: stronger and more stable proofing growth, more products at P2/P3 target dimensions, fewer shape rejects, and less waste.",
                reason: "Approved proofer temperature and time targets/ranges are available.",
                measure: new
                {
                    kind = "proofer_target",
                    currentValue = actual,
                    expectedOrBenchmark = expected,
                    prooferTemperatureTargetC = limits.ProoferTemperatureTargetC,
                    prooferTemperatureMinC = limits.ProoferTemperatureMinC,
                    prooferTemperatureMaxC = limits.ProoferTemperatureMaxC,
                    prooferTimeTargetMinutes = limits.ProoferTimeTargetMinutes,
                    prooferTimeMinMinutes = limits.ProoferTimeMinMinutes,
                    prooferTimeMaxMinutes = limits.ProoferTimeMaxMinutes,
                    direction
                },
                kpi: "P2/P3 dimensions, VIES defects, and waste in the next live window");
        }

        if (metric.StartsWith("OVEN_ZONE_", StringComparison.OrdinalIgnoreCase) || actionType == AIActionType.CheckOven || top.Category == AIRootCauseCategory.Oven)
        {
            var zone = metric.Contains("ZONE_2") ? 2 : metric.Contains("ZONE_3") ? 3 : metric.Contains("ZONE_4") ? 4 : 1;
            var oven = OvenTarget(limits, zone);
            if (oven.target is null || oven.min is null || oven.max is null)
                return NoPlan($"Approved oven zone {zone} target/range is missing for this product.");
            return Plan(
                title: $"Stabilise oven zone {zone} at {FormatMeasure(oven.target, "°C")}",
                explanation: $"{productLabel}: {metricLabel} is {direction}. Current value is {FormatMeasure(actual, "°C")}; benchmark/target is {FormatMeasure(expected, "°C")}. Oven zone {zone} has an exact approved target.",
                exactAction: $"For the next specialist-approved correction, keep oven zone {zone} toward {FormatMeasure(oven.target, "°C")} within the approved range {RangeText(oven.min, oven.max, "°C")}. Monitor final dimensions, color/VIES defects, and waste after the correction.",
                benefit: "Expected benefit: fewer oven-related shape/color defects, more stable final dimensions, and less waste.",
                reason: $"Approved oven zone {zone} target/range is available.",
                measure: new { kind = "oven_zone_target", zone, currentValue = actual, expectedOrBenchmark = expected, targetValue = oven.target, minAllowed = oven.min, maxAllowed = oven.max, unit = "°C", direction },
                kpi: "VIES defects, P3 dimensions, and waste in the next live window");
        }

        if (metric == "COOLER_TEMPERATURE" || top.Category == AIRootCauseCategory.CoolingFreezing)
        {
            if (limits?.CoolerTemperatureTargetC is null || limits.CoolerTemperatureMinC is null || limits.CoolerTemperatureMaxC is null)
                return NoPlan("Approved cooler temperature target/range is missing for this product.");
            return Plan(
                title: $"Hold cooler at {FormatMeasure(limits.CoolerTemperatureTargetC, "°C")}",
                explanation: $"{productLabel}: cooler-related result is {direction}. Current value is {FormatMeasure(actual, "°C")}; target is {FormatMeasure(limits.CoolerTemperatureTargetC, "°C")}.",
                exactAction: $"For the next specialist-approved correction, keep cooler temperature toward {FormatMeasure(limits.CoolerTemperatureTargetC, "°C")} within approved range {RangeText(limits.CoolerTemperatureMinC, limits.CoolerTemperatureMaxC, "°C")}. Monitor packaging stability, VIES defects, and final product condition.",
                benefit: "Expected benefit: more stable product condition before packaging and fewer cooling-related rejects.",
                reason: "Approved cooler temperature target/range is available.",
                measure: new { kind = "cooler_target", currentValue = actual, targetValue = limits.CoolerTemperatureTargetC, minAllowed = limits.CoolerTemperatureMinC, maxAllowed = limits.CoolerTemperatureMaxC, unit = "°C", direction },
                kpi: "Packaging stability, VIES defects, and waste in the next live window");
        }

        if (metric == "FREEZER_TEMPERATURE")
        {
            if (limits?.FreezerTemperatureTargetC is null || limits.FreezerTemperatureMinC is null || limits.FreezerTemperatureMaxC is null)
                return NoPlan("Approved freezer temperature target/range is missing for this product.");
            return Plan(
                title: $"Hold freezer at {FormatMeasure(limits.FreezerTemperatureTargetC, "°C")}",
                explanation: $"{productLabel}: freezer-related result is {direction}. Current value is {FormatMeasure(actual, "°C")}; target is {FormatMeasure(limits.FreezerTemperatureTargetC, "°C")}.",
                exactAction: $"For the next specialist-approved correction, keep freezer temperature toward {FormatMeasure(limits.FreezerTemperatureTargetC, "°C")} within approved range {RangeText(limits.FreezerTemperatureMinC, limits.FreezerTemperatureMaxC, "°C")}. Monitor product condition and packaging stability.",
                benefit: "Expected benefit: more stable product condition and fewer freezer-related packaging/quality problems.",
                reason: "Approved freezer temperature target/range is available.",
                measure: new { kind = "freezer_target", currentValue = actual, targetValue = limits.FreezerTemperatureTargetC, minAllowed = limits.FreezerTemperatureMinC, maxAllowed = limits.FreezerTemperatureMaxC, unit = "°C", direction },
                kpi: "Product condition, packaging stability, and waste in the next live window");
        }

        if ((metric is "BOX_WEIGHT_G" or "PACKAGING_REJECT_RATE") || actionType == AIActionType.CheckPackaging || top.Category == AIRootCauseCategory.Packaging)
        {
            if (limits?.PackAverageWeightTargetG is null || limits.PackAverageWeightMinG is null)
                return NoPlan("Approved box weight target/minimum is missing for this product.");
            var maxText = limits.PackAverageWeightMaxG.HasValue ? $"; upper control target {FormatMeasure(limits.PackAverageWeightMaxG, "g")}" : string.Empty;
            return Plan(
                title: $"Protect box weight at {FormatMeasure(limits.PackAverageWeightTargetG, "g")}",
                explanation: $"{productLabel}: packaging/weight result is {direction}. Current value is {FormatMeasure(actual, "g")}; approved minimum is {FormatMeasure(limits.PackAverageWeightMinG, "g")}.",
                exactAction: $"For the next specialist-approved correction, run boxes toward average weight {FormatMeasure(limits.PackAverageWeightTargetG, "g")} and never below minimum {FormatMeasure(limits.PackAverageWeightMinG, "g")}{maxText}. Monitor under-minimum boxes, giveaway, and packaging rejects.",
                benefit: "Expected benefit: boxes remain close to the minimum without going under, with lower giveaway and fewer rejects.",
                reason: "Approved package average target and minimum weight are available.",
                measure: new { kind = "box_weight_target", currentValue = actual, targetValue = limits.PackAverageWeightTargetG, minAllowed = limits.PackAverageWeightMinG, maxAllowed = limits.PackAverageWeightMaxG, unit = "g", direction },
                kpi: "Under-minimum boxes, box average weight, giveaway, and packaging rejects in the next live window");
        }

        if (metric == "ESTIMATED_WEIGHT_G" && TryWeightTarget(tolerances, out var weightTarget, out var weightMin, out var weightMax))
        {
            return Plan(
                title: $"Correct product weight to {FormatMeasure(weightTarget, "g")}",
                explanation: $"{productLabel}: estimated product weight is {direction}. Current value is {FormatMeasure(actual, "g")}; product target is {FormatMeasure(weightTarget, "g")}.",
                exactAction: $"For the next specialist-approved correction, keep estimated product weight toward {FormatMeasure(weightTarget, "g")} within approved range {RangeText(weightMin, weightMax, "g")}. Confirm box minimum weight remains protected before reducing giveaway.",
                benefit: "Expected benefit: product weight moves to target while keeping boxes safely above the minimum and reducing waste/giveaway.",
                reason: "Approved product weight target/range is available.",
                measure: new { kind = "product_weight_target", currentValue = actual, targetValue = weightTarget, minAllowed = weightMin, maxAllowed = weightMax, unit = "g", direction },
                kpi: "Estimated product weight and box minimum weight in the next live window");
        }

        if (metric is "AVERAGE_LINE_SPEED" or "AVERAGE_ENCODER_SPEED" && actionType == AIActionType.AdjustSpeedWithApproval)
        {
            if (limits?.LineSpeedTargetMps is not decimal speedTarget ||
                limits.LineSpeedMinMps is not decimal speedMin ||
                limits.LineSpeedMaxMps is not decimal speedMax ||
                speedMin <= 0m || speedMin > speedTarget || speedTarget > speedMax)
                return NoPlan("Approved line speed target and valid range are missing for this product.");
            return Plan(
                title: $"Review line speed against {FormatMeasure(speedTarget, "m/s")}",
                explanation: $"{productLabel}: observed line speed {FormatMeasure(actual, "m/s")} differs from the approved product target {FormatMeasure(speedTarget, "m/s")}. Review downstream dimensions, defects and box weight before considering any correction.",
                exactAction: $"Review the approved line speed target {FormatMeasure(speedTarget, "m/s")} and range {RangeText(speedMin, speedMax, "m/s")} with the process specialist. Any external/manual change requires human approval and verification of product quality and underweight risk. The AI Advisor cannot and will not change line speed.",
                benefit: "Expected benefit: improved throughput stability without compromising product dimensions or box minimum weight; verify before attributing any improvement to speed.",
                reason: "Approved line speed target/range are available; the suggestion remains a human-reviewed advisory.",
                measure: new { kind = "line_speed_target", currentValue = actual, targetValue = speedTarget, minAllowed = speedMin, maxAllowed = speedMax, unit = "m/s", direction },
                kpi: "Line speed, P1/P2/P3 dimensions, VIS defects, and underweight boxes in subsequent cohorts");
        }

        if (metric is "DEFECT_RATE_PCT" or "REJECT_RATE_PCT" or "OEE_QUALITY")
            return NoPlan("VIES/quality signal does not contain an exact approved process setpoint. Add a linked process limit or a stronger root-cause category before creating advice.");

        return NoPlan($"No approved exact target/range is configured for metric {deviation.MetricCode}.");
    }

    private static bool TryDimensionTarget(string metric, IReadOnlyCollection<ProductTolerance> tolerances, out string point, out string dimension, out decimal target, out decimal? min, out decimal? max)
    {
        point = metric.StartsWith("P1_") ? "P1" : metric.StartsWith("P2_") ? "P2" : metric.StartsWith("P3_") ? "P3" : string.Empty;
        dimension = metric.Contains("HEIGHT") ? "Height" : metric.Contains("WIDTH") ? "Width" : metric.Contains("LENGTH") ? "Length" : string.Empty;
        target = 0m;
        min = null;
        max = null;
        if (string.IsNullOrWhiteSpace(point) || string.IsNullOrWhiteSpace(dimension)) return false;
        if (!Enum.TryParse<PointCode>(point, ignoreCase: true, out var pointCode)) return false;
        var tolerance = tolerances.FirstOrDefault(x => x.Point == pointCode);
        if (tolerance is null) return false;
        (min, max) = dimension switch
        {
            "Height" => (tolerance.HeightMinMm, tolerance.HeightMaxMm),
            "Width" => (tolerance.WidthMinMm, tolerance.WidthMaxMm),
            "Length" => (tolerance.LengthMinMm, tolerance.LengthMaxMm),
            _ => (null, null)
        };
        if (!min.HasValue || !max.HasValue) return false;
        target = Math.Round((min.Value + max.Value) / 2m, 1);
        return true;
    }

    private static bool TryWeightTarget(IReadOnlyCollection<ProductTolerance> tolerances, out decimal target, out decimal? min, out decimal? max)
    {
        var tolerance = tolerances.FirstOrDefault(x => x.Point == PointCode.P3) ?? tolerances.FirstOrDefault();
        min = tolerance?.WeightMinG;
        max = tolerance?.WeightMaxG;
        target = 0m;
        if (!min.HasValue || !max.HasValue) return false;
        target = Math.Round((min.Value + max.Value) / 2m, 1);
        return true;
    }

    private static (decimal? target, decimal? min, decimal? max) OvenTarget(ProductProcessLimits? limits, int zone)
    {
        return zone switch
        {
            2 => (limits?.OvenZone2TemperatureTargetC, limits?.OvenZone2TemperatureMinC, limits?.OvenZone2TemperatureMaxC),
            3 => (limits?.OvenZone3TemperatureTargetC, limits?.OvenZone3TemperatureMinC, limits?.OvenZone3TemperatureMaxC),
            4 => (limits?.OvenZone4TemperatureTargetC, limits?.OvenZone4TemperatureMinC, limits?.OvenZone4TemperatureMaxC),
            _ => (limits?.OvenZone1TemperatureTargetC, limits?.OvenZone1TemperatureMinC, limits?.OvenZone1TemperatureMaxC)
        };
    }

    private static string FormatMeasure(decimal? value, string unit)
    {
        if (!value.HasValue) return "not available";
        var rounded = Math.Round(value.Value, 1);
        return string.IsNullOrWhiteSpace(unit) ? $"{rounded:0.#}" : $"{rounded:0.#} {unit}";
    }

    private static string RangeText(decimal? min, decimal? max, string unit)
    {
        if (!min.HasValue || !max.HasValue) return "not available";
        return $"{FormatMeasure(min, unit)} to {FormatMeasure(max, unit)}";
    }

    private static PracticalMeasureColumns ExtractPracticalMeasureColumns(object? exactMeasure)
    {
        if (exactMeasure is null)
            return new PracticalMeasureColumns(null, null, null, null, null, null);

        try
        {
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(exactMeasure));
            var root = doc.RootElement;
            var kind = ReadString(root, "kind");
            return new PracticalMeasureColumns(
                SuggestedParameter: string.IsNullOrWhiteSpace(kind) ? null : kind,
                CurrentValue: ReadDecimal(root, "currentValue"),
                TargetValue: ReadDecimal(root, "targetValue"),
                MinAllowedValue: ReadDecimal(root, "minAllowed"),
                MaxAllowedValue: ReadDecimal(root, "maxAllowed"),
                Unit: ReadString(root, "unit"));
        }
        catch
        {
            return new PracticalMeasureColumns(null, null, null, null, null, null);
        }
    }

    private static string? ReadString(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static decimal? ReadDecimal(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var result))
            return result;

        if (value.ValueKind == JsonValueKind.String && decimal.TryParse(value.GetString(), out var parsed))
            return parsed;

        return null;
    }

    private static string UnitForMetric(string metric)
    {
        if (metric.Contains("TEMPERATURE", StringComparison.OrdinalIgnoreCase)) return "°C";
        if (metric.Contains("TIME", StringComparison.OrdinalIgnoreCase)) return "min";
        if (metric.Contains("WEIGHT", StringComparison.OrdinalIgnoreCase)) return "g";
        if (metric.Contains("HEIGHT", StringComparison.OrdinalIgnoreCase) || metric.Contains("WIDTH", StringComparison.OrdinalIgnoreCase) || metric.Contains("LENGTH", StringComparison.OrdinalIgnoreCase)) return "mm";
        if (metric.Contains("RATE", StringComparison.OrdinalIgnoreCase) || metric.Contains("PCT", StringComparison.OrdinalIgnoreCase)) return "%";
        return string.Empty;
    }

    private async Task<BenchmarkActionabilityAssessment> AssessBenchmarkActionabilityAsync(AIDeviationEvent deviation, CancellationToken ct)
    {
        var policy = GetBenchmarkActionPolicy();

        if (deviation.ProductBenchmarkId is null)
        {
            return new BenchmarkActionabilityAssessment(
                BlocksActionableRecommendation: false,
                Status: "not_applicable",
                Message: "Deviation was not created from a product benchmark, so the benchmark action gate is not applied.",
                BenchmarkId: null,
                SampleCount: null,
                DataQualityScore: null,
                ConfidenceLevel: null,
                MinSampleCountForActionableRecommendation: policy.MinSampleCountForActionableRecommendation,
                MinDataQualityForActionableRecommendation: policy.MinDataQualityForActionableRecommendation,
                MinConfidenceForActionableRecommendation: policy.MinConfidenceForActionableRecommendation.ToString());
        }

        var benchmark = await _db.AIProductBenchmarks.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == deviation.ProductBenchmarkId.Value, ct);

        if (benchmark is null)
        {
            return new BenchmarkActionabilityAssessment(
                BlocksActionableRecommendation: true,
                Status: "blocked_missing_benchmark_record",
                Message: "The deviation references a benchmark record that could not be loaded, so the evidence is not reliable enough for operational advice.",
                BenchmarkId: deviation.ProductBenchmarkId,
                SampleCount: null,
                DataQualityScore: null,
                ConfidenceLevel: null,
                MinSampleCountForActionableRecommendation: policy.MinSampleCountForActionableRecommendation,
                MinDataQualityForActionableRecommendation: policy.MinDataQualityForActionableRecommendation,
                MinConfidenceForActionableRecommendation: policy.MinConfidenceForActionableRecommendation.ToString());
        }

        var actionable = benchmark.SampleCount >= policy.MinSampleCountForActionableRecommendation
            && benchmark.DataQualityScore >= policy.MinDataQualityForActionableRecommendation
            && MeetsMinimumConfidence(benchmark.ConfidenceLevel, policy.MinConfidenceForActionableRecommendation);

        return new BenchmarkActionabilityAssessment(
            BlocksActionableRecommendation: !actionable,
            Status: actionable ? "actionable_baseline" : "blocked_low_confidence_benchmark",
            Message: actionable
                ? "Benchmark meets the actionable quality gate."
                : $"Benchmark does not meet the actionable quality gate. Required: at least {policy.MinSampleCountForActionableRecommendation} completed runs, data quality >= {policy.MinDataQualityForActionableRecommendation:0.00}, and confidence >= {policy.MinConfidenceForActionableRecommendation}. Actual: {benchmark.SampleCount} runs, data quality {benchmark.DataQualityScore:0.00}, confidence {benchmark.ConfidenceLevel}.",
            BenchmarkId: benchmark.Id,
            SampleCount: benchmark.SampleCount,
            DataQualityScore: benchmark.DataQualityScore,
            ConfidenceLevel: benchmark.ConfidenceLevel.ToString(),
            MinSampleCountForActionableRecommendation: policy.MinSampleCountForActionableRecommendation,
            MinDataQualityForActionableRecommendation: policy.MinDataQualityForActionableRecommendation,
            MinConfidenceForActionableRecommendation: policy.MinConfidenceForActionableRecommendation.ToString());
    }

    private BenchmarkActionPolicy GetBenchmarkActionPolicy()
    {
        var minBenchmarkSamples = Math.Clamp(_configuration.GetValue<int?>("Advisor:MinBenchmarkSampleCount") ?? 6, 2, 1000);
        var minBaselineRuns = Math.Clamp(_configuration.GetValue<int?>("Advisor:MinRunsForBaseline") ?? 30, 2, 5000);
        var minSamplesForAction = Math.Max(minBenchmarkSamples, minBaselineRuns);
        var minDataQuality = Math.Clamp(_configuration.GetValue<decimal?>("Advisor:MinBenchmarkDataQualityForMediumConfidence") ?? 0.60m, 0m, 1m);
        var configuredConfidence = _configuration.GetValue<string>("Advisor:MinBenchmarkConfidenceForActionableRecommendation");
        if (!Enum.TryParse<AIConfidenceLevel>(configuredConfidence, ignoreCase: true, out var minConfidence))
            minConfidence = AIConfidenceLevel.Medium;

        return new BenchmarkActionPolicy(minSamplesForAction, minDataQuality, minConfidence);
    }

    private static bool MeetsMinimumConfidence(AIConfidenceLevel actual, AIConfidenceLevel minimum)
    {
        return minimum switch
        {
            AIConfidenceLevel.High => actual == AIConfidenceLevel.High,
            AIConfidenceLevel.Medium => actual is AIConfidenceLevel.Medium or AIConfidenceLevel.High,
            _ => true
        };
    }

    private PromptAndTerminologyPolicy GetPromptAndTerminologyPolicy()
    {
        return new PromptAndTerminologyPolicy(
            ExplanationLlmEnabled: _configuration.GetValue<bool?>("Advisor:ExplanationLlmEnabled") ?? false,
            ExplanationLlmMode: _configuration.GetValue<string>("Advisor:ExplanationLlmMode") ?? "DisabledDeterministicTemplatesOnly",
            StructuredEvidenceOnly: _configuration.GetValue<bool?>("Advisor:ExplanationLlmStructuredEvidenceOnly") ?? true,
            RequireJsonSchemaOutput: _configuration.GetValue<bool?>("Advisor:ExplanationLlmRequireJsonSchemaOutput") ?? true,
            ValidateRecommendationLanguage: _configuration.GetValue<bool?>("Advisor:ValidateRecommendationLanguage") ?? true,
            FallbackToInspectOnlyOnLanguageViolation: _configuration.GetValue<bool?>("Advisor:FallbackToInspectOnlyOnLanguageViolation") ?? true,
            MandatoryBackgroundPrompt: "You are a bakery production decision-support assistant. Use only database evidence, benchmarks, process limits, and approved templates. Do not claim certainty. Do not invent missing material, operator, PLC, SCADA, HMI, or equipment-fault facts. Do not instruct automatic machine-control actions. If evidence is weak, say it is not reliable enough and recommend inspection or data review only.",
            ApprovedTerms: new[]
            {
                "possible contributor",
                "evidence suggests",
                "review",
                "verify",
                "check",
                "requires human approval",
                "not reliable enough for an operational suggestion"
            },
            RestrictedTerms: new[]
            {
                "root cause is",
                "caused by",
                "material lot caused",
                "operator caused",
                "plc fault caused",
                "scada fault caused",
                "hmi fault caused",
                "equipment fault caused",
                "ai will automatically adjust"
            },
            BlockedMachineControlPhrases: new[]
            {
                "set machine value",
                "change machine value",
                "increase machine value",
                "decrease machine value",
                "set plc",
                "write to plc",
                "write to scada",
                "change hmi",
                "automatically adjust",
                "automatic machine control"
            },
            ValidationScope: new[]
            {
                "Title",
                "Summary",
                "RecommendedAction",
                "ExpectedImpact"
            },
            FailureFallback: "Fallback to deterministic inspect-only NeedsMoreEvidence guidance; do not approve or mark implemented until wording and evidence pass validation.",
            JsonSchemaPath: _configuration.GetValue<string>("Advisor:ExplanationLlmJsonSchemaPath") ?? "backend/Prompts/ai_recommendation_output.schema.json",
            SchemaVersion: _configuration.GetValue<string>("Advisor:ExplanationLlmSchemaVersion") ?? "ai-recommendation-output.v1",
            ValidateBeforePersistence: _configuration.GetValue<bool?>("Advisor:ExplanationLlmValidateBeforePersistence") ?? true,
            TrackTokenUsageAndCost: _configuration.GetValue<bool?>("Advisor:ExplanationLlmTrackTokenUsageAndCost") ?? true,
            CacheByDeviationFingerprint: _configuration.GetValue<bool?>("Advisor:ExplanationLlmCacheByDeviationFingerprint") ?? true);
    }

    private static RecommendationLanguageValidation ValidateRecommendationLanguage(
        PromptAndTerminologyPolicy policy,
        string title,
        string summary,
        string recommendedAction,
        string expectedImpact)
    {
        var checkedFields = new[] { "Title", "Summary", "RecommendedAction", "ExpectedImpact" };

        if (!policy.ValidateRecommendationLanguage)
        {
            return new RecommendationLanguageValidation(
                Passed: true,
                Status: "validation_disabled",
                Message: "Recommendation wording validation is disabled by configuration.",
                Violations: Array.Empty<string>(),
                CheckedFields: checkedFields,
                Policy: policy);
        }

        var combined = string.Join("\n", new[] { title, summary, recommendedAction, expectedImpact })
            .ToLowerInvariant();

        var violations = new List<string>();
        foreach (var phrase in policy.RestrictedTerms.Concat(policy.BlockedMachineControlPhrases))
        {
            if (!string.IsNullOrWhiteSpace(phrase) && combined.Contains(phrase.ToLowerInvariant(), StringComparison.Ordinal))
                violations.Add(phrase);
        }

        var passed = violations.Count == 0;
        return new RecommendationLanguageValidation(
            Passed: passed,
            Status: passed ? "passed" : "failed_blocked_language",
            Message: passed
                ? "Recommendation wording passed the approved terminology and machine-control language policy."
                : "Recommendation wording contains restricted or machine-control language and must fall back to inspect-only guidance.",
            Violations: violations.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            CheckedFields: checkedFields,
            Policy: policy);
    }

    private RecommendationReliabilityPolicy GetRecommendationReliabilityPolicy()
    {
        return new RecommendationReliabilityPolicy(
            MinConfidenceForRecommendation: Math.Clamp(_configuration.GetValue<decimal?>("Advisor:MinConfidenceForRecommendation") ?? 0.45m, 0m, 1m),
            MinActionableConfidence: Math.Clamp(_configuration.GetValue<decimal?>("Advisor:MinActionableConfidence") ?? 0.60m, 0m, 1m),
            MinEvidenceItemsForRecommendation: Math.Clamp(_configuration.GetValue<int?>("Advisor:MinEvidenceItemsForRecommendation") ?? 6, 1, 100),
            BlockMissingActualOrBenchmarkValues: _configuration.GetValue<bool?>("Advisor:BlockMissingActualOrBenchmarkValues") ?? true,
            BlockUnavailableEvidenceDomains: _configuration.GetValue<bool?>("Advisor:BlockUnavailableEvidenceDomains") ?? true,
            RequireHumanReviewForMediumRiskActions: _configuration.GetValue<bool?>("Advisor:RequireHumanReviewForMediumRiskActions") ?? true);
    }

    private RecommendationReliabilityAssessment AssessRecommendationReliability(
        AIDeviationEvent deviation,
        List<AIRootCauseCandidate> causes,
        List<string> evidence,
        BenchmarkActionabilityAssessment benchmarkAssessment,
        AIActionType actionType,
        AIRiskLevel riskLevel,
        decimal combinedConfidenceScore,
        AIConfidenceLevel combinedConfidenceLevel)
    {
        var policy = GetRecommendationReliabilityPolicy();
        var top = causes[0];
        var reasons = new List<string>();
        var missingValues = new List<string>();
        var unavailableEvidenceDomains = new List<string>();

        if (benchmarkAssessment.BlocksActionableRecommendation)
            reasons.Add($"Benchmark gate blocked actionability: {benchmarkAssessment.Message}");

        if (!deviation.ActualValue.HasValue)
            missingValues.Add("actualValue");
        if (!deviation.ExpectedValue.HasValue && !deviation.BenchmarkMedian.HasValue)
            missingValues.Add("expectedValueOrBenchmarkMedian");
        if (!deviation.DeviationPercent.HasValue)
            missingValues.Add("deviationPercent");

        if (policy.BlockMissingActualOrBenchmarkValues && missingValues.Count > 0)
            reasons.Add($"Missing required deviation value(s): {string.Join(", ", missingValues)}.");

        if (deviation.ConfidenceScore < policy.MinConfidenceForRecommendation)
            reasons.Add($"Deviation confidence {deviation.ConfidenceScore:0.##} is below the minimum recommendation confidence {policy.MinConfidenceForRecommendation:0.##}.");

        if (top.ConfidenceScore < policy.MinConfidenceForRecommendation)
            reasons.Add($"Top root-cause confidence {top.ConfidenceScore:0.##} is below the minimum recommendation confidence {policy.MinConfidenceForRecommendation:0.##}.");

        if (combinedConfidenceScore < policy.MinConfidenceForRecommendation)
            reasons.Add($"Combined recommendation confidence {combinedConfidenceScore:0.##} is below the minimum recommendation confidence {policy.MinConfidenceForRecommendation:0.##}.");

        var evidenceItemCount = evidence.Count + causes.Take(3).Count();
        if (evidenceItemCount < policy.MinEvidenceItemsForRecommendation)
            reasons.Add($"Only {evidenceItemCount} evidence item(s) are available; at least {policy.MinEvidenceItemsForRecommendation} are required.");

        if (top.Category == AIRootCauseCategory.MaterialPossibleUnconfirmed || actionType == AIActionType.MaterialCheckManual)
            unavailableEvidenceDomains.Add("material_lot_traceability_not_integrated");
        if (top.Category == AIRootCauseCategory.Environment || actionType == AIActionType.EnvironmentalReview)
        {
            var hasEnvironmentEvidence = evidence.Any(x =>
                x.Contains("Ambient temperature", StringComparison.OrdinalIgnoreCase)
                || x.Contains("Ambient humidity", StringComparison.OrdinalIgnoreCase)
                || x.Contains("Dough temperature", StringComparison.OrdinalIgnoreCase));
            if (!hasEnvironmentEvidence)
                unavailableEvidenceDomains.Add("environment_values_missing_for_ambient_humidity_or_dough_temperature");
        }
        if (top.Category == AIRootCauseCategory.Maintenance || actionType == AIActionType.CheckMaintenance)
            unavailableEvidenceDomains.Add("equipment_fault_codes_read_only_evidence_not_integrated");

        if (policy.BlockUnavailableEvidenceDomains && unavailableEvidenceDomains.Count > 0)
            reasons.Add($"Unavailable evidence domain(s) prevent operational advice: {string.Join(", ", unavailableEvidenceDomains)}.");

        var requiresMoreEvidence = benchmarkAssessment.BlocksActionableRecommendation
            || (policy.BlockMissingActualOrBenchmarkValues && missingValues.Count > 0)
            || (policy.BlockUnavailableEvidenceDomains && unavailableEvidenceDomains.Count > 0)
            || combinedConfidenceScore < policy.MinConfidenceForRecommendation
            || deviation.ConfidenceScore < policy.MinConfidenceForRecommendation
            || top.ConfidenceScore < policy.MinConfidenceForRecommendation
            || evidenceItemCount < policy.MinEvidenceItemsForRecommendation;

        var reliabilityStatus = requiresMoreEvidence
            ? "NeedsMoreEvidence"
            : (combinedConfidenceScore < policy.MinActionableConfidence || (policy.RequireHumanReviewForMediumRiskActions && riskLevel != AIRiskLevel.Low))
                ? "HumanReviewRequired"
                : "ActionableWithHumanApproval";

        var message = reliabilityStatus switch
        {
            "NeedsMoreEvidence" => reasons.Count == 0
                ? "Evidence is not reliable enough for an operational suggestion. Review or collect more data only."
                : $"Evidence is not reliable enough for an operational suggestion: {string.Join(" ", reasons)}",
            "HumanReviewRequired" => $"Evidence passes the minimum reliability gate, but confidence/risk requires human review. Combined confidence {combinedConfidenceScore:0.##}; action risk {riskLevel}.",
            _ => $"Evidence passes the reliability gate for advisory text. Combined confidence {combinedConfidenceScore:0.##}; human approval remains required."
        };

        return new RecommendationReliabilityAssessment(
            ReliabilityStatus: reliabilityStatus,
            RequiresMoreEvidence: requiresMoreEvidence,
            ApprovalAllowed: !requiresMoreEvidence,
            SafeToSuggest: !requiresMoreEvidence,
            HumanOnly: true,
            MachineControlAllowed: false,
            Message: message,
            Reasons: reasons,
            MissingValues: missingValues,
            UnavailableEvidenceDomains: unavailableEvidenceDomains,
            CombinedConfidenceScore: Clamp01(combinedConfidenceScore),
            CombinedConfidenceLevel: combinedConfidenceLevel.ToString(),
            DeviationConfidenceScore: Clamp01(deviation.ConfidenceScore),
            TopRootCauseConfidenceScore: Clamp01(top.ConfidenceScore),
            EvidenceItemCount: evidenceItemCount,
            ActionType: actionType.ToString(),
            RiskLevel: riskLevel.ToString(),
            Policy: policy);
    }

    private static decimal ToTrustRate(decimal confidenceScore)
    {
        return Math.Round(Clamp01(confidenceScore) * 100m, 0);
    }

    private static string TrustLabel(decimal confidenceScore, AIConfidenceLevel confidenceLevel)
    {
        var rate = ToTrustRate(confidenceScore);
        return confidenceLevel == AIConfidenceLevel.High && rate >= 70m
            ? "High trust"
            : confidenceLevel == AIConfidenceLevel.Medium && rate >= 45m
                ? "Medium trust"
                : "Low trust";
    }

    private static string BuildTrustExplanation(decimal confidenceScore, AIConfidenceLevel confidenceLevel, string reliabilityStatus)
    {
        var rate = ToTrustRate(confidenceScore);
        var label = TrustLabel(confidenceScore, confidenceLevel);
        return $"{label} ({rate:0}%). This is based on deviation strength, benchmark quality, evidence count, and the top supporting signal. It is not a guaranteed probability of success. Status: {reliabilityStatus}.";
    }

    private static string StructuredReliabilityStatus(AIRecommendation recommendation)
    {
        return StructuredReliabilityStatus(recommendation.ReliabilityStatus);
    }

    private static string StructuredReliabilityStatus(string? reliabilityStatus)
    {
        return string.IsNullOrWhiteSpace(reliabilityStatus) ? "Unknown" : reliabilityStatus;
    }

    private static string ExtractBenchmarkGateStatus(object? benchmarkQualityGate)
    {
        if (benchmarkQualityGate is BenchmarkActionabilityAssessment assessment) return assessment.Status;
        if (benchmarkQualityGate is null) return "Unknown";

        try
        {
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(benchmarkQualityGate));
            if (doc.RootElement.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String)
                return status.GetString() ?? "Unknown";
            if (doc.RootElement.TryGetProperty("Status", out status) && status.ValueKind == JsonValueKind.String)
                return status.GetString() ?? "Unknown";
        }
        catch
        {
            // Keep reporting robust; the detailed object remains in EvidenceJson.
        }

        return "Unknown";
    }

    private static string ExtractDecisionExplanation(string? evidenceJson)
    {
        if (string.IsNullOrWhiteSpace(evidenceJson)) return "Decision based on current deviation, benchmark comparison, root-cause score, and available product/process limits.";
        try
        {
            using var doc = JsonDocument.Parse(evidenceJson);
            var root = doc.RootElement;
            var evidence = new List<string>();
            if (root.TryGetProperty("evidence", out var evidenceElement) && evidenceElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in evidenceElement.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        var text = item.GetString();
                        if (!string.IsNullOrWhiteSpace(text)) evidence.Add(text);
                    }
                    if (evidence.Count >= 3) break;
                }
            }
            if (evidence.Count > 0)
                return string.Join(" ", evidence);
        }
        catch
        {
            // Ignore malformed legacy JSON and fall back to a safe explanation.
        }

        return "Decision based on current deviation, benchmark comparison, root-cause score, and available product/process limits.";
    }

    private static string BuildTitle(string metricLabel, AIRootCauseCandidate top)
    {
        return top.Category switch
        {
            AIRootCauseCategory.Proofer => $"Improve proofing result for {metricLabel}",
            AIRootCauseCategory.Oven => $"Stabilize oven result for {metricLabel}",
            AIRootCauseCategory.Packaging => $"Protect box weight and packaging quality",
            AIRootCauseCategory.QualityDefect => $"Reduce VIES/quality defects",
            AIRootCauseCategory.CoolingFreezing => $"Stabilize cooler/freezer result",
            AIRootCauseCategory.LineSpeed => $"Stabilize line speed and product result",
            AIRootCauseCategory.Environment => $"Stabilize dough and room conditions",
            AIRootCauseCategory.DowntimeArea => $"Reduce repeated production interruptions",
            AIRootCauseCategory.Maintenance => $"Check maintenance signal affecting production",
            _ => $"Review production result for {metricLabel}"
        };
    }

    private static string BuildSummary(string productLabel, string metricLabel, AIDeviationEvent deviation, AIRootCauseCandidate top)
    {
        var directionText = string.Equals(deviation.Direction, "LOW", StringComparison.OrdinalIgnoreCase)
            ? "below the normal target"
            : string.Equals(deviation.Direction, "HIGH", StringComparison.OrdinalIgnoreCase)
                ? "above the normal target"
                : "away from the normal target";

        var valueText = deviation.ActualValue.HasValue || deviation.ExpectedValue.HasValue
            ? $"Current value is {Format(deviation.ActualValue)} compared with target/benchmark {Format(deviation.ExpectedValue ?? deviation.BenchmarkMedian)}."
            : "Current value and target are not both available.";

        var focus = UserFacingFocus(top.Category, deviation.MetricCode);
        return $"{productLabel}: {metricLabel} is {directionText}. {valueText} Main area to review: {focus}.";
    }

    private static string BuildActionText(AIActionType actionType, AIRootCauseCandidate top, AIDeviationEvent deviation, string followUpKpi)
    {
        var baseText = actionType switch
        {
            AIActionType.CheckProofer => "Suggested check: compare proofer time and proofer temperature with the approved recipe range. If the process owner agrees, consider a small approved correction to proofer time or temperature, then watch P2/P3 dimensions.",
            AIActionType.CheckOven => "Suggested check: compare oven zone temperatures with the approved recipe range. If the process owner agrees, consider a small approved correction to the relevant oven zone, then watch final dimensions, color, defects, and waste.",
            AIActionType.CheckPackaging => "Suggested check: compare box weight with the minimum allowed weight and check packaging reject reasons. Keep boxes safely above the minimum before trying to reduce giveaway.",
            AIActionType.CheckMaintenance => "Suggested check: ask maintenance to review recent fault-like signals, repeated stops, or unstable equipment behavior in the affected area before production changes are made.",
            AIActionType.QualityHoldReview => "Suggested check: review recent VIES/vision defects, reject reasons, and product measurements. QA or the production manager should decide if extra inspection is needed.",
            AIActionType.MaterialCheckManual => "Suggested check: manually review recent ingredient or packaging material changes outside the AI system before adjusting the process.",
            AIActionType.EnvironmentalReview => "Suggested check: review room conditions and dough temperature. If the process owner agrees, correct the process within approved limits and watch P1/P2/P3 stability.",
            AIActionType.AdjustSpeedWithApproval => "Suggested check: review whether line speed is creating unstable dimensions, waste, or packaging issues. Any speed correction must be approved and done manually by authorized staff.",
            AIActionType.CheckProcessParameter => ProcessParameterAdvice(top.Category, deviation.MetricCode),
            _ => "Suggested check: inspect the affected production area, compare the result with the product target, and record what was found."
        };

        return $"{baseText} Monitor after review: {followUpKpi}.";
    }

    private static string ExpectedImpactFor(string metricCode, AIRootCauseCategory category)
    {
        if (IsDimensionMetric(metricCode))
            return "Expected benefit: more products inside P1/P2/P3 target dimensions and less waste from size variation.";
        if (metricCode is "ESTIMATED_WEIGHT_G" or "BOX_WEIGHT_G")
            return "Expected benefit: box weight stays close to the minimum target without going under the minimum allowed weight.";
        if (metricCode is "DEFECT_RATE_PCT" or "REJECT_RATE_PCT" or "OEE_QUALITY")
            return "Expected benefit: fewer VIES/quality problems, fewer rejects, and less waste.";
        if (metricCode is "PACKAGING_REJECT_RATE")
            return "Expected benefit: fewer packaging rejects and more boxes packed correctly at the target weight.";
        if (metricCode is "PROOFER_TEMPERATURE" or "PROOFER_TIME")
            return "Expected benefit: better product growth through proofing and more stable final dimensions.";
        if (metricCode.StartsWith("OVEN_ZONE_", StringComparison.OrdinalIgnoreCase))
            return "Expected benefit: more stable baking result, fewer visual defects, and less waste.";
        if (metricCode is "COOLER_TEMPERATURE" or "FREEZER_TEMPERATURE")
            return "Expected benefit: more stable final product condition before packaging and fewer quality losses.";
        if (metricCode is "ACTUAL_PRODUCTS_PER_HOUR" or "OEE_TOTAL" or "OEE_PERFORMANCE" or "AVERAGE_LINE_SPEED" or "AVERAGE_ENCODER_SPEED")
            return "Expected benefit: more stable throughput without increasing waste or quality defects.";
        if (metricCode is "DOWNTIME_MINUTES" or "DOWNTIME_EVENTS_COUNT" or "OEE_AVAILABILITY")
            return "Expected benefit: fewer repeated stops and more stable production time.";
        if (category == AIRootCauseCategory.Environment)
            return "Expected benefit: more stable dough and product dimensions across the line.";
        return "Expected benefit: more products on target, less waste, and more stable production.";
    }

    private static string UserFacingFocus(AIRootCauseCategory category, string metricCode)
    {
        if (IsDimensionMetric(metricCode)) return "P1/P2/P3 dimensions and proofing growth";
        if (metricCode is "BOX_WEIGHT_G" or "ESTIMATED_WEIGHT_G") return "product weight and box minimum weight";
        if (metricCode is "DEFECT_RATE_PCT" or "REJECT_RATE_PCT" or "OEE_QUALITY") return "VIES/vision defects and reject reasons";
        return category switch
        {
            AIRootCauseCategory.Proofer => "proofer time and temperature",
            AIRootCauseCategory.Oven => "oven temperature profile",
            AIRootCauseCategory.CoolingFreezing => "cooler/freezer temperature",
            AIRootCauseCategory.Packaging => "box weight, minimum weight, and packaging rejects",
            AIRootCauseCategory.LineSpeed => "line speed and product stability",
            AIRootCauseCategory.Environment => "room conditions and dough temperature",
            _ => "the affected production area"
        };
    }

    private static string ProcessParameterAdvice(AIRootCauseCategory category, string metricCode)
    {
        if (IsDimensionMetric(metricCode))
            return "Suggested check: review P1 dimensions first, then proofer growth and final P3 result. If the process owner agrees, consider a small approved correction to the relevant recipe/process setting and monitor final dimensions.";
        if (metricCode is "BOX_WEIGHT_G" or "ESTIMATED_WEIGHT_G")
            return "Suggested check: review P1 dough piece dimensions and estimated product weight. Keep box weight above the minimum allowed value before reducing overweight giveaway.";
        return category switch
        {
            AIRootCauseCategory.Proofer => "Suggested check: review proofer time and temperature against the product recipe. Consider only approved manual corrections and monitor P2/P3 dimensions.",
            AIRootCauseCategory.Oven => "Suggested check: review oven zone temperatures against the product recipe. Consider only approved manual corrections and monitor defects, color, and final dimensions.",
            AIRootCauseCategory.CoolingFreezing => "Suggested check: review cooler and freezer temperatures. Consider only approved manual corrections and monitor packaging stability and product condition.",
            AIRootCauseCategory.Packaging => "Suggested check: review box weight, package count, and rejects. Keep the pack safely above the minimum allowed weight.",
            _ => "Suggested check: review the relevant process trend with authorized production/process personnel and decide whether an approved manual correction is needed."
        };
    }

    private static bool IsDimensionMetric(string metricCode)
    {
        return metricCode.Contains("P1_", StringComparison.OrdinalIgnoreCase)
            || metricCode.Contains("P2_", StringComparison.OrdinalIgnoreCase)
            || metricCode.Contains("P3_", StringComparison.OrdinalIgnoreCase)
            || metricCode.Contains("LENGTH", StringComparison.OrdinalIgnoreCase)
            || metricCode.Contains("WIDTH", StringComparison.OrdinalIgnoreCase)
            || metricCode.Contains("HEIGHT", StringComparison.OrdinalIgnoreCase);
    }

    private static string FollowUpKpiFor(string metricCode, AIActionType actionType)
    {
        return metricCode switch
        {
            "DEFECT_RATE_PCT" => "Defect rate in the next live window",
            "REJECT_RATE_PCT" => "Reject rate in the next live window",
            "OEE_QUALITY" => "OEE quality in the next live window",
            "ACTUAL_PRODUCTS_PER_HOUR" => "Products per hour in the next live window",
            "OEE_TOTAL" => "OEE total in the next live window",
            "OEE_AVAILABILITY" => "Availability and downtime minutes in the next live window",
            "OEE_PERFORMANCE" => "OEE performance and products/hour in the next live window",
            "DOWNTIME_MINUTES" => "Downtime minutes in the next live window",
            "DOWNTIME_EVENTS_COUNT" => "Downtime event count in the next live window",
            "AVERAGE_LINE_SPEED" => "Average line speed and products/hour in the next live window",
            "AVERAGE_ENCODER_SPEED" => "Encoder speed stability in the next live window",
            "SPEED_STABILITY_SCORE" => "Speed stability score in the next live window",
            "BOX_WEIGHT_G" => "Average box weight in the next live window",
            "PACKAGING_REJECT_RATE" => "Packaging reject rate in the next live window",
            "P1_LENGTH" or "P1_WIDTH" or "P1_HEIGHT" or "P2_LENGTH" or "P2_WIDTH" or "P2_HEIGHT" => "P1/P2 dimensional uniformity in the next live window",
            "P3_LENGTH" or "P3_WIDTH" or "P3_HEIGHT" => "P3 dimensional compliance against masterdata limits in the next live window",
            "PROOFER_TEMPERATURE" => "Proofer temperature and P2/P3 dimensions in the next live window",
            "PROOFER_TIME" => "Proofer time and P2/P3 dimensions in the next live window",
            "OVEN_ZONE_1_TEMP" or "OVEN_ZONE_2_TEMP" or "OVEN_ZONE_3_TEMP" or "OVEN_ZONE_4_TEMP" => "Oven zone temperature and defect rate in the next live window",
            _ => actionType == AIActionType.CheckPackaging ? "Packaging rejects and box weight in the next live window" : "Same metric in the next live window"
        };
    }

    private static AIRiskLevel DetermineRisk(AIActionType actionType, AIRootCauseCategory category, AIDeviationEvent deviation)
    {
        if (actionType is AIActionType.QualityHoldReview or AIActionType.AdjustSpeedWithApproval)
            return AIRiskLevel.Medium;
        if (actionType is AIActionType.CheckOven or AIActionType.CheckProofer or AIActionType.CheckMaintenance)
            return deviation.Severity == AISeverity.Critical ? AIRiskLevel.Medium : AIRiskLevel.Low;
        if (category == AIRootCauseCategory.MaterialPossibleUnconfirmed)
            return AIRiskLevel.Medium;
        return AIRiskLevel.Low;
    }

    private static List<string> BuildEvidence(AIDeviationEvent deviation, List<AIRootCauseCandidate> causes, string productLabel, string metricLabel)
    {
        var evidence = new List<string>
        {
            $"Product: {productLabel}.",
            $"Deviation metric: {metricLabel} ({deviation.MetricCode}).",
            deviation.ActualValue.HasValue || deviation.ExpectedValue.HasValue
                ? $"Actual value {Format(deviation.ActualValue)}, expected/benchmark value {Format(deviation.ExpectedValue ?? deviation.BenchmarkMedian)}."
                : "Actual/expected values were not fully available.",
            deviation.DeviationPercent.HasValue
                ? $"Deviation percent: {deviation.DeviationPercent.Value:0.##}% ({deviation.Direction})."
                : "Deviation percent was not available.",
            $"Deviation severity: {deviation.Severity}; detection reason: {deviation.DetectionReason}.",
            $"Top root-cause candidate: {causes[0].CauseTitle} with confidence {causes[0].ConfidenceLevel} ({causes[0].ConfidenceScore:0.##})."
        };

        foreach (var cause in causes.Take(3))
        {
            evidence.Add($"Candidate {cause.Rank}: {cause.CauseTitle} ({cause.Category}, contribution {cause.ContributionScore:0.##}, confidence {cause.ConfidenceScore:0.##}).");
        }

        evidence.Add("The recommendation is generated from database evidence and deterministic templates, not from direct machine-control access.");
        evidence.Add("The AI Advisor cannot change machine settings; authorized personnel must decide and act manually outside the AI system.");
        return evidence;
    }

    private static string HumanMetric(string metricCode)
    {
        return metricCode switch
        {
            "OEE_TOTAL" => "OEE total",
            "OEE_AVAILABILITY" => "OEE availability",
            "OEE_PERFORMANCE" => "OEE performance",
            "OEE_QUALITY" => "OEE quality",
            "ACTUAL_PRODUCTS_PER_HOUR" => "products per hour",
            "DEFECT_RATE_PCT" => "defect rate",
            "REJECT_RATE_PCT" => "reject rate",
            "DOWNTIME_MINUTES" => "downtime minutes",
            "DOWNTIME_EVENTS_COUNT" => "downtime event count",
            "AVERAGE_LINE_SPEED" => "average line speed",
            "AVERAGE_ENCODER_SPEED" => "average encoder speed",
            "SPEED_STABILITY_SCORE" => "speed stability",
            "P1_LENGTH" => "P1 length",
            "P1_WIDTH" => "P1 width",
            "P1_HEIGHT" => "P1 height",
            "P2_LENGTH" => "P2 length",
            "P2_WIDTH" => "P2 width",
            "P2_HEIGHT" => "P2 height",
            "P3_LENGTH" => "P3 length",
            "P3_WIDTH" => "P3 width",
            "P3_HEIGHT" => "P3 height",
            "ESTIMATED_WEIGHT_G" => "estimated product weight",
            "BOX_WEIGHT_G" => "box/package weight",
            "PACKAGING_REJECT_RATE" => "packaging reject rate",
            "PROOFER_TEMPERATURE" => "proofer temperature",
            "PROOFER_TIME" => "proofer time",
            "OVEN_ZONE_1_TEMP" => "oven zone 1 temperature",
            "OVEN_ZONE_2_TEMP" => "oven zone 2 temperature",
            "OVEN_ZONE_3_TEMP" => "oven zone 3 temperature",
            "OVEN_ZONE_4_TEMP" => "oven zone 4 temperature",
            "COOLER_TEMPERATURE" => "cooler temperature",
            "FREEZER_TEMPERATURE" => "freezer temperature",
            "AMBIENT_TEMPERATURE" => "ambient temperature",
            "AMBIENT_HUMIDITY" => "ambient humidity",
            "DOUGH_TEMPERATURE" => "dough temperature",
            "WATER_TEMPERATURE" => "water temperature",
            _ => metricCode.Replace('_', ' ').ToLowerInvariant()
        };
    }

    private static AIConfidenceLevel ToConfidenceLevel(decimal score)
    {
        score = Clamp01(score);
        return score >= 0.70m ? AIConfidenceLevel.High : score >= 0.40m ? AIConfidenceLevel.Medium : AIConfidenceLevel.Low;
    }

    private static decimal Clamp01(decimal value) => Math.Clamp(value, 0m, 1m);

    private static string Format(decimal? value) => value.HasValue ? value.Value.ToString("0.###") : "n/a";
}
