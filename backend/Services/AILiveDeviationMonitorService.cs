using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Step 5 service that compares AI live-window features against historical product benchmarks
/// and engineering/process limits. It creates deviation events only; root causes and recommendations
/// are intentionally deferred to later approved steps.
/// </summary>
public class AILiveDeviationMonitorService
{
    private const string SourceName = "ai-advisor-step5-deviation";
    private readonly AppDbContext _db;
    private readonly AILiveFeatureWindowService _liveWindows;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AILiveDeviationMonitorService> _logger;

    public AILiveDeviationMonitorService(
        AppDbContext db,
        AILiveFeatureWindowService liveWindows,
        IConfiguration configuration,
        ILogger<AILiveDeviationMonitorService> logger)
    {
        _db = db;
        _liveWindows = liveWindows;
        _configuration = configuration;
        _logger = logger;
    }

    public record DetectRequest(Guid? RunId, Guid? LiveWindowFeatureId, bool CreateWindowIfMissing = true, bool Force = false);

    public record DetectResult(
        Guid? RunId,
        Guid? LiveWindowFeatureId,
        int MetricsEvaluated,
        int DeviationsCreated,
        int DeviationsSuppressed,
        int DeviationsSkipped,
        DateTime GeneratedAtUtc,
        List<DeviationResultItem> Deviations,
        object DetectionPolicy);

    public record DeviationResultItem(
        Guid? DeviationEventId,
        string MetricCode,
        string Status,
        string Severity,
        decimal? ActualValue,
        decimal? ExpectedValue,
        decimal? DeviationPercent,
        string Direction,
        string Message,
        decimal? ConfidenceScore = null,
        string? ThresholdSource = null,
        string? DedupeKey = null,
        int? CooldownMinutes = null,
        DateTime? SuppressedUntilUtc = null);

    private sealed record MetricDefinition(string Code, string Label, Func<AILiveWindowFeature, decimal?> Selector, MetricBehavior Behavior);
    private enum MetricBehavior { HigherIsBetter, LowerIsBetter, NeutralTarget }
    private sealed record DetectionThresholds(decimal SoftDeviationPercent, decimal HardDeviationPercent, decimal MinDataCompleteness, int CooldownMinutes, string Source);

    private static readonly IReadOnlyList<MetricDefinition> MetricDefinitions = new List<MetricDefinition>
    {
        new("OEE_TOTAL", "OEE total", x => x.OeeTotal, MetricBehavior.HigherIsBetter),
        new("OEE_AVAILABILITY", "OEE availability", x => x.OeeAvailability, MetricBehavior.HigherIsBetter),
        new("OEE_PERFORMANCE", "OEE performance", x => x.OeePerformance, MetricBehavior.HigherIsBetter),
        new("OEE_QUALITY", "OEE quality", x => x.OeeQuality, MetricBehavior.HigherIsBetter),
        new("ACTUAL_PRODUCTS_PER_HOUR", "Products per hour", x => x.ProductsPerHour, MetricBehavior.HigherIsBetter),
        new("DEFECT_RATE_PCT", "Defect rate", x => x.DefectRatePct, MetricBehavior.LowerIsBetter),
        new("REJECT_RATE_PCT", "Reject rate", x => x.RejectRatePct, MetricBehavior.LowerIsBetter),
        new("DOWNTIME_MINUTES", "Downtime minutes", x => x.DowntimeMinutes, MetricBehavior.LowerIsBetter),
        new("DOWNTIME_EVENTS_COUNT", "Downtime events", x => x.DowntimeEventsCount, MetricBehavior.LowerIsBetter),
        new("AVERAGE_LINE_SPEED", "Average line speed", x => x.AverageLineSpeed, MetricBehavior.HigherIsBetter),
        new("AVERAGE_ENCODER_SPEED", "Average encoder speed", x => x.AverageEncoderSpeed, MetricBehavior.HigherIsBetter),
        new("SPEED_STABILITY_SCORE", "Speed stability score", x => x.SpeedStabilityScore, MetricBehavior.LowerIsBetter),
        new("P1_LENGTH", "P1 length", x => x.AverageP1Length, MetricBehavior.NeutralTarget),
        new("P1_WIDTH", "P1 width", x => x.AverageP1Width, MetricBehavior.NeutralTarget),
        new("P1_HEIGHT", "P1 height", x => x.AverageP1Height, MetricBehavior.NeutralTarget),
        new("P2_LENGTH", "P2 length", x => x.AverageP2Length, MetricBehavior.NeutralTarget),
        new("P2_WIDTH", "P2 width", x => x.AverageP2Width, MetricBehavior.NeutralTarget),
        new("P2_HEIGHT", "P2 height", x => x.AverageP2Height, MetricBehavior.NeutralTarget),
        new("P3_LENGTH", "P3 length", x => x.AverageP3Length, MetricBehavior.NeutralTarget),
        new("P3_WIDTH", "P3 width", x => x.AverageP3Width, MetricBehavior.NeutralTarget),
        new("P3_HEIGHT", "P3 height", x => x.AverageP3Height, MetricBehavior.NeutralTarget),
        new("ESTIMATED_WEIGHT_G", "Estimated product weight", x => x.AverageEstimatedWeightG, MetricBehavior.NeutralTarget),
        new("BOX_WEIGHT_G", "Box weight", x => x.AverageBoxWeightG, MetricBehavior.NeutralTarget),
        new("PACKAGING_REJECT_RATE", "Packaging reject rate", x => x.PackagingRejectRate, MetricBehavior.LowerIsBetter),
        new("PROOFER_TEMPERATURE", "Proofer temperature", x => x.AverageProoferTemperature, MetricBehavior.NeutralTarget),
        new("PROOFER_TIME", "Proofer time", x => x.AverageProoferTime, MetricBehavior.NeutralTarget),
        new("OVEN_ZONE_1_TEMP", "Oven zone 1", x => x.AverageOvenZone1Temperature, MetricBehavior.NeutralTarget),
        new("OVEN_ZONE_2_TEMP", "Oven zone 2", x => x.AverageOvenZone2Temperature, MetricBehavior.NeutralTarget),
        new("OVEN_ZONE_3_TEMP", "Oven zone 3", x => x.AverageOvenZone3Temperature, MetricBehavior.NeutralTarget),
        new("OVEN_ZONE_4_TEMP", "Oven zone 4", x => x.AverageOvenZone4Temperature, MetricBehavior.NeutralTarget),
        new("COOLER_TEMPERATURE", "Cooler temperature", x => x.AverageCoolerTemperature, MetricBehavior.NeutralTarget),
        new("FREEZER_TEMPERATURE", "Freezer temperature", x => x.AverageFreezerTemperature, MetricBehavior.NeutralTarget),
        new("AMBIENT_TEMPERATURE", "Ambient temperature", x => x.AverageAmbientTemperature, MetricBehavior.NeutralTarget),
        new("AMBIENT_HUMIDITY", "Ambient humidity", x => x.AverageAmbientHumidity, MetricBehavior.NeutralTarget),
        new("DOUGH_TEMPERATURE", "Dough temperature", x => x.AverageDoughTemperature, MetricBehavior.NeutralTarget),
        new("WATER_TEMPERATURE", "Water temperature", x => x.AverageWaterTemperature, MetricBehavior.NeutralTarget)
    };

