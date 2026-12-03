using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Step 5 deterministic root-cause hypothesis scoring service.
///
/// This is intentionally advisory-only. It reads production and AI deviation data,
/// writes ranked root-cause evidence into AI-owned tables, and never sends commands
/// to machines, PLCs, SCADA, or any equipment-control interface.
/// </summary>
public class AIRootCauseScoringService
{
    private const string SourceName = "ai-advisor-step5-root-cause-hypothesis-scoring";
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AIRootCauseScoringService> _logger;

    public AIRootCauseScoringService(
        AppDbContext db,
        IConfiguration configuration,
        ILogger<AIRootCauseScoringService> logger)
    {
        _db = db;
        _configuration = configuration;
        _logger = logger;
    }

    public record ScoreRequest(Guid? DeviationEventId, Guid? RunId, bool Force = false, int MaxDeviations = 50);

    public record ScoreResult(
        int DeviationsRequested,
        int DeviationsProcessed,
        int CandidatesCreated,
        int DeviationsSkipped,
        DateTime GeneratedAtUtc,
        List<ScoredDeviationResult> Deviations);

    public record ScoredDeviationResult(
        Guid DeviationEventId,
        Guid RunId,
        string MetricCode,
        string Status,
        int CandidateCount,
        string Message,
        List<ScoredCandidateResult> Candidates);

    public record ScoredCandidateResult(
        Guid? CandidateId,
        string Category,
        string CauseCode,
        string CauseTitle,
        int Rank,
        decimal ContributionScore,
        decimal ConfidenceScore,
        string ConfidenceLevel,
        string? RecommendedActionType);

    private sealed record CandidateDraft(
        AIRootCauseCategory Category,
        string CauseCode,
        string CauseTitle,
        List<string> Evidence,
        decimal ContributionScore,
        decimal ConfidenceScore,
        AIActionType RecommendedActionType);

    private sealed record RootCauseScoringPolicy(
        int MinObservableEvidenceItems,
        decimal MinConfidenceForOperationalHypothesis,
        bool ExpertValidationRequiredForTopCandidates,
        string[] ExpertValidationRoles);

    private sealed record RangeStatus(string Code, string Label, decimal? Value, decimal? Min, decimal? Target, decimal? Max, string Source)
    {
        public bool HasValue => Value.HasValue;
        public bool IsLow => Value.HasValue && Min.HasValue && Value.Value < Min.Value;
        public bool IsHigh => Value.HasValue && Max.HasValue && Value.Value > Max.Value;
        public bool IsOutside => IsLow || IsHigh;
        public string Direction => IsLow ? "below" : IsHigh ? "above" : "within";
    }

    public async Task<ScoreResult> ScoreAsync(ScoreRequest request, CancellationToken ct)
    {
        var maxDeviations = Math.Clamp(request.MaxDeviations <= 0 ? 150 : request.MaxDeviations, 1, 250);

        IQueryable<AIDeviationEvent> query = _db.AIDeviationEvents
            .Include(x => x.LiveWindowFeature)
            .Where(x => x.Status == AIDeviationStatus.Open || x.Status == AIDeviationStatus.Acknowledged);

        if (request.DeviationEventId is not null)
            query = query.Where(x => x.Id == request.DeviationEventId.Value);
        if (request.RunId is not null)
            query = query.Where(x => x.RunId == request.RunId.Value);

        var deviations = await query
            .OrderByDescending(x => x.DetectedAtUtc)
            .Take(maxDeviations)
            .ToListAsync(ct);

        var results = new List<ScoredDeviationResult>();
        var processed = 0;
        var skipped = 0;
        var createdTotal = 0;

        foreach (var deviation in deviations)
        {
            ct.ThrowIfCancellationRequested();

            var existingCount = await _db.AIRootCauseCandidates.CountAsync(x => x.DeviationEventId == deviation.Id && !x.IsSuperseded, ct);
            if (existingCount > 0 && !request.Force)
            {
                skipped++;
                results.Add(new ScoredDeviationResult(
                    deviation.Id,
                    deviation.RunId,
                    deviation.MetricCode,
                    "skipped_existing_candidates",
                    existingCount,
                    "Root-cause candidates already exist. Use force=true to recalculate.",
                    new()));
                continue;
            }

            var maxExistingBatchVersion = await _db.AIRootCauseCandidates
                .Where(x => x.DeviationEventId == deviation.Id)
                .Select(x => (int?)x.CandidateBatchVersion)
                .MaxAsync(ct) ?? 0;
            var scoringVersion = maxExistingBatchVersion + 1;
            if (request.Force && existingCount > 0)
            {
                var existing = await _db.AIRootCauseCandidates
                    .Where(x => x.DeviationEventId == deviation.Id && !x.IsSuperseded)
                    .ToListAsync(ct);
                foreach (var old in existing)
                {
                    old.IsSuperseded = true;
                    old.IsCurrent = false;
                    old.SupersededAtUtc = DateTime.UtcNow;
                    old.SupersededReason = "Forced root-cause recalculation created a newer candidate batch; historical evidence is retained for audit/drill-down.";
                    old.UpdatedAtUtc = DateTime.UtcNow;
                    old.UpdatedBy = "system";
                    old.Source = SourceName + ":superseded";
                }
                await _db.SaveChangesAsync(ct);
            }

            var candidateBatchId = Guid.NewGuid();

            try
            {
                var candidates = await BuildCandidatesAsync(deviation, ct);
                var maxCandidates = Math.Clamp(_configuration.GetValue<int?>("Advisor:RootCauseMaxCandidatesPerDeviation") ?? 5, 1, 10);

                var ranked = candidates
                    .GroupBy(x => x.CauseCode)
                    .Select(g => MergeDuplicateDrafts(g.ToList()))
                    .OrderByDescending(x => x.ContributionScore)
                    .ThenByDescending(x => x.ConfidenceScore)
                    .Take(maxCandidates)
                    .ToList();

                var saved = new List<ScoredCandidateResult>();
                var rank = 1;
                foreach (var draft in ranked)
                {
                    var policy = GetRootCauseScoringPolicy();
                    var observableEvidenceItems = draft.Evidence.Count(x => !string.IsNullOrWhiteSpace(x));
                    var blockedClaims = BlockedClaimsFor(draft.Category);
                    var limitations = LimitationsFor(draft.Category, observableEvidenceItems, policy).ToList();
                    var requiresMoreEvidence = observableEvidenceItems < policy.MinObservableEvidenceItems || draft.ConfidenceScore < policy.MinConfidenceForOperationalHypothesis;
                    var adjustedConfidenceScore = requiresMoreEvidence ? Math.Min(draft.ConfidenceScore, 0.39m) : draft.ConfidenceScore;
                    var confidenceLevel = ToConfidenceLevel(adjustedConfidenceScore);
                    var requiresExpertValidation = rank == 1 && policy.ExpertValidationRequiredForTopCandidates;
                    var evidencePayload = new
                    {
                        evidence = draft.Evidence,
                        rootCauseAssessment = new
                        {
                            isHypothesis = true,
                            observableEvidenceItems,
                            requiresMoreEvidence,
                            requiresExpertValidation,
                            expertValidation = new { roles = policy.ExpertValidationRoles },
                            limitations,
                            blockedClaims,
                            scoringPolicy = policy,
                            languageRule = "Treat candidates as ranked hypotheses only. Do not state that a root cause is confirmed unless direct evidence is integrated and scored."
                        },
                        advisoryOnly = true,
                        safetyBoundary = "AI Advisor only reads production data and writes text/evidence into AI tables. It cannot and must not control machines or change production equipment settings.",
                        generatedFrom = "deterministic_root_cause_scoring",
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
                        }
                    };

                    var entity = new AIRootCauseCandidate
                    {
                        Id = Guid.NewGuid(),
                        DeviationEventId = deviation.Id,
                        Category = draft.Category,
                        CauseCode = draft.CauseCode,
                        CauseTitle = draft.CauseTitle,
                        EvidenceJson = JsonSerializer.Serialize(evidencePayload),
                        CandidateBatchId = candidateBatchId,
                        CandidateBatchVersion = scoringVersion,
                        RequiresMoreEvidence = requiresMoreEvidence,
                        RequiresExpertValidation = requiresExpertValidation,
                        ReliabilityStatus = requiresMoreEvidence ? "NeedsMoreEvidence" : requiresExpertValidation ? "HumanReviewRequired" : "HypothesisReadyForReview",
                        HumanReviewRequired = requiresExpertValidation || requiresMoreEvidence,
                        BlocksActionableRecommendation = requiresMoreEvidence,
                        BenchmarkGateStatus = "not_applicable",
                        RootCauseScoringVersion = "root-cause-scoring.v2",
                        DataQualityStatus = requiresMoreEvidence ? "WeakOrMissingEvidence" : "EvidenceAvailable",
                        DecisionPolicyStatus = "AdvisoryOnlyHumanReview",
                        IsCurrent = true,
                        IsSuperseded = false,
                        ContributionScore = Clamp01(draft.ContributionScore),
                        ConfidenceScore = Clamp01(adjustedConfidenceScore),
                        ConfidenceLevel = confidenceLevel,
                        Rank = rank,
                        RecommendedActionType = draft.RecommendedActionType,
                        CreatedAtUtc = DateTime.UtcNow,
                        Source = SourceName
                    };

                    _db.AIRootCauseCandidates.Add(entity);
                    await _db.SaveChangesAsync(ct);

                    saved.Add(new ScoredCandidateResult(
                        entity.Id,
                        entity.Category.ToString(),
                        entity.CauseCode,
                        entity.CauseTitle,
                        entity.Rank,
                        entity.ContributionScore,
                        entity.ConfidenceScore,
                        entity.ConfidenceLevel.ToString(),
                        entity.RecommendedActionType?.ToString()));

                    rank++;
                }

                processed++;
                createdTotal += saved.Count;
                results.Add(new ScoredDeviationResult(
                    deviation.Id,
                    deviation.RunId,
                    deviation.MetricCode,
                    "created",
                    saved.Count,
                    saved.Count == 0
                        ? "No strong root-cause candidates were found from available data. The system did not invent missing causes."
                        : "Deterministic advisory-only root-cause candidates created.",
                    saved));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to score AI root causes for deviation {DeviationEventId}", deviation.Id);
                skipped++;
                results.Add(new ScoredDeviationResult(
                    deviation.Id,
                    deviation.RunId,
                    deviation.MetricCode,
                    "error",
                    0,
                    ex.Message,
                    new()));
            }
        }