    public async Task<DetectResult> DetectLatestAsync(DetectRequest request, CancellationToken ct)
    {
        AILiveWindowFeature? window = null;

        if (request.LiveWindowFeatureId is not null)
        {
            window = await _db.AILiveWindowFeatures.FirstOrDefaultAsync(x => x.Id == request.LiveWindowFeatureId.Value, ct);
        }

        if (window is null && request.CreateWindowIfMissing)
        {
            var created = await _liveWindows.CreateLatestWindowAsync(new AILiveFeatureWindowService.CreateWindowRequest(request.RunId, null, null, request.Force), ct);
            if (created.LiveWindowFeatureId is not null)
                window = await _db.AILiveWindowFeatures.FirstOrDefaultAsync(x => x.Id == created.LiveWindowFeatureId.Value, ct);
        }

        if (window is null)
        {
            return new DetectResult(request.RunId, null, 0, 0, 0, 1, DateTime.UtcNow, new()
            {
                new DeviationResultItem(null, "NO_LIVE_WINDOW", "skipped", AISeverity.Watch.ToString(), null, null, null, "NONE", "No live window was available for deviation detection.")
            }, GetDetectionPolicy());
        }

        var processLimits = await _db.ProductProcessLimits.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ProductId == window.ProductId, ct);
        var toleranceRows = await _db.ProductTolerances.AsNoTracking()
            .Where(x => x.ProductId == window.ProductId)
            .ToListAsync(ct);
        var tolerances = toleranceRows
            .GroupBy(x => x.Point)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAtUtc ?? x.CreatedAtUtc).First());

        var results = new List<DeviationResultItem>();
        var evaluated = 0;
        var createdCount = 0;
        var suppressed = 0;
        var skipped = 0;

        foreach (var metric in MetricDefinitions)
        {
            ct.ThrowIfCancellationRequested();
            var actual = metric.Selector(window);
            if (actual is null)
            {
                skipped++;
                continue;
            }

            evaluated++;
            var benchmark = await SelectBenchmarkAsync(window, metric.Code, ct);
            var limits = ResolveEngineeringLimits(metric.Code, processLimits, tolerances);
            var thresholds = ResolveThresholds(window.LineId, metric.Code);
            var decision = Evaluate(metric, actual.Value, benchmark, limits, window.DataCompletenessScore, thresholds);

            if (!decision.IsDeviation)
                continue;

            var dedupeKey = $"{window.RunId:N}:{window.ProductId:N}:{metric.Code}:{decision.Direction}";
            var cooldownMinutes = thresholds.CooldownMinutes;
            var cooldownFrom = DateTime.UtcNow.AddMinutes(-cooldownMinutes);
            var suppressedUntilUtc = DateTime.UtcNow.AddMinutes(cooldownMinutes);

            var recentOpen = await _db.AIDeviationEvents.AsNoTracking()
                .AnyAsync(x => x.DedupeKey == dedupeKey
                    && (x.Status == AIDeviationStatus.Open || x.Status == AIDeviationStatus.Acknowledged)
                    && x.DetectedAtUtc >= cooldownFrom, ct);

            if (recentOpen && !request.Force)
            {
                suppressed++;
                results.Add(new DeviationResultItem(null, metric.Code, "suppressed_cooldown", decision.Severity.ToString(), actual.Value, decision.ExpectedValue, decision.DeviationPercent, decision.Direction, decision.Reason, decision.ConfidenceScore, thresholds.Source, dedupeKey, cooldownMinutes, suppressedUntilUtc));
                continue;
            }

            var evidence = new
            {
                metric.Code,
                metric.Label,
                actualValue = actual.Value,
                expectedValue = decision.ExpectedValue,
                benchmark = benchmark is null ? null : new
                {
                    benchmark.Id,
                    benchmark.SampleCount,
                    confidenceLevel = benchmark.ConfidenceLevel.ToString(),
                    benchmark.Median,
                    benchmark.P10,
                    benchmark.P25,
                    benchmark.P75,
                    benchmark.P90,
                    benchmark.DataQualityScore
                },
                engineeringLimits = limits,
                detectionThresholds = new
                {
                    thresholds.SoftDeviationPercent,
                    thresholds.HardDeviationPercent,
                    thresholds.MinDataCompleteness,
                    thresholds.CooldownMinutes,
                    thresholds.Source,
                    dedupeKey,
                    cooldownRule = "Open or acknowledged deviations with the same run, product, metric, and direction are suppressed during the cooldown window unless force=true."
                },
                liveWindow = new
                {
                    window.Id,
                    window.WindowStartUtc,
                    window.WindowEndUtc,
                    window.DataCompletenessScore,
                    window.LineStatus,
                    window.LineId
                },
                decision.Direction,
                decision.Severity,
                decision.ConfidenceScore,
                decision.Reason,
                falsePositiveReview = "During pilot, rejected recommendations linked to this deviation can be tagged as false positive/noise to measure and tune detection thresholds.",
                note = "Deviation evidence only. Root-cause scoring and recommendations are added in later approved steps; deviations are hypotheses for review, not root-cause claims."
            };

            var deviation = new AIDeviationEvent
            {
                Id = Guid.NewGuid(),
                RunId = window.RunId,
                ProductId = window.ProductId,
                LiveWindowFeatureId = window.Id,
                ProductBenchmarkId = benchmark?.Id,
                MetricCode = metric.Code,
                ActualValue = actual.Value,
                ExpectedValue = decision.ExpectedValue,
                BenchmarkMedian = benchmark?.Median,
                BenchmarkP25 = benchmark?.P25,
                BenchmarkP75 = benchmark?.P75,
                DeviationValue = decision.DeviationValue,
                DeviationPercent = decision.DeviationPercent,
                Direction = decision.Direction,
                Severity = decision.Severity,
                Status = AIDeviationStatus.Open,
                ConfidenceScore = decision.ConfidenceScore,
                DetectionReason = decision.Reason,
                EvidenceJson = JsonSerializer.Serialize(evidence),
                DedupeKey = dedupeKey,
                ReliabilityStatus = decision.ConfidenceScore >= 0.60m ? "LiveDeviationEvidence" : "WeakLiveDeviationEvidence",
                RequiresMoreEvidence = decision.ConfidenceScore < 0.45m,
                HumanReviewRequired = true,
                BlocksActionableRecommendation = decision.ConfidenceScore < 0.45m,
                BenchmarkGateStatus = benchmark is null ? "engineering_limits_only" : benchmark.ConfidenceLevel.ToString(),
                DataQualityStatus = window.DataCompletenessScore >= thresholds.MinDataCompleteness ? "sufficient" : "insufficient",
                DecisionPolicyStatus = "advisory_only",
                DetectedAtUtc = DateTime.UtcNow,
                CreatedAtUtc = DateTime.UtcNow,
                Source = SourceName
            };

            _db.AIDeviationEvents.Add(deviation);
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (IsActiveDedupeUniqueViolation(ex))
            {
                _db.Entry(deviation).State = EntityState.Detached;
                suppressed++;
                results.Add(new DeviationResultItem(null, metric.Code, "suppressed_active_dedupe_unique_index", decision.Severity.ToString(), actual.Value, decision.ExpectedValue, decision.DeviationPercent, decision.Direction, "An active open/acknowledged deviation with the same dedupe key already exists. Database-level active dedupe blocked this duplicate.", decision.ConfidenceScore, thresholds.Source, dedupeKey, cooldownMinutes, suppressedUntilUtc));
                continue;
            }

            createdCount++;
            results.Add(new DeviationResultItem(deviation.Id, metric.Code, "created", deviation.Severity.ToString(), deviation.ActualValue, deviation.ExpectedValue, deviation.DeviationPercent, deviation.Direction, deviation.DetectionReason, deviation.ConfidenceScore, thresholds.Source, dedupeKey, cooldownMinutes, null));
        }

        return new DetectResult(window.RunId, window.Id, evaluated, createdCount, suppressed, skipped, DateTime.UtcNow, results, GetDetectionPolicy());
    }

    public async Task<object> GetSummaryAsync(CancellationToken ct)
    {
        var total = await _db.AIDeviationEvents.AsNoTracking().CountAsync(ct);
        var open = await _db.AIDeviationEvents.AsNoTracking().CountAsync(x => x.Status == AIDeviationStatus.Open, ct);
        var acknowledged = await _db.AIDeviationEvents.AsNoTracking().CountAsync(x => x.Status == AIDeviationStatus.Acknowledged, ct);
        var last24h = DateTime.UtcNow.AddHours(-24);
        var createdLast24h = await _db.AIDeviationEvents.AsNoTracking().CountAsync(x => x.DetectedAtUtc >= last24h, ct);

        var bySeverityRaw = await _db.AIDeviationEvents.AsNoTracking()
            .Where(x => x.Status == AIDeviationStatus.Open)
            .GroupBy(x => x.Severity)
            .Select(g => new { key = g.Key, count = g.Count() })
            .ToListAsync(ct);

        var bySeverity = bySeverityRaw
            .Select(x => new { severity = x.key.ToString(), x.count })
            .OrderBy(x => x.severity)
            .ToList();

        var latestOpenRaw = await _db.AIDeviationEvents.AsNoTracking()
            .Where(x => x.Status == AIDeviationStatus.Open)
            .OrderByDescending(x => x.DetectedAtUtc)
            .Take(25)
            .Select(x => new
            {
                x.Id,
                x.RunId,
                x.ProductId,
                x.MetricCode,
                x.Severity,
                x.Status,
                x.ActualValue,
                x.ExpectedValue,
                x.DeviationPercent,
                x.Direction,
                x.ConfidenceScore,
                x.DetectionReason,
                x.DetectedAtUtc
            })
            .ToListAsync(ct);

        var latestOpen = latestOpenRaw.Select(x => new
        {
            x.Id,
            x.RunId,
            x.ProductId,
            x.MetricCode,
            severity = x.Severity.ToString(),
            status = x.Status.ToString(),
            x.ActualValue,
            x.ExpectedValue,
            x.DeviationPercent,
            x.Direction,
            x.ConfidenceScore,
            x.DetectionReason,
            x.DetectedAtUtc
        }).ToList();

        var duplicateOpenGroups = await _db.AIDeviationEvents.AsNoTracking()
            .Where(x => x.Status == AIDeviationStatus.Open || x.Status == AIDeviationStatus.Acknowledged)
            .GroupBy(x => x.DedupeKey)
            .Where(g => g.Count() > 1)
            .CountAsync(ct);

        var linkedRecommendationReviews = await _db.AIRecommendations.AsNoTracking()
            .Where(x => x.DeviationEventId != null &&
                (x.Status == AIRecommendationStatus.Approved ||
                 x.Status == AIRecommendationStatus.Rejected ||
                 x.Status == AIRecommendationStatus.Implemented ||
                 x.Status == AIRecommendationStatus.Closed))
            .Select(x => new { x.Id, x.Status, x.RejectedReason })
            .ToListAsync(ct);

        var linkedRecommendationIds = linkedRecommendationReviews.Select(x => x.Id).ToList();
        var feedbackRows = await _db.AIRecommendationFeedback.AsNoTracking()
            .Where(x => linkedRecommendationIds.Contains(x.RecommendationId))
            .Select(x => new { x.RecommendationId, x.FeedbackType, x.RejectedReason, x.ManagerOperatorComment })
            .ToListAsync(ct);

        static bool LooksLikeFalsePositive(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            var text = value.ToLowerInvariant();
            return text.Contains("false positive") || text.Contains("false-positive") || text.Contains("noise") || text.Contains("not a deviation") || text.Contains("normal variation");
        }

        var falsePositiveRecommendationIds = new HashSet<Guid>(
            linkedRecommendationReviews
                .Where(x => x.Status == AIRecommendationStatus.Rejected && LooksLikeFalsePositive(x.RejectedReason))
                .Select(x => x.Id));

        foreach (var feedback in feedbackRows)
        {
            if (LooksLikeFalsePositive(feedback.FeedbackType) || LooksLikeFalsePositive(feedback.RejectedReason) || LooksLikeFalsePositive(feedback.ManagerOperatorComment))
                falsePositiveRecommendationIds.Add(feedback.RecommendationId);
        }

        var reviewedCount = linkedRecommendationReviews.Count;
        var falsePositiveCount = falsePositiveRecommendationIds.Count;
        decimal? falsePositiveRate = reviewedCount == 0 ? null : Math.Round(falsePositiveCount / (decimal)reviewedCount, 4);

        return new
        {
            totalDeviationEvents = total,
            openDeviationEvents = open,
            acknowledgedDeviationEvents = acknowledged,
            createdLast24h,
            duplicateOpenDedupeGroups = duplicateOpenGroups,
            pilotFalsePositiveReview = new
            {
                reviewedDeviationLinkedRecommendations = reviewedCount,
                falsePositiveTaggedRecommendations = falsePositiveCount,
                falsePositiveRate,
                measurementRule = "During pilot, reject or comment with 'false positive', 'noise', 'not a deviation', or 'normal variation' to measure deviation false-positive rate."
            },
            detectionPolicy = GetDetectionPolicy(),
            bySeverity,
            latestOpen,
            generatedAtUtc = DateTime.UtcNow
        };
    }

    private async Task<AIProductBenchmark?> SelectBenchmarkAsync(AILiveWindowFeature window, string metricCode, CancellationToken ct)
    {
        var candidates = await _db.AIProductBenchmarks.AsNoTracking()
            .Where(x => x.ProductId == window.ProductId && x.MetricCode == metricCode && x.ValidToUtc == null)
            .ToListAsync(ct);

        return candidates
            .OrderByDescending(x => x.RecipeId == window.RecipeId && x.LineId == window.LineId && x.ShiftCode == window.ShiftCode)
            .ThenByDescending(x => x.RecipeId == window.RecipeId && x.LineId == window.LineId && x.ShiftCode == null)
            .ThenByDescending(x => x.RecipeId == null && x.LineId == window.LineId && x.ShiftCode == null)
            .ThenByDescending(x => x.RecipeId == null && x.LineId == null && x.ShiftCode == null)
            .ThenByDescending(x => x.ConfidenceLevel)
            .ThenByDescending(x => x.SampleCount)
            .FirstOrDefault();
    }

    private sealed record EngineeringLimits(decimal? Min, decimal? Target, decimal? Max, string Source);

    private static EngineeringLimits ResolveEngineeringLimits(string metricCode, ProductProcessLimits? limits, IReadOnlyDictionary<PointCode, ProductTolerance> tolerances)
    {
        ProductTolerance? Tol(PointCode point) => tolerances.TryGetValue(point, out var t) ? t : null;

        static EngineeringLimits FromDim(ProductTolerance? tolerance, string dimension, string source)
        {
            if (tolerance is null) return new EngineeringLimits(null, null, null, "none");
            return dimension switch
            {
                "LENGTH" => new EngineeringLimits(tolerance.LengthMinMm, Midpoint(tolerance.LengthMinMm, tolerance.LengthMaxMm), tolerance.LengthMaxMm, source),
                "WIDTH" => new EngineeringLimits(tolerance.WidthMinMm, Midpoint(tolerance.WidthMinMm, tolerance.WidthMaxMm), tolerance.WidthMaxMm, source),
                "HEIGHT" => new EngineeringLimits(tolerance.HeightMinMm, Midpoint(tolerance.HeightMinMm, tolerance.HeightMaxMm), tolerance.HeightMaxMm, source),
                _ => new EngineeringLimits(null, null, null, "none")
            };
        }

        static decimal? Midpoint(decimal? min, decimal? max) => min.HasValue && max.HasValue ? Math.Round((min.Value + max.Value) / 2m, 4) : null;

        return metricCode switch
        {
            "ACTUAL_PRODUCTS_PER_HOUR" => new EngineeringLimits(limits?.ProductsPerHourMin, limits?.ProductsPerHourTarget, limits?.ProductsPerHourMax, "ProductProcessLimits"),
            "AVERAGE_LINE_SPEED" or "AVERAGE_ENCODER_SPEED" => new EngineeringLimits(limits?.LineSpeedMinMps, limits?.LineSpeedTargetMps, limits?.LineSpeedMaxMps, "ProductProcessLimits"),
            "PROOFER_TEMPERATURE" => new EngineeringLimits(limits?.ProoferTemperatureMinC, limits?.ProoferTemperatureTargetC, limits?.ProoferTemperatureMaxC, "ProductProcessLimits"),
            "PROOFER_TIME" => new EngineeringLimits(limits?.ProoferTimeMinMinutes, limits?.ProoferTimeTargetMinutes, limits?.ProoferTimeMaxMinutes, "ProductProcessLimits"),
            "OVEN_ZONE_1_TEMP" => new EngineeringLimits(limits?.OvenZone1TemperatureMinC, limits?.OvenZone1TemperatureTargetC, limits?.OvenZone1TemperatureMaxC, "ProductProcessLimits"),
            "OVEN_ZONE_2_TEMP" => new EngineeringLimits(limits?.OvenZone2TemperatureMinC, limits?.OvenZone2TemperatureTargetC, limits?.OvenZone2TemperatureMaxC, "ProductProcessLimits"),
            "OVEN_ZONE_3_TEMP" => new EngineeringLimits(limits?.OvenZone3TemperatureMinC, limits?.OvenZone3TemperatureTargetC, limits?.OvenZone3TemperatureMaxC, "ProductProcessLimits"),
            "OVEN_ZONE_4_TEMP" => new EngineeringLimits(limits?.OvenZone4TemperatureMinC, limits?.OvenZone4TemperatureTargetC, limits?.OvenZone4TemperatureMaxC, "ProductProcessLimits"),
            "COOLER_TEMPERATURE" => new EngineeringLimits(limits?.CoolerTemperatureMinC, limits?.CoolerTemperatureTargetC, limits?.CoolerTemperatureMaxC, "ProductProcessLimits"),
            "FREEZER_TEMPERATURE" => new EngineeringLimits(limits?.FreezerTemperatureMinC, limits?.FreezerTemperatureTargetC, limits?.FreezerTemperatureMaxC, "ProductProcessLimits"),
            "BOX_WEIGHT_G" => new EngineeringLimits(limits?.PackAverageWeightMinG, limits?.PackAverageWeightTargetG, limits?.PackAverageWeightMaxG, "ProductProcessLimits"),
            "ESTIMATED_WEIGHT_G" => new EngineeringLimits(Tol(PointCode.P3)?.WeightMinG, null, Tol(PointCode.P3)?.WeightMaxG, "ProductTolerance.P3.WeightContextOnly_NotP3Compliance"),
            "P1_LENGTH" => FromDim(Tol(PointCode.P1), "LENGTH", "ProductTolerance.P1"),
            "P1_WIDTH" => FromDim(Tol(PointCode.P1), "WIDTH", "ProductTolerance.P1"),
            "P1_HEIGHT" => FromDim(Tol(PointCode.P1), "HEIGHT", "ProductTolerance.P1"),
            "P2_LENGTH" => FromDim(Tol(PointCode.P2), "LENGTH", "ProductTolerance.P2"),
            "P2_WIDTH" => FromDim(Tol(PointCode.P2), "WIDTH", "ProductTolerance.P2"),
            "P2_HEIGHT" => FromDim(Tol(PointCode.P2), "HEIGHT", "ProductTolerance.P2"),
            "P3_LENGTH" => FromDim(Tol(PointCode.P3), "LENGTH", "ProductTolerance.P3"),
            "P3_WIDTH" => FromDim(Tol(PointCode.P3), "WIDTH", "ProductTolerance.P3"),
            "P3_HEIGHT" => FromDim(Tol(PointCode.P3), "HEIGHT", "ProductTolerance.P3"),
            _ => new EngineeringLimits(null, null, null, "none")
        };
    }

    private static bool IsActiveDedupeUniqueViolation(Exception ex)
    {
        var text = ex.ToString();
        return text.Contains("UX_AI_DeviationEvents_Active_Dedupe", StringComparison.OrdinalIgnoreCase)
            || text.Contains("23505", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record DeviationDecision(
        bool IsDeviation,
        string Direction,
        AISeverity Severity,
        decimal ConfidenceScore,
        decimal? ExpectedValue,
        decimal? DeviationValue,
        decimal? DeviationPercent,
        string Reason);

    private DeviationDecision Evaluate(MetricDefinition metric, decimal actual, AIProductBenchmark? benchmark, EngineeringLimits limits, decimal dataCompleteness, DetectionThresholds thresholds)
    {
        var softDeviation = thresholds.SoftDeviationPercent;
        var hardDeviation = thresholds.HardDeviationPercent;
        var minCompleteness = thresholds.MinDataCompleteness;

        if (dataCompleteness < minCompleteness)
        {
            return new DeviationDecision(false, "UNKNOWN", AISeverity.Watch, 0m, null, null, null,
                $"Skipped because live-window data completeness {dataCompleteness:P0} is below required {minCompleteness:P0}.");
        }

        var expected = limits.Target ?? benchmark?.Median ?? benchmark?.Mean;
        var lowerLimit = limits.Min ?? benchmark?.P25;
        var upperLimit = limits.Max ?? benchmark?.P75;
        var p10 = benchmark?.P10;
        var p90 = benchmark?.P90;

        bool isDeviation = false;
        string direction = "UNKNOWN";
        string reason = string.Empty;
        AISeverity severity = AISeverity.Watch;
        decimal? deviationValue = null;
        decimal? deviationPercent = null;

        if (metric.Behavior == MetricBehavior.HigherIsBetter)
        {
            var threshold = lowerLimit;
            if (threshold.HasValue && actual < threshold.Value)
            {
                isDeviation = true;
                direction = "LOW";
                var expectedForDelta = expected ?? threshold;
                deviationValue = actual - expectedForDelta;
                deviationPercent = PercentDifference(actual, expectedForDelta);
                severity = (p10.HasValue && actual < p10.Value) || Math.Abs(deviationPercent ?? 0m) >= hardDeviation ? AISeverity.Warning : AISeverity.Watch;
                reason = $"{metric.Label} is below the expected lower band.";
            }
        }
        else if (metric.Behavior == MetricBehavior.LowerIsBetter)
        {
            var threshold = upperLimit;
            var practicalThreshold = MinimumPracticalHighThreshold(metric.Code, benchmark);
            if (threshold.HasValue && actual > Math.Max(threshold.Value, practicalThreshold))
            {
                isDeviation = true;
                direction = "HIGH";
                var expectedForDelta = expected ?? threshold;
                deviationValue = actual - expectedForDelta;
                deviationPercent = PercentDifference(actual, expectedForDelta);
                severity = (p90.HasValue && actual > p90.Value) || Math.Abs(deviationPercent ?? 0m) >= hardDeviation ? AISeverity.Warning : AISeverity.Watch;
                reason = $"{metric.Label} is above the expected upper band.";
            }
        }
        else
        {
            if (lowerLimit.HasValue && actual < lowerLimit.Value)
            {
                isDeviation = true;
                direction = "LOW";
                var expectedForDelta = expected ?? lowerLimit;
                deviationValue = actual - expectedForDelta;
                deviationPercent = PercentDifference(actual, expectedForDelta);
                severity = Math.Abs(deviationPercent ?? 0m) >= hardDeviation ? AISeverity.Warning : AISeverity.Watch;
                reason = $"{metric.Label} is below the expected/process range.";
            }
            else if (upperLimit.HasValue && actual > upperLimit.Value)
            {
                isDeviation = true;
                direction = "HIGH";
                var expectedForDelta = expected ?? upperLimit;
                deviationValue = actual - expectedForDelta;
                deviationPercent = PercentDifference(actual, expectedForDelta);
                severity = Math.Abs(deviationPercent ?? 0m) >= hardDeviation ? AISeverity.Warning : AISeverity.Watch;
                reason = $"{metric.Label} is above the expected/process range.";
            }
        }

        if (!isDeviation && expected.HasValue && benchmark is not null)
        {
            var deltaPct = Math.Abs(PercentDifference(actual, expected.Value) ?? 0m);
            var isUnfavourableDirection = metric.Behavior switch
            {
                MetricBehavior.HigherIsBetter => actual < expected.Value,
                MetricBehavior.LowerIsBetter => actual > expected.Value,
                _ => true
            };

            if (isUnfavourableDirection && deltaPct >= softDeviation)
            {
                isDeviation = true;
                direction = actual > expected.Value ? "HIGH" : "LOW";
                deviationValue = actual - expected.Value;
                deviationPercent = PercentDifference(actual, expected.Value);
                severity = deltaPct >= hardDeviation ? AISeverity.Warning : AISeverity.Watch;
                reason = severity == AISeverity.Warning
                    ? $"{metric.Label} differs materially from the historical median."
                    : $"{metric.Label} differs from the historical median beyond the configured soft threshold.";
            }
        }

        if (!isDeviation)
        {
            return new DeviationDecision(false, "NORMAL", AISeverity.Info, 0m, expected, null, null, "Metric is within benchmark/process range.");
        }

        var confidence = CalculateConfidence(benchmark, dataCompleteness, deviationPercent, limits);
        if (severity == AISeverity.Warning && confidence >= 0.80m) severity = AISeverity.Critical;

        return new DeviationDecision(true, direction, severity, confidence, expected, deviationValue, deviationPercent, reason);
    }

    public object GetDetectionPolicy()
    {
        var defaults = ResolveThresholds(null, "__DEFAULT__");
        var metricOverrides = _configuration.GetSection("Advisor:DeviationDetection:MetricOverrides")
            .GetChildren()
            .Select(x => new
            {
                metricCode = x.Key,
                softDeviationPercent = x.GetValue<decimal?>("SoftDeviationPercent"),
                hardDeviationPercent = x.GetValue<decimal?>("HardDeviationPercent"),
                minDataCompleteness = x.GetValue<decimal?>("MinDataCompleteness"),
                cooldownMinutes = x.GetValue<int?>("CooldownMinutes")
            })
            .ToList();

        var lineOverrides = _configuration.GetSection("Advisor:DeviationDetection:LineOverrides")
            .GetChildren()
            .Select(x => new
            {
                lineId = x.Key,
                softDeviationPercent = x.GetValue<decimal?>("SoftDeviationPercent"),
                hardDeviationPercent = x.GetValue<decimal?>("HardDeviationPercent"),
                minDataCompleteness = x.GetValue<decimal?>("MinDataCompleteness"),
                cooldownMinutes = x.GetValue<int?>("CooldownMinutes")
            })
            .ToList();

        return new
        {
            defaultSoftDeviationPercent = defaults.SoftDeviationPercent,
            defaultHardDeviationPercent = defaults.HardDeviationPercent,
            defaultMinDataCompleteness = defaults.MinDataCompleteness,
            defaultCooldownMinutes = defaults.CooldownMinutes,
            thresholdPrecedence = "Advisor defaults < line override < metric override",
            dedupeKeyRule = "runId + productId + metricCode + direction",
            cooldownRule = "Open or acknowledged duplicate deviations are suppressed during the configured cooldown window unless force=true; a PostgreSQL partial unique index also prevents concurrent active duplicates.",
            requiredEvidenceFields = new[] { "actualValue", "expectedValue", "direction", "severity", "confidenceScore", "evidenceJson", "detectionThresholds" },
            falsePositiveMeasurementRule = "During pilot, rejected recommendations or feedback tagged as false positive/noise/not a deviation/normal variation are counted in deviation summary.",
            metricOverrides,
            lineOverrides
        };
    }

    private DetectionThresholds ResolveThresholds(string? lineId, string metricCode)
    {
        var soft = Math.Clamp(_configuration.GetValue<decimal?>("Advisor:DeviationDetection:DefaultSoftDeviationPercent") ?? _configuration.GetValue<decimal?>("Advisor:SoftDeviationPercent") ?? 5m, 1m, 50m);
        var hard = Math.Clamp(_configuration.GetValue<decimal?>("Advisor:DeviationDetection:DefaultHardDeviationPercent") ?? _configuration.GetValue<decimal?>("Advisor:HardDeviationPercent") ?? 10m, soft, 80m);
        var minCompleteness = Math.Clamp(_configuration.GetValue<decimal?>("Advisor:DeviationDetection:DefaultMinDataCompleteness") ?? _configuration.GetValue<decimal?>("Advisor:MinDataCompletenessForDeviation") ?? 0.40m, 0m, 1m);
        var cooldown = Math.Clamp(_configuration.GetValue<int?>("Advisor:DeviationDetection:DefaultCooldownMinutes") ?? _configuration.GetValue<int?>("Advisor:CooldownMinutes") ?? 30, 1, 240);
        var sources = new List<string> { "Advisor defaults" };

        void Apply(IConfigurationSection section, string source)
        {
            if (!section.Exists()) return;
            var sectionSoft = section.GetValue<decimal?>("SoftDeviationPercent");
            var sectionHard = section.GetValue<decimal?>("HardDeviationPercent");
            var sectionCompleteness = section.GetValue<decimal?>("MinDataCompleteness");
            var sectionCooldown = section.GetValue<int?>("CooldownMinutes");

            if (sectionSoft.HasValue) soft = Math.Clamp(sectionSoft.Value, 1m, 50m);
            if (sectionHard.HasValue) hard = Math.Clamp(sectionHard.Value, soft, 80m);
            if (sectionCompleteness.HasValue) minCompleteness = Math.Clamp(sectionCompleteness.Value, 0m, 1m);
            if (sectionCooldown.HasValue) cooldown = Math.Clamp(sectionCooldown.Value, 1, 240);
            sources.Add(source);
        }

        if (!string.IsNullOrWhiteSpace(lineId))
            Apply(_configuration.GetSection($"Advisor:DeviationDetection:LineOverrides:{lineId}"), $"line:{lineId}");

        if (!string.Equals(metricCode, "__DEFAULT__", StringComparison.OrdinalIgnoreCase))
            Apply(_configuration.GetSection($"Advisor:DeviationDetection:MetricOverrides:{metricCode}"), $"metric:{metricCode}");

        hard = Math.Clamp(hard, soft, 80m);
        return new DetectionThresholds(soft, hard, minCompleteness, cooldown, string.Join(" + ", sources));
    }

    private static decimal CalculateConfidence(AIProductBenchmark? benchmark, decimal dataCompleteness, decimal? deviationPercent, EngineeringLimits limits)
    {
        var score = 0.20m;
        score += Math.Clamp(dataCompleteness, 0m, 1m) * 0.30m;

        if (benchmark is not null)
        {
            score += benchmark.ConfidenceLevel switch
            {
                AIConfidenceLevel.High => 0.25m,
                AIConfidenceLevel.Medium => 0.15m,
                _ => 0.07m
            };
            score += Math.Min(benchmark.SampleCount, 100) / 100m * 0.10m;
        }

        if (limits.Min.HasValue || limits.Max.HasValue || limits.Target.HasValue)
            score += 0.15m;

        if (Math.Abs(deviationPercent ?? 0m) >= 10m) score += 0.10m;

        return Math.Round(Math.Clamp(score, 0m, 1m), 2);
    }

    private static decimal MinimumPracticalHighThreshold(string metricCode, AIProductBenchmark? benchmark)
    {
        return metricCode switch
        {
            "DEFECT_RATE_PCT" => benchmark?.Median == 0m ? 1.0m : 0m,
            "REJECT_RATE_PCT" => benchmark?.Median == 0m ? 1.0m : 0m,
            "PACKAGING_REJECT_RATE" => benchmark?.Median == 0m ? 1.0m : 0m,
            "DOWNTIME_MINUTES" => benchmark?.Median == 0m ? 1.0m : 0m,
            "DOWNTIME_EVENTS_COUNT" => benchmark?.Median == 0m ? 1.0m : 0m,
            _ => 0m
        };
    }

    private static decimal? PercentDifference(decimal actual, decimal? expected)
    {
        if (!expected.HasValue || expected.Value == 0m) return null;
        return Math.Round((actual - expected.Value) / Math.Abs(expected.Value) * 100m, 2);
    }
}