        return new ScoreResult(
            DeviationsRequested: deviations.Count,
            DeviationsProcessed: processed,
            CandidatesCreated: createdTotal,
            DeviationsSkipped: skipped,
            GeneratedAtUtc: DateTime.UtcNow,
            Deviations: results);
    }

    public async Task<object> GetSummaryAsync(CancellationToken ct)
    {
        var total = await _db.AIRootCauseCandidates.AsNoTracking().CountAsync(ct);
        var deviationsWithCandidates = await _db.AIRootCauseCandidates.AsNoTracking()
            .Where(x => !x.IsSuperseded)
            .Select(x => x.DeviationEventId)
            .Distinct()
            .CountAsync(ct);
        var openDeviations = await _db.AIDeviationEvents.AsNoTracking()
            .Where(x => x.Status == AIDeviationStatus.Open || x.Status == AIDeviationStatus.Acknowledged)
            .Select(x => x.Id)
            .ToListAsync(ct);
        var openDeviationIdsWithCandidates = await _db.AIRootCauseCandidates.AsNoTracking()
            .Where(x => openDeviations.Contains(x.DeviationEventId) && !x.IsSuperseded)
            .Select(x => x.DeviationEventId)
            .Distinct()
            .ToListAsync(ct);
        var createdLast24hFrom = DateTime.UtcNow.AddHours(-24);
        var createdLast24h = await _db.AIRootCauseCandidates.AsNoTracking()
            .CountAsync(x => x.CreatedAtUtc >= createdLast24hFrom && !x.IsSuperseded, ct);

        var byCategoryRaw = await _db.AIRootCauseCandidates.AsNoTracking()
            .Where(x => !x.IsSuperseded)
            .GroupBy(x => x.Category)
            .Select(g => new { key = g.Key, count = g.Count() })
            .ToListAsync(ct);

        var byCategory = byCategoryRaw
            .Select(x => new { category = x.key.ToString(), x.count })
            .OrderByDescending(x => x.count)
            .ToList();

        var byConfidenceRaw = await _db.AIRootCauseCandidates.AsNoTracking()
            .Where(x => !x.IsSuperseded)
            .GroupBy(x => x.ConfidenceLevel)
            .Select(g => new { key = g.Key, count = g.Count() })
            .ToListAsync(ct);

        var byConfidence = byConfidenceRaw
            .Select(x => new { confidenceLevel = x.key.ToString(), x.count })
            .OrderBy(x => x.confidenceLevel)
            .ToList();

        var latestRaw = await _db.AIRootCauseCandidates.AsNoTracking()
            .Where(x => !x.IsSuperseded)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(25)
            .Select(x => new
            {
                x.Id,
                x.DeviationEventId,
                x.Category,
                x.CauseCode,
                x.CauseTitle,
                x.Rank,
                x.ContributionScore,
                x.ConfidenceScore,
                x.ConfidenceLevel,
                x.RecommendedActionType,
                x.CandidateBatchId,
                x.CandidateBatchVersion,
                x.RequiresMoreEvidence,
                x.RequiresExpertValidation,
                x.IsSuperseded,
                x.SupersededAtUtc,
                x.CreatedAtUtc
            })
            .ToListAsync(ct);

        var latest = latestRaw.Select(x => new
        {
            x.Id,
            x.DeviationEventId,
            category = x.Category.ToString(),
            x.CauseCode,
            x.CauseTitle,
            x.Rank,
            x.ContributionScore,
            x.ConfidenceScore,
            confidenceLevel = x.ConfidenceLevel.ToString(),
            recommendedActionType = x.RecommendedActionType == null ? null : x.RecommendedActionType.ToString(),
            isHypothesis = true,
            x.CandidateBatchId,
            x.CandidateBatchVersion,
            requiresMoreEvidence = x.RequiresMoreEvidence,
            requiresExpertValidation = x.RequiresExpertValidation,
            x.IsSuperseded,
            x.SupersededAtUtc,
            x.CreatedAtUtc
        }).ToList();

        return new
        {
            totalRootCauseCandidates = total,
            deviationsWithRootCauseCandidates = deviationsWithCandidates,
            openDeviationsWithoutRootCauseCandidates = Math.Max(0, openDeviations.Count - openDeviationIdsWithCandidates.Count),
            createdLast24h,
            supersededCandidateCount = await _db.AIRootCauseCandidates.AsNoTracking().CountAsync(x => x.IsSuperseded, ct),
            hypothesesRequiringMoreEvidence = await _db.AIRootCauseCandidates.AsNoTracking().CountAsync(x => !x.IsSuperseded && x.RequiresMoreEvidence, ct),
            hypothesesRequiringExpertValidation = await _db.AIRootCauseCandidates.AsNoTracking().CountAsync(x => !x.IsSuperseded && x.RequiresExpertValidation, ct),
            scoringPolicy = GetRootCauseScoringPolicy(),
            blockedUnsupportedClaims = new[]
            {
                "material-lot caused",
                "operator caused",
                "PLC fault caused",
                "SCADA/HMI fault caused",
                "equipment fault caused",
                "AI automatically adjusted"
            },
            byCategory,
            byConfidence,
            latest,
            advisoryOnly = true,
            safetyBoundary = "Root-cause scoring creates text/evidence records only. It does not control machines, PLCs, SCADA, or production equipment.",
            generatedAtUtc = DateTime.UtcNow
        };
    }

    private RootCauseScoringPolicy GetRootCauseScoringPolicy()
    {
        var roles = (_configuration.GetValue<string>("Advisor:RootCauseExpertValidationRoles") ?? "Process,QA,Maintenance")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return new RootCauseScoringPolicy(
            MinObservableEvidenceItems: Math.Clamp(_configuration.GetValue<int?>("Advisor:RootCauseMinObservableEvidenceItems") ?? 2, 1, 20),
            MinConfidenceForOperationalHypothesis: Math.Clamp(_configuration.GetValue<decimal?>("Advisor:RootCauseMinConfidenceForOperationalHypothesis") ?? 0.45m, 0m, 1m),
            ExpertValidationRequiredForTopCandidates: _configuration.GetValue<bool?>("Advisor:RootCauseExpertValidationRequiredForTopCandidates") ?? true,
            ExpertValidationRoles: roles.Length == 0 ? new[] { "Process", "QA", "Maintenance" } : roles);
    }

    private static IEnumerable<string> LimitationsFor(AIRootCauseCategory category, int observableEvidenceItems, RootCauseScoringPolicy policy)
    {
        if (observableEvidenceItems < policy.MinObservableEvidenceItems)
            yield return $"Only {observableEvidenceItems} observable evidence item(s) available; at least {policy.MinObservableEvidenceItems} are required for stronger confidence.";
        if (category == AIRootCauseCategory.MaterialPossibleUnconfirmed)
            yield return "Material lot traceability is not integrated; material context can be checked manually only.";
        if (category == AIRootCauseCategory.Environment)
            yield return "Environment hypotheses use only populated ambient temperature, ambient humidity, and P1/P2 dough-temperature values. Water temperature remains unavailable until a trusted source is integrated.";
        if (category == AIRootCauseCategory.Maintenance)
            yield return "Read-only PLC/SCADA/equipment fault-code evidence is not integrated; maintenance context is investigative only.";
    }

    private static string[] BlockedClaimsFor(AIRootCauseCategory category)
    {
        var common = new List<string>
        {
            "root cause is confirmed",
            "caused by",
            "AI adjusted machine settings"
        };

        if (category == AIRootCauseCategory.MaterialPossibleUnconfirmed)
            common.Add("material lot caused");
        if (category == AIRootCauseCategory.Maintenance)
        {
            common.Add("PLC fault caused");
            common.Add("SCADA/HMI fault caused");
            common.Add("equipment fault caused");
        }
        if (category == AIRootCauseCategory.Environment)
            common.Add("environment caused without direct ambient/humidity/dough-temperature evidence");

        return common.ToArray();
    }

    private async Task<List<CandidateDraft>> BuildCandidatesAsync(AIDeviationEvent deviation, CancellationToken ct)
    {
        AILiveWindowFeature? window = deviation.LiveWindowFeature;
        if (window is null && deviation.LiveWindowFeatureId is not null)
        {
            window = await _db.AILiveWindowFeatures.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == deviation.LiveWindowFeatureId.Value, ct);
        }

        var processLimits = await _db.ProductProcessLimits.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ProductId == deviation.ProductId, ct);

        var run = await _db.Runs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == deviation.RunId, ct);
        var runStart = window?.WindowStartUtc ?? run?.StartUtc ?? deviation.DetectedAtUtc.AddMinutes(-10);
        var runEnd = window?.WindowEndUtc ?? deviation.DetectedAtUtc;
        if (runEnd <= runStart) runStart = runEnd.AddMinutes(-10);

        var windowStartWithLookback = runStart.AddMinutes(-15);
        var candidates = new List<CandidateDraft>();

        AddPrimaryMetricCandidate(candidates, deviation, window);

        if (window is not null)
        {
            AddLineSpeedCandidates(candidates, deviation, window, processLimits);
            AddProcessTemperatureCandidates(candidates, deviation, window, processLimits);
            AddPackagingCandidates(candidates, deviation, window, processLimits);
            AddEnvironmentCandidates(candidates, deviation, window);
        }

        await AddDowntimeCandidatesAsync(candidates, deviation, runStart, runEnd, ct);
        await AddQualityDefectCandidatesAsync(candidates, deviation, runStart, runEnd, ct);
        await AddBatchTransitionCandidatesAsync(candidates, deviation, windowStartWithLookback, runEnd, ct);
        await AddMaintenanceContextCandidatesAsync(candidates, deviation, runStart, runEnd, ct);
        AddMaterialLimitationCandidateIfNeeded(candidates, deviation);

        return candidates;
    }

    private static void AddPrimaryMetricCandidate(List<CandidateDraft> candidates, AIDeviationEvent deviation, AILiveWindowFeature? window)
    {
        var evidence = new List<string>
        {
            $"Deviation metric {deviation.MetricCode} is {deviation.Direction.ToLowerInvariant()} expected range.",
            $"Actual value: {Format(deviation.ActualValue)}; expected value: {Format(deviation.ExpectedValue)}; deviation: {Format(deviation.DeviationPercent)}%.",
            "This candidate is based on the detected deviation itself and is advisory-only."
        };

        var confidence = BaseConfidence(deviation, window, 0.50m);
        var score = deviation.Severity == AISeverity.Critical ? 0.75m : deviation.Severity == AISeverity.Warning ? 0.65m : 0.50m;

        if (IsPerformanceMetric(deviation.MetricCode))
        {
            candidates.Add(new CandidateDraft(
                AIRootCauseCategory.LineSpeed,
                "PERFORMANCE_BELOW_EXPECTED",
                "Performance is below expected benchmark",
                evidence,
                score,
                confidence,
                AIActionType.InspectOnly));
        }
        else if (IsQualityMetric(deviation.MetricCode))
        {
            candidates.Add(new CandidateDraft(
                AIRootCauseCategory.QualityDefect,
                "QUALITY_DEVIATION_DETECTED",
                "Quality or product measurement deviation detected",
                evidence,
                score,
                confidence,
                AIActionType.QualityHoldReview));
        }
        else if (IsPackagingMetric(deviation.MetricCode))
        {
            candidates.Add(new CandidateDraft(
                AIRootCauseCategory.Packaging,
                "PACKAGING_DEVIATION_DETECTED",
                "Packaging deviation detected",
                evidence,
                score,
                confidence,
                AIActionType.CheckPackaging));
        }
        else if (deviation.MetricCode.StartsWith("PROOFER", StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(new CandidateDraft(
                AIRootCauseCategory.Proofer,
                "PROOFER_DEVIATION_DETECTED",
                "Proofer process deviation detected",
                evidence,
                score,
                confidence,
                AIActionType.CheckProofer));
        }
        else if (deviation.MetricCode.StartsWith("OVEN", StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(new CandidateDraft(
                AIRootCauseCategory.Oven,
                "OVEN_DEVIATION_DETECTED",
                "Oven temperature deviation detected",
                evidence,
                score,
                confidence,
                AIActionType.CheckOven));
        }
        else if (deviation.MetricCode.Contains("COOLER", StringComparison.OrdinalIgnoreCase) || deviation.MetricCode.Contains("FREEZER", StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(new CandidateDraft(
                AIRootCauseCategory.CoolingFreezing,
                "COOLING_FREEZING_DEVIATION_DETECTED",
                "Cooling or freezing deviation detected",
                evidence,
                score,
                confidence,
                AIActionType.CheckProcessParameter));
        }
        else if (IsEnvironmentMetric(deviation.MetricCode))
        {
            candidates.Add(new CandidateDraft(
                AIRootCauseCategory.Environment,
                "ENVIRONMENTAL_DEVIATION_DETECTED",
                "Environmental or utility condition deviation detected",
                evidence,
                score,
                confidence,
                AIActionType.EnvironmentalReview));
        }
    }

    private static void AddLineSpeedCandidates(List<CandidateDraft> candidates, AIDeviationEvent deviation, AILiveWindowFeature window, ProductProcessLimits? limits)
    {
        var lineSpeed = new RangeStatus("AVERAGE_LINE_SPEED", "line speed", window.AverageLineSpeed, limits?.LineSpeedMinMps, limits?.LineSpeedTargetMps, limits?.LineSpeedMaxMps, "ProductProcessLimits");
        var productsPerHour = new RangeStatus("ACTUAL_PRODUCTS_PER_HOUR", "products per hour", window.ProductsPerHour, limits?.ProductsPerHourMin, limits?.ProductsPerHourTarget, limits?.ProductsPerHourMax, "ProductProcessLimits");

        if (IsPerformanceMetric(deviation.MetricCode) || deviation.MetricCode is "AVERAGE_LINE_SPEED" or "AVERAGE_ENCODER_SPEED" or "SPEED_STABILITY_SCORE")
        {
            var evidence = new List<string>();
            if (lineSpeed.IsOutside)
                evidence.Add($"Average line speed is {Format(lineSpeed.Value)} and is {lineSpeed.Direction} configured range {FormatRange(lineSpeed)}.");
            if (productsPerHour.IsOutside)
                evidence.Add($"Products/hour is {Format(productsPerHour.Value)} and is {productsPerHour.Direction} configured range {FormatRange(productsPerHour)}.");
            if (window.SpeedStabilityScore.HasValue && window.SpeedStabilityScore.Value > 0.20m)
                evidence.Add($"Speed stability score is {Format(window.SpeedStabilityScore)}, indicating unstable speed in the live window.");
            if (window.AverageEncoderSpeed.HasValue && window.AverageLineSpeed.HasValue && Math.Abs(window.AverageEncoderSpeed.Value - window.AverageLineSpeed.Value) > 0.05m)
                evidence.Add($"Encoder speed {Format(window.AverageEncoderSpeed)} differs from reported line speed {Format(window.AverageLineSpeed)}.");

            if (evidence.Count > 0)
            {
                evidence.Add("Action must be manual/advisory only; the AI does not change speed settings.");
                candidates.Add(new CandidateDraft(
                    AIRootCauseCategory.LineSpeed,
                    "LINE_SPEED_OR_STABILITY_ISSUE",
                    "Line speed or speed stability may be contributing",
                    evidence,
                    0.78m,
                    BaseConfidence(deviation, window, 0.70m),
                    AIActionType.InspectOnly));
            }
        }
    }

    private static void AddProcessTemperatureCandidates(List<CandidateDraft> candidates, AIDeviationEvent deviation, AILiveWindowFeature window, ProductProcessLimits? limits)
    {
        if (limits is null) return;

        var prooferTemp = new RangeStatus("PROOFER_TEMPERATURE", "proofer temperature", window.AverageProoferTemperature, limits.ProoferTemperatureMinC, limits.ProoferTemperatureTargetC, limits.ProoferTemperatureMaxC, "ProductProcessLimits");
        var prooferTime = new RangeStatus("PROOFER_TIME", "proofer time", window.AverageProoferTime, limits.ProoferTimeMinMinutes, limits.ProoferTimeTargetMinutes, limits.ProoferTimeMaxMinutes, "ProductProcessLimits");
        var ovens = new[]
        {
            new RangeStatus("OVEN_ZONE_1_TEMP", "oven zone 1", window.AverageOvenZone1Temperature, limits.OvenZone1TemperatureMinC, limits.OvenZone1TemperatureTargetC, limits.OvenZone1TemperatureMaxC, "ProductProcessLimits"),
            new RangeStatus("OVEN_ZONE_2_TEMP", "oven zone 2", window.AverageOvenZone2Temperature, limits.OvenZone2TemperatureMinC, limits.OvenZone2TemperatureTargetC, limits.OvenZone2TemperatureMaxC, "ProductProcessLimits"),
            new RangeStatus("OVEN_ZONE_3_TEMP", "oven zone 3", window.AverageOvenZone3Temperature, limits.OvenZone3TemperatureMinC, limits.OvenZone3TemperatureTargetC, limits.OvenZone3TemperatureMaxC, "ProductProcessLimits"),
            new RangeStatus("OVEN_ZONE_4_TEMP", "oven zone 4", window.AverageOvenZone4Temperature, limits.OvenZone4TemperatureMinC, limits.OvenZone4TemperatureTargetC, limits.OvenZone4TemperatureMaxC, "ProductProcessLimits")
        };
        var cooler = new RangeStatus("COOLER_TEMPERATURE", "cooler temperature", window.AverageCoolerTemperature, limits.CoolerTemperatureMinC, limits.CoolerTemperatureTargetC, limits.CoolerTemperatureMaxC, "ProductProcessLimits");
        var freezer = new RangeStatus("FREEZER_TEMPERATURE", "freezer temperature", window.AverageFreezerTemperature, limits.FreezerTemperatureMinC, limits.FreezerTemperatureTargetC, limits.FreezerTemperatureMaxC, "ProductProcessLimits");

        if (deviation.MetricCode.StartsWith("PROOFER", StringComparison.OrdinalIgnoreCase) || IsP2GrowthOrDimensionalMetric(deviation.MetricCode))
        {
            var evidence = new List<string>();
            if (prooferTemp.IsOutside) evidence.Add($"Proofer temperature is {Format(prooferTemp.Value)} and is {prooferTemp.Direction} configured range {FormatRange(prooferTemp)}.");
            if (prooferTime.IsOutside) evidence.Add($"Proofer time is {Format(prooferTime.Value)} and is {prooferTime.Direction} configured range {FormatRange(prooferTime)}.");
            if (evidence.Count > 0)
            {
                candidates.Add(new CandidateDraft(
                    AIRootCauseCategory.Proofer,
                    "PROOFER_OUT_OF_RANGE",
                    "Proofer condition may be contributing",
                    evidence,
                    0.82m,
                    BaseConfidence(deviation, window, 0.76m),
                    AIActionType.CheckProofer));
            }
        }

        if (deviation.MetricCode.StartsWith("OVEN", StringComparison.OrdinalIgnoreCase) || IsVisOrPostBakeQualityMetric(deviation.MetricCode))
        {
            var evidence = ovens.Where(x => x.IsOutside)
                .Select(x => $"{x.Label} is {Format(x.Value)} and is {x.Direction} configured range {FormatRange(x)}.")
                .ToList();
            if (evidence.Count > 0)
            {
                candidates.Add(new CandidateDraft(
                    AIRootCauseCategory.Oven,
                    "OVEN_ZONE_OUT_OF_RANGE",
                    "Oven temperature condition may be contributing",
                    evidence,
                    0.80m,
                    BaseConfidence(deviation, window, 0.74m),
                    AIActionType.CheckOven));
            }
        }

        var isP3DimensionalMetric = deviation.MetricCode.StartsWith("P3_", StringComparison.OrdinalIgnoreCase)
            && (deviation.MetricCode.Contains("LENGTH", StringComparison.OrdinalIgnoreCase)
                || deviation.MetricCode.Contains("WIDTH", StringComparison.OrdinalIgnoreCase)
                || deviation.MetricCode.Contains("HEIGHT", StringComparison.OrdinalIgnoreCase)
                || deviation.MetricCode.Contains("VOLUME", StringComparison.OrdinalIgnoreCase));

        if (deviation.MetricCode.Contains("COOLER", StringComparison.OrdinalIgnoreCase)
            || deviation.MetricCode.Contains("FREEZER", StringComparison.OrdinalIgnoreCase)
            || IsPackagingMetric(deviation.MetricCode)
            || isP3DimensionalMetric)
        {
            var evidence = new List<string>();
            if (cooler.IsOutside) evidence.Add($"Cooler temperature is {Format(cooler.Value)} and is {cooler.Direction} configured range {FormatRange(cooler)}.");
            if (freezer.IsOutside) evidence.Add($"Freezer temperature is {Format(freezer.Value)} and is {freezer.Direction} configured range {FormatRange(freezer)}.");
            if (evidence.Count > 0)
            {
                candidates.Add(new CandidateDraft(
                    AIRootCauseCategory.CoolingFreezing,
                    "COOLING_FREEZING_OUT_OF_RANGE",
                    "Cooling/freezing condition may be contributing",
                    evidence,
                    0.70m,
                    BaseConfidence(deviation, window, 0.66m),
                    AIActionType.CheckProcessParameter));
            }
        }
    }

    private static void AddPackagingCandidates(List<CandidateDraft> candidates, AIDeviationEvent deviation, AILiveWindowFeature window, ProductProcessLimits? limits)
    {
        if (!IsPackagingMetric(deviation.MetricCode) && deviation.MetricCode != "DOWNTIME_MINUTES" && deviation.MetricCode != "DOWNTIME_EVENTS_COUNT") return;

        var boxWeight = new RangeStatus("BOX_WEIGHT_G", "box weight", window.AverageBoxWeightG, limits?.PackAverageWeightMinG, limits?.PackAverageWeightTargetG, limits?.PackAverageWeightMaxG, "ProductProcessLimits");
        var evidence = new List<string>();

        if (boxWeight.IsOutside)
            evidence.Add($"Average box weight is {Format(boxWeight.Value)} and is {boxWeight.Direction} configured range {FormatRange(boxWeight)}.");
        if (window.PackagingRejectRate.HasValue && window.PackagingRejectRate.Value > 0)
            evidence.Add($"Packaging reject rate in the live window is {Format(window.PackagingRejectRate)}.");
        if (deviation.MetricCode == "PACKAGING_REJECT_RATE")
            evidence.Add("The deviation itself is packaging reject rate above expected range.");
        if (deviation.MetricCode == "BOX_WEIGHT_G")
            evidence.Add("The deviation itself is box/package weight outside expected range.");

        if (evidence.Count > 0)
        {
            candidates.Add(new CandidateDraft(
                AIRootCauseCategory.Packaging,
                "PACKAGING_WEIGHT_OR_REJECT_ISSUE",
                "Packaging weight or reject condition may be contributing",
                evidence,
                0.78m,
                BaseConfidence(deviation, window, 0.72m),
                AIActionType.CheckPackaging));
        }
    }

    private static void AddEnvironmentCandidates(List<CandidateDraft> candidates, AIDeviationEvent deviation, AILiveWindowFeature window)
    {
        if (!IsEnvironmentMetric(deviation.MetricCode) && !IsQualityMetric(deviation.MetricCode)) return;

        var evidence = new List<string>();
        if (window.AverageAmbientTemperature.HasValue) evidence.Add($"Ambient temperature in the window is {Format(window.AverageAmbientTemperature)}.");
        if (window.AverageAmbientHumidity.HasValue) evidence.Add($"Ambient humidity in the window is {Format(window.AverageAmbientHumidity)}.");
        if (window.AverageDoughTemperature.HasValue) evidence.Add($"Dough temperature in the window is {Format(window.AverageDoughTemperature)}.");
        if (window.AverageWaterTemperature.HasValue) evidence.Add($"Water temperature in the window is {Format(window.AverageWaterTemperature)}.");

        if (IsEnvironmentMetric(deviation.MetricCode) && evidence.Count > 0)
        {
            evidence.Insert(0, "The detected deviation is directly related to environmental/process utility data.");
            candidates.Add(new CandidateDraft(
                AIRootCauseCategory.Environment,
                "ENVIRONMENTAL_CONDITION_DEVIATION",
                "Environmental or utility condition may be contributing",
                evidence,
                0.72m,
                BaseConfidence(deviation, window, 0.65m),
                AIActionType.EnvironmentalReview));
        }
        else if (IsQualityMetric(deviation.MetricCode) && evidence.Count >= 2)
        {
            evidence.Add("Environmental data is available, but no material lot data exists, so this is contextual rather than confirmed causal evidence.");
            candidates.Add(new CandidateDraft(
                AIRootCauseCategory.Environment,
                "ENVIRONMENTAL_CONTEXT_FOR_QUALITY",
                "Environmental conditions should be reviewed as context",
                evidence,
                0.42m,
                BaseConfidence(deviation, window, 0.42m),
                AIActionType.EnvironmentalReview));
        }
    }

    private async Task AddDowntimeCandidatesAsync(List<CandidateDraft> candidates, AIDeviationEvent deviation, DateTime windowStart, DateTime windowEnd, CancellationToken ct)
    {
        if (!IsPerformanceMetric(deviation.MetricCode) && deviation.MetricCode != "DOWNTIME_MINUTES" && deviation.MetricCode != "DOWNTIME_EVENTS_COUNT") return;

        var events = await _db.OperatorEvents.AsNoTracking()
            .Where(x => x.RunId == deviation.RunId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd)
            .OrderByDescending(x => x.TsUtc)
            .Take(50)
            .Select(x => new { x.TsUtc, x.Type, x.ReasonCode, x.Comment })
            .ToListAsync(ct);

        var downtimeEvents = events
            .Where(x => ContainsAny(x.Type, "DOWN", "STOP", "DOWNTIME") || ContainsAny(x.ReasonCode, "DOWN", "STOP", "JAM", "MAINT", "PACK", "OVEN"))
            .ToList();

        var prompts = await _db.OperatorPrompts.AsNoTracking()
            .Where(x => x.RunId == deviation.RunId && x.TriggeredAtUtc >= windowStart && x.TriggeredAtUtc <= windowEnd)
            .OrderByDescending(x => x.TriggeredAtUtc)
            .Take(50)
            .Select(x => new { x.TriggeredAtUtc, x.Type, x.Status, x.ReasonCode, x.ResolutionCode, x.Comment })
            .ToListAsync(ct);

        var downtimePrompts = prompts
            .Where(x => ContainsAny(x.Type, "DOWN", "STOP", "DOWNTIME") || ContainsAny(x.ReasonCode, "DOWN", "STOP", "JAM", "MAINT", "PACK", "OVEN"))
            .ToList();

        if (downtimeEvents.Count == 0 && downtimePrompts.Count == 0) return;

        var reasonCounts = downtimeEvents
            .Select(x => string.IsNullOrWhiteSpace(x.ReasonCode) ? x.Type : x.ReasonCode!)
            .Concat(downtimePrompts.Select(x => string.IsNullOrWhiteSpace(x.ReasonCode) ? x.Type : x.ReasonCode!))
            .GroupBy(x => x)
            .OrderByDescending(g => g.Count())
            .Take(3)
            .Select(g => $"{g.Key}: {g.Count()} event(s)")
            .ToList();

        var evidence = new List<string>
        {
            $"Found {downtimeEvents.Count} operator downtime/stop event(s) and {downtimePrompts.Count} downtime prompt(s) in the evaluated window.",
            reasonCounts.Count > 0 ? $"Top reason signals: {string.Join("; ", reasonCounts)}." : "No reason code was available for some downtime signals.",
            "This candidate uses operator-entered stop/downtime records only; it does not access machine control."
        };

        candidates.Add(new CandidateDraft(
            AIRootCauseCategory.DowntimeArea,
            "DOWNTIME_OR_STOP_AREA_SIGNAL",
            "Downtime or stop reason may be contributing",
            evidence,
            deviation.MetricCode.StartsWith("DOWNTIME", StringComparison.OrdinalIgnoreCase) ? 0.86m : 0.68m,
            BaseConfidence(deviation, null, 0.68m),
            AIActionType.InspectOnly));
    }

    private async Task AddQualityDefectCandidatesAsync(List<CandidateDraft> candidates, AIDeviationEvent deviation, DateTime windowStart, DateTime windowEnd, CancellationToken ct)
    {
        if (!IsQualityMetric(deviation.MetricCode)) return;

        var defects = await _db.VisualDefectEvents.AsNoTracking()
            .Where(x => x.RunId == deviation.RunId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd && x.IsDefect)
            .OrderByDescending(x => x.TsUtc)
            .Take(200)
            .Select(x => new { x.DefectType, x.Confidence, x.ReviewStatus })
            .ToListAsync(ct);

        if (defects.Count == 0) return;

        var topDefects = defects
            .GroupBy(x => x.DefectType)
            .OrderByDescending(g => g.Count())
            .Take(3)
            .Select(g => $"{g.Key}: {g.Count()} event(s), avg confidence {Format(g.Average(x => x.Confidence))}")
            .ToList();

        var reviewedCount = defects.Count(x => !string.Equals(x.ReviewStatus, "UNREVIEWED", StringComparison.OrdinalIgnoreCase));
        var evidence = new List<string>
        {
            $"Found {defects.Count} vision defect event(s) in the evaluated window.",
            $"Top defect types: {string.Join("; ", topDefects)}.",
            $"Human-reviewed vision records in the window: {reviewedCount}.",
            "Vision defects explain the symptom and should be combined with process evidence before claiming a physical root cause."
        };

        candidates.Add(new CandidateDraft(
            AIRootCauseCategory.QualityDefect,
            "VISION_DEFECT_PATTERN",
            "Vision defect pattern is driving the quality deviation",
            evidence,
            0.76m,
            BaseConfidence(deviation, null, reviewedCount > 0 ? 0.72m : 0.62m),
            AIActionType.QualityHoldReview));
    }

    private async Task AddBatchTransitionCandidatesAsync(List<CandidateDraft> candidates, AIDeviationEvent deviation, DateTime windowStart, DateTime windowEnd, CancellationToken ct)
    {
        if (!IsQualityMetric(deviation.MetricCode) && !IsPerformanceMetric(deviation.MetricCode)) return;

        var batches = await _db.Batches.AsNoTracking()
            .Where(x => x.RunId == deviation.RunId
                && ((x.AddedToLineAtUtc != null && x.AddedToLineAtUtc >= windowStart && x.AddedToLineAtUtc <= windowEnd)
                    || (x.MixedAtUtc != null && x.MixedAtUtc >= windowStart && x.MixedAtUtc <= windowEnd)))
            .OrderByDescending(x => x.AddedToLineAtUtc ?? x.MixedAtUtc)
            .Take(5)
            .Select(x => new { x.Id, x.BatchNumber, x.MixedAtUtc, x.AddedToLineAtUtc, x.Status, x.Disposition, x.ProofingActualMinutes })
            .ToListAsync(ct);

        if (batches.Count == 0) return;

        var evidence = batches.Select(x =>
            $"Batch {x.BatchNumber} had mixed time {FormatDate(x.MixedAtUtc)}, added-to-line time {FormatDate(x.AddedToLineAtUtc)}, status {x.Status}, disposition {x.Disposition}, proofing actual {Format(x.ProofingActualMinutes)} min.")
            .ToList();
        evidence.Add("Batch link is based on existing run/batch timestamps. Treat this as inferred timing context, not proof of causality.");

        candidates.Add(new CandidateDraft(
            AIRootCauseCategory.BatchTransitionInferred,
            "BATCH_TRANSITION_TIMING_CONTEXT",
            "Issue may be related to a recent batch transition",
            evidence,
            0.48m,
            0.42m,
            AIActionType.InspectOnly));
    }

    private async Task AddMaintenanceContextCandidatesAsync(List<CandidateDraft> candidates, AIDeviationEvent deviation, DateTime windowStart, DateTime windowEnd, CancellationToken ct)
    {
        if (!IsPerformanceMetric(deviation.MetricCode) && deviation.MetricCode != "DOWNTIME_MINUTES" && deviation.MetricCode != "DOWNTIME_EVENTS_COUNT") return;

        var alerts = await _db.Alerts.AsNoTracking()
            .Where(x => x.RunId == deviation.RunId && x.TriggeredAtUtc >= windowStart.AddHours(-2) && x.TriggeredAtUtc <= windowEnd)
            .OrderByDescending(x => x.TriggeredAtUtc)
            .Take(20)
            .Select(x => new { x.Type, x.Title, x.Message, x.Severity, x.Status, x.TriggeredAtUtc })
            .ToListAsync(ct);

        var maintenanceLike = alerts
            .Where(x => ContainsAny(x.Type, "MAINT", "FAULT", "STOP", "DOWNTIME") || ContainsAny(x.Title, "maintenance", "fault", "stop", "downtime"))
            .ToList();

        if (maintenanceLike.Count == 0) return;

        var evidence = maintenanceLike.Take(5).Select(x =>
            $"Alert {x.Type}/{x.Title} at {FormatDate(x.TriggeredAtUtc)} with severity {x.Severity} and status {x.Status}: {x.Message}")
            .ToList();
        evidence.Add("No PLC fault-code data is assumed. This candidate uses existing alert/maintenance-like context only.");

        candidates.Add(new CandidateDraft(
            AIRootCauseCategory.Maintenance,
            "MAINTENANCE_OR_FAULT_CONTEXT",
            "Maintenance/fault context may be contributing",
            evidence,
            0.58m,
            0.48m,
            AIActionType.CheckMaintenance));
    }

    private static void AddMaterialLimitationCandidateIfNeeded(List<CandidateDraft> candidates, AIDeviationEvent deviation)
    {
        if (!IsQualityMetric(deviation.MetricCode) && !IsPackagingMetric(deviation.MetricCode)) return;

        var hasStrongProcessCandidate = candidates.Any(x => x.ContributionScore >= 0.70m && x.Category is AIRootCauseCategory.Proofer or AIRootCauseCategory.Oven or AIRootCauseCategory.Packaging or AIRootCauseCategory.QualityDefect);
        if (hasStrongProcessCandidate) return;

        candidates.Add(new CandidateDraft(
            AIRootCauseCategory.MaterialPossibleUnconfirmed,
            "MATERIAL_POSSIBLE_BUT_UNCONFIRMED",
            "Material-related issue is possible but not confirmable from available data",
            new List<string>
            {
                "The available data does not include material lot, flour lot, yeast lot, supplier, or material-change records.",
                "A material-related cause must remain unconfirmed until a human manually checks recent ingredient or packaging material changes.",
                "The AI must not claim that a material lot caused this issue."
            },
            0.30m,
            0.25m,
            AIActionType.MaterialCheckManual));
    }

    private static CandidateDraft MergeDuplicateDrafts(List<CandidateDraft> drafts)
    {
        var first = drafts[0];
        if (drafts.Count == 1) return first;

        return first with
        {
            Evidence = drafts.SelectMany(x => x.Evidence).Distinct().Take(12).ToList(),
            ContributionScore = Clamp01(drafts.Max(x => x.ContributionScore) + 0.05m),
            ConfidenceScore = Clamp01(drafts.Max(x => x.ConfidenceScore) + 0.03m)
        };
    }

    private static bool IsPerformanceMetric(string metricCode) => metricCode is
        "OEE_TOTAL" or "OEE_AVAILABILITY" or "OEE_PERFORMANCE" or "ACTUAL_PRODUCTS_PER_HOUR" or "AVERAGE_LINE_SPEED" or "AVERAGE_ENCODER_SPEED" or "SPEED_STABILITY_SCORE";

    private static bool IsQualityMetric(string metricCode) => metricCode is
        "OEE_QUALITY" or "DEFECT_RATE_PCT" or "REJECT_RATE_PCT"
        or "P1_LENGTH" or "P1_WIDTH" or "P1_HEIGHT"
        or "P2_LENGTH" or "P2_WIDTH" or "P2_HEIGHT"
        or "P3_LENGTH" or "P3_WIDTH" or "P3_HEIGHT"
        or "ESTIMATED_WEIGHT_G";

    private static bool IsPackagingMetric(string metricCode) => metricCode is
        "BOX_WEIGHT_G" or "PACKAGING_REJECT_RATE";

    private static bool IsP2GrowthOrDimensionalMetric(string metricCode) => metricCode is
        "P2_LENGTH" or "P2_WIDTH" or "P2_HEIGHT";

    private static bool IsVisOrPostBakeQualityMetric(string metricCode) => metricCode is
        "OEE_QUALITY" or "DEFECT_RATE_PCT" or "REJECT_RATE_PCT";

    private static bool IsEnvironmentMetric(string metricCode) => metricCode is
        "AMBIENT_TEMPERATURE" or "AMBIENT_HUMIDITY" or "DOUGH_TEMPERATURE" or "WATER_TEMPERATURE";

    private static bool ContainsAny(string? value, params string[] tokens)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        return tokens.Any(token => value.Contains(token, StringComparison.OrdinalIgnoreCase));
    }

    private static AIConfidenceLevel ToConfidenceLevel(decimal score)
    {
        score = Clamp01(score);
        return score >= 0.70m ? AIConfidenceLevel.High : score >= 0.40m ? AIConfidenceLevel.Medium : AIConfidenceLevel.Low;
    }

    private static decimal BaseConfidence(AIDeviationEvent deviation, AILiveWindowFeature? window, decimal baseScore)
    {
        var score = baseScore;
        score += Math.Clamp(deviation.ConfidenceScore, 0m, 1m) * 0.18m;
        if (window is not null) score += Math.Clamp(window.DataCompletenessScore, 0m, 1m) * 0.12m;
        if (deviation.Severity == AISeverity.Critical) score += 0.08m;
        if (deviation.Severity == AISeverity.Warning) score += 0.04m;
        return Clamp01(score);
    }

    private static decimal Clamp01(decimal value) => Math.Clamp(value, 0m, 1m);

    private static string Format(decimal? value) => value.HasValue ? value.Value.ToString("0.###") : "n/a";
    private static string Format(int? value) => value.HasValue ? value.Value.ToString() : "n/a";
    private static string FormatDate(DateTime? value) => value.HasValue ? value.Value.ToString("u") : "n/a";

    private static string FormatRange(RangeStatus status) => $"[{Format(status.Min)}, target {Format(status.Target)}, {Format(status.Max)}]";
}
