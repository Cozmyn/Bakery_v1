using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

public sealed record AILearningCohortRequest(Guid? RunId = null, DateTime? P1StartUtc = null, bool Force = false, int MaxCohorts = 24);
public sealed record AIComparableHistoryRequest(Guid? CohortId = null, Guid? ProductId = null, int MaxResults = 200);
public sealed record AINumericRecommendationRequest(Guid? CohortId = null, bool Force = false);
public sealed record AIVerificationRequest(Guid RecommendationCandidateId, bool HumanApproved = false, string? Comment = null);

internal static class AIHistoricalLearningJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = false };
    public static string Json(object value) => JsonSerializer.Serialize(value, Options);
    public static decimal Round2(decimal value) => Math.Round(value, 2);
    public static decimal Round3(decimal value) => Math.Round(value, 3);
    public static decimal? Avg(IEnumerable<decimal> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : Math.Round(list.Average(), 3);
    }
    public static decimal? Pct(decimal part, decimal whole) => whole <= 0m ? null : Math.Round(part / whole * 100m, 2);
    public static DateTime SnapDownUtc(DateTime value, int snapMinutes)
    {
        var utc = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
        var ticks = TimeSpan.FromMinutes(Math.Max(1, snapMinutes)).Ticks;
        return new DateTime(utc.Ticks - (utc.Ticks % ticks), DateTimeKind.Utc);
    }
    public static decimal Clamp(decimal value, decimal min, decimal max) => Math.Min(max, Math.Max(min, value));
}

public sealed class AIEncoderTravelTimeEstimatorService
{
    private readonly AppDbContext _db;
    public AIEncoderTravelTimeEstimatorService(AppDbContext db) { _db = db; }

    public async Task<DateTime?> EstimateArrivalAsync(Guid runId, DateTime sourceTsUtc, decimal distanceMeters, decimal? fallbackSpeedMps, int? fallbackMinutes, CancellationToken ct)
    {
        if (distanceMeters <= 0m) return null;
        var source = sourceTsUtc.Kind == DateTimeKind.Utc ? sourceTsUtc : sourceTsUtc.ToUniversalTime();
        var rows = await _db.EncoderEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.TsUtc >= source.AddMinutes(-5) && x.TsUtc <= source.AddHours(4))
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);

        // Prefer the downstream/P3 encoder segment when present. Fallback to all encoder rows.
        var p3Rows = rows.Where(x => x.SegmentId == 4).ToList();
        if (p3Rows.Count == 0) p3Rows = rows.Where(x => x.SegmentId == 3).ToList();
        var selected = p3Rows.Count > 0 ? p3Rows : rows;
        if (selected.Count > 0)
        {
            var before = selected.LastOrDefault(x => x.TsUtc <= source);
            var after = selected.Where(x => x.TsUtc > source).OrderBy(x => x.TsUtc).ToList();
            var speed = EffectiveSpeed(before, fallbackSpeedMps);
            var currentTs = source;
            var traveled = 0m;
            foreach (var next in after)
            {
                var seconds = Math.Max(0m, (decimal)(next.TsUtc - currentTs).TotalSeconds);
                if (speed > 0m && seconds > 0m)
                {
                    var segmentDistance = speed * seconds;
                    if (traveled + segmentDistance >= distanceMeters)
                    {
                        var remaining = distanceMeters - traveled;
                        return currentTs.AddSeconds((double)(remaining / speed));
                    }
                    traveled += segmentDistance;
                }
                currentTs = next.TsUtc;
                speed = EffectiveSpeed(next, fallbackSpeedMps);
            }
            if (speed > 0m)
            {
                var remaining = Math.Max(0m, distanceMeters - traveled);
                return currentTs.AddSeconds((double)(remaining / speed));
            }
        }

        var fallback = fallbackSpeedMps.GetValueOrDefault(0m) > 0m
            ? source.AddSeconds((double)(distanceMeters / fallbackSpeedMps!.Value))
            : fallbackMinutes.HasValue && fallbackMinutes.Value > 0
                ? source.AddMinutes(fallbackMinutes.Value)
                : (DateTime?)null;
        return fallback;
    }

    private static decimal EffectiveSpeed(EncoderEvent? row, decimal? fallbackSpeedMps)
    {
        if (row is not null && !row.IsStopped && row.SpeedMps > 0.01m) return row.SpeedMps;
        return fallbackSpeedMps.GetValueOrDefault(0m) > 0.01m ? fallbackSpeedMps!.Value : 0m;
    }
}

public sealed class AICohortFeatureVectorService
{
    private const int CohortMinutes = 10;
    private readonly AppDbContext _db;
    private readonly AIEncoderTravelTimeEstimatorService _travel;
    private readonly ShiftResolverService _shiftResolver;

    public AICohortFeatureVectorService(AppDbContext db, AIEncoderTravelTimeEstimatorService travel, ShiftResolverService shiftResolver)
    {
        _db = db;
        _travel = travel;
        _shiftResolver = shiftResolver;
    }

    public async Task<object> AnalyzeLatest10MinuteCohortAsync(AILearningCohortRequest request, CancellationToken ct)
    {
        var run = await ResolveRunAsync(request.RunId, ct);
        if (run is null) return new { status = "no_run", advisoryOnly = true, message = "No active or recent run was found." };
        var latestP1 = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.Point == PointCode.P1)
            .OrderByDescending(x => x.TsUtc)
            .FirstOrDefaultAsync(ct);
        if (latestP1 is null) return new { status = "no_p1_data", advisoryOnly = true, runId = run.Id, message = "No P1 pieces exist; a P1-anchored 10-minute cohort cannot be created." };
        var start = request.P1StartUtc.HasValue
            ? AIHistoricalLearningJson.SnapDownUtc(request.P1StartUtc.Value, CohortMinutes)
            : AIHistoricalLearningJson.SnapDownUtc(latestP1.TsUtc, CohortMinutes);
        var result = await BuildForWindowAsync(run, start, start.AddMinutes(CohortMinutes), request.Force, ct);
        return new { status = result.Created ? "created" : "updated", advisoryOnly = true, cohort = result.Cohort, result.Messages };
    }

    public async Task<object> UpdateCompletedCohortsAsync(AILearningCohortRequest request, CancellationToken ct)
    {
        var runs = await ResolveRunsAsync(request.RunId, request.MaxCohorts, ct);
        var processed = 0;
        var created = 0;
        var updated = 0;
        var messages = new List<string>();
        foreach (var run in runs)
        {
            var bounds = await _db.MeasurementEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id && x.Point == PointCode.P1)
                .GroupBy(_ => 1)
                .Select(g => new { Min = g.Min(x => x.TsUtc), Max = g.Max(x => x.TsUtc) })
                .FirstOrDefaultAsync(ct);
            if (bounds is null) continue;
            var start = AIHistoricalLearningJson.SnapDownUtc(bounds.Min, CohortMinutes);
            var endLimit = AIHistoricalLearningJson.SnapDownUtc(bounds.Max, CohortMinutes).AddMinutes(CohortMinutes);
            for (var cursor = start; cursor < endLimit && processed < Math.Max(1, request.MaxCohorts); cursor = cursor.AddMinutes(CohortMinutes))
            {
                var result = await BuildForWindowAsync(run, cursor, cursor.AddMinutes(CohortMinutes), request.Force, ct);
                processed++;
                if (result.Created) created++; else updated++;
                messages.AddRange(result.Messages);
            }
        }
        return new { status = "ok", advisoryOnly = true, cohortMinutes = CohortMinutes, processed, created, updated, messages = messages.Take(20).ToList() };
    }

    public async Task<object> GetLatestAsync(CancellationToken ct)
    {
        var latest = await PreferredLearningCohortQuery(_db.AICohortFeatureVectors.AsNoTracking())
            .FirstOrDefaultAsync(ct);
        if (latest is null) return new { status = "empty", advisoryOnly = true, message = "No 10-minute historical-learning cohorts are stored yet." };
        var candidates = await _db.AINumericRecommendationCandidates.AsNoTracking()
            .Where(x => x.CohortId == latest.CohortId)
            .OrderByDescending(x => x.Confidence)
            .Take(5)
            .ToListAsync(ct);
        var candidateIds = candidates.Select(c => c.Id).ToList();
        var simulations = candidateIds.Count == 0
            ? new List<AIRecommendationSimulationResult>()
            : await _db.AIRecommendationSimulationResults.AsNoTracking()
                .Where(x => candidateIds.Contains(x.RecommendationCandidateId))
                .OrderByDescending(x => x.CreatedAtUtc)
                .Take(5)
                .ToListAsync(ct);
        return new { status = "ok", advisoryOnly = true, cohortMinutes = CohortMinutes, cohort = latest, candidates, simulations };
    }


    internal static IOrderedQueryable<AICohortFeatureVector> PreferredLearningCohortQuery(IQueryable<AICohortFeatureVector> query)
    {
        // In the isolated client demo package the seeder creates a response-ready,
        // advisory-only learning cohort with deterministic historical sensitivity
        // evidence. Prefer that row when the UI does not explicitly select a cohort,
        // so live simulator rows created later do not hide the demo evidence and
        // cause an avoidable "not enough historical sensitivity" message.
        // This does not bypass safety gates: HardSafetyBlock and model confidence
        // checks still run before any candidate is allowed.
        return query
            .OrderByDescending(x => x.Source == "demo-ai-learning-evidence"
                                    && x.RecommendationAllowed
                                    && x.ActionReadinessStatus == "EvidenceReadyForHumanReviewedNumericRecommendation")
            .ThenByDescending(x => x.RecommendationAllowed)
            .ThenByDescending(x => x.P1EndUtc);
    }

    private async Task<(AICohortFeatureVector Cohort, bool Created, List<string> Messages)> BuildForWindowAsync(Run run, DateTime start, DateTime end, bool force, CancellationToken ct)
    {
        var messages = new List<string>();
        var product = await _db.Products.AsNoTracking()
            .Include(x => x.ProcessLimits)
            .Include(x => x.Recipes)
            .FirstAsync(x => x.Id == run.ProductId, ct);
        var limits = product.ProcessLimits;
        var recipe = product.Recipes.FirstOrDefault(x => x.IsCurrent) ?? product.Recipes.OrderByDescending(x => x.Version).FirstOrDefault();
        var toleranceRows = await _db.ProductTolerances.AsNoTracking()
            .Where(x => x.ProductId == run.ProductId)
            .OrderByDescending(x => x.UpdatedAtUtc ?? x.CreatedAtUtc)
            .ToListAsync(ct);
        var tolerances = toleranceRows.GroupBy(x => x.Point).ToDictionary(g => g.Key, g => g.First());

        var p1 = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.Point == PointCode.P1 && x.TsUtc >= start && x.TsUtc < end)
            .OrderBy(x => x.PieceSeqIndex).ThenBy(x => x.TsUtc)
            .ToListAsync(ct);
        var validSeq = p1.Where(x => x.PieceSeqIndex > 0).Select(x => x.PieceSeqIndex).Distinct().OrderBy(x => x).ToList();
        var firstSeq = validSeq.Count > 0 ? validSeq.First() : (int?)null;
        var lastSeq = validSeq.Count > 0 ? validSeq.Last() : (int?)null;

        var p2 = firstSeq.HasValue && lastSeq.HasValue
            ? await _db.MeasurementEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id && x.Point == PointCode.P2 && x.PieceSeqIndex >= firstSeq.Value && x.PieceSeqIndex <= lastSeq.Value)
                .OrderBy(x => x.PieceSeqIndex).ThenBy(x => x.TsUtc)
                .ToListAsync(ct)
            : new List<MeasurementEvent>();
        var p2BySeq = p2.Where(x => x.PieceSeqIndex > 0).GroupBy(x => x.PieceSeqIndex).ToDictionary(g => g.Key, g => g.OrderBy(x => x.TsUtc).First());
        var p1BySeq = p1.Where(x => x.PieceSeqIndex > 0).GroupBy(x => x.PieceSeqIndex).ToDictionary(g => g.Key, g => g.OrderBy(x => x.TsUtc).First());
        var matched = p1BySeq.Keys.Where(p2BySeq.ContainsKey).OrderBy(x => x).ToList();

        var vis = firstSeq.HasValue && lastSeq.HasValue
            ? await _db.VisualDefectEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id && x.PieceSeqIndex >= firstSeq.Value && x.PieceSeqIndex <= lastSeq.Value)
                .OrderBy(x => x.TsUtc)
                .ToListAsync(ct)
            : new List<VisualDefectEvent>();
        var visFirst = vis.Count > 0 ? vis.Min(x => x.TsUtc) : (DateTime?)null;
        var visLast = vis.Count > 0 ? vis.Max(x => x.TsUtc) : (DateTime?)null;

        var distanceMeters = limits?.VisToP3DistanceMeters;
        var fallbackSpeed = limits?.LineSpeedTargetMps ?? product.TargetSpeedDefaultMps;
        var p3Start = visFirst.HasValue && distanceMeters.HasValue
            ? await _travel.EstimateArrivalAsync(run.Id, visFirst.Value, distanceMeters.Value, fallbackSpeed, product.VisToP3Minutes, ct)
            : null;
        var p3End = visLast.HasValue && distanceMeters.HasValue
            ? await _travel.EstimateArrivalAsync(run.Id, visLast.Value, distanceMeters.Value, fallbackSpeed, product.VisToP3Minutes, ct)
            : null;

        var p3 = p3Start.HasValue && p3End.HasValue
            ? await _db.MeasurementEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id && x.Point == PointCode.P3 && x.TsUtc >= p3Start.Value && x.TsUtc <= p3End.Value)
                .OrderBy(x => x.TsUtc)
                .ToListAsync(ct)
            : new List<MeasurementEvent>();
        var priorP3Count = p3Start.HasValue
            ? await _db.MeasurementEvents.AsNoTracking().CountAsync(x => x.RunId == run.Id && x.Point == PointCode.P3 && x.TsUtc < p3Start.Value, ct)
            : 0;

        // P3 is downstream of VIS/manual sorting. For a live or fresh P1-anchored
        // learning cohort, the P3 arrival window may not have elapsed yet. In that
        // state, missing P3 data is pending downstream evidence, not manual-sort loss.
        // Even after the computed window, zero observed P3 samples means the P3 signal
        // is unavailable/ambiguous; do not invent a 100% loss signal from absence.
        var nowUtc = DateTime.UtcNow;
        var p3WindowComputed = p3Start.HasValue && p3End.HasValue;
        var p3ArrivalPending = p3WindowComputed && p3End!.Value > nowUtc;
        var p3Observed = p3.Count > 0;
        var p3MetricsAvailable = p3Observed;
        var p3EvidenceStatus = !p3WindowComputed
            ? "P3WindowMissing"
            : p3ArrivalPending
                ? "P3ArrivalPending"
                : p3Observed
                    ? "P3Observed"
                    : "P3NotObservedYet";
        if (p3ArrivalPending)
            messages.Add("P3 downstream evidence is still pending for this P1 cohort; manual-sort and packaging metrics are not evaluated yet.");
        else if (p3WindowComputed && !p3Observed)
            messages.Add("No P3 samples have been observed for the computed downstream window; manual-sort and packaging metrics are unavailable, not interpreted as full loss.");

        var productsPerBox = limits?.PackProductsPerBoxTarget is decimal ppb && ppb > 0m ? (int)Math.Floor(ppb) : (int?)null;
        if (productsPerBox is null) messages.Add("ProductsPerBox is missing; packaging analysis is blocked.");
        var expectedFullBoxes = p3MetricsAvailable && productsPerBox.GetValueOrDefault() > 0 ? p3.Count / productsPerBox.Value : 0;
        var looseProducts = p3MetricsAvailable && productsPerBox.GetValueOrDefault() > 0 ? p3.Count % productsPerBox.Value : 0;
        var priorFullBoxOffset = p3MetricsAvailable && productsPerBox.GetValueOrDefault() > 0 ? priorP3Count / productsPerBox!.Value : 0;
        var weights = p3MetricsAvailable && expectedFullBoxes > 0
            ? await _db.PackagingWeightEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id)
                .OrderBy(x => x.TsUtc)
                .Skip(priorFullBoxOffset)
                .Take(expectedFullBoxes)
                .ToListAsync(ct)
            : new List<PackagingWeightEvent>();
        var selectedBoxCount = weights.Count;
        var underweight = p3MetricsAvailable && limits?.PackAverageWeightMinG is decimal minG ? weights.Count(x => x.WeightG < minG) : 0;
        var giveawayKg = p3MetricsAvailable && limits?.PackAverageWeightTargetG is decimal targetG
            ? AIHistoricalLearningJson.Round3(weights.Sum(x => Math.Max(0m, x.WeightG - targetG)) / 1000m)
            : (decimal?)null;
        var giveawayValue = giveawayKg.HasValue && product.ValuePerUnit.HasValue && product.NominalUnitWeightG_P3.HasValue && product.NominalUnitWeightG_P3.Value > 0m
            ? AIHistoricalLearningJson.Round2(giveawayKg.Value * 1000m / product.NominalUnitWeightG_P3.Value * product.ValuePerUnit.Value)
            : (decimal?)null;
        var underweightUnits = p3MetricsAvailable && productsPerBox.HasValue ? underweight * productsPerBox.Value : (decimal?)null;
        var underweightValue = underweightUnits.HasValue && product.ValuePerUnit.HasValue ? AIHistoricalLearningJson.Round2(underweightUnits.Value * product.ValuePerUnit.Value) : (decimal?)null;
        var knownPackagingLossValue = (giveawayValue ?? 0m) + (underweightValue ?? 0m);
        var maxWeightG = weights.Count > 0 ? weights.Max(x => x.WeightG) : (decimal?)null;
        var boxStdG = Std(weights.Select(x => x.WeightG).ToList());
        var underweightPct = AIHistoricalLearningJson.Pct(underweight, Math.Max(0, selectedBoxCount));
        var avgOverMinimumG = limits?.PackAverageWeightMinG is decimal minimumWeightG && weights.Count > 0
            ? AIHistoricalLearningJson.Round3(weights.Average(x => x.WeightG - minimumWeightG))
            : (decimal?)null;
        var totalOverMinimumKg = limits?.PackAverageWeightMinG is decimal minimumWeightG2
            ? AIHistoricalLearningJson.Round3(weights.Sum(x => Math.Max(0m, x.WeightG - minimumWeightG2)) / 1000m)
            : (decimal?)null;
        var historicalPphValues = await _db.AICohortFeatureVectors.AsNoTracking()
            .Where(x => x.ProductId == run.ProductId && x.LineId == run.LineId && x.P1EndUtc < start && x.DataQualityStatus == "Approved" && x.ProducedProductsPerHour.HasValue)
            .OrderByDescending(x => x.P1EndUtc)
            .Take(200)
            .Select(x => x.ProducedProductsPerHour!.Value)
            .ToListAsync(ct);
        var historicalPphBaseline = historicalPphValues.Count > 0 ? AIHistoricalLearningJson.Round3(historicalPphValues.Average()) : (decimal?)null;

        var p3OutOfSpec = p3MetricsAvailable && tolerances.TryGetValue(PointCode.P3, out var p3Tol)
            ? p3.Count(x => !Within(x.LengthMm, p3Tol.LengthMinMm, p3Tol.LengthMaxMm) || !Within(x.WidthMm, p3Tol.WidthMinMm, p3Tol.WidthMaxMm) || !Within(x.HeightMm, p3Tol.HeightMinMm, p3Tol.HeightMaxMm) || !Within(x.VolumeMm3, p3Tol.VolumeMinMm3, p3Tol.VolumeMaxMm3))
            : 0;

        var existing = await _db.AICohortFeatureVectors
            .FirstOrDefaultAsync(x => x.RunId == run.Id && x.P1StartUtc == start && x.P1EndUtc == end, ct);
        var created = existing is null;
        var cohort = existing ?? new AICohortFeatureVector { CohortId = Guid.NewGuid(), RunId = run.Id, ProductId = run.ProductId, P1StartUtc = start, P1EndUtc = end };
        if (!created)
        {
            await ClearChildFeaturesAsync(cohort.CohortId, ct);
        }

        cohort.ProductId = run.ProductId;
        cohort.RecipeId = recipe?.Id;
        cohort.LineId = run.LineId;
        cohort.ShiftCode = (await _shiftResolver.ResolveCurrentShiftAsync(start, ct)).ShiftCode;
        cohort.P1StartUtc = start;
        cohort.P1EndUtc = end;
        cohort.P1FirstSeq = firstSeq;
        cohort.P1LastSeq = lastSeq;
        cohort.P1Count = p1.Count;
        cohort.P2FirstSeq = p2.Count > 0 ? p2.Min(x => x.PieceSeqIndex) : null;
        cohort.P2LastSeq = p2.Count > 0 ? p2.Max(x => x.PieceSeqIndex) : null;
        cohort.P2Count = p2.Count;
        cohort.P1ToP2MatchedCount = matched.Count;
        cohort.VISFirstTsUtc = visFirst;
        cohort.VISLastTsUtc = visLast;
        cohort.VISCount = vis.Count;
        cohort.VISDefectCount = vis.Count(x => x.IsDefect);
        cohort.VISDefectRatePct = AIHistoricalLearningJson.Pct(cohort.VISDefectCount, Math.Max(0, vis.Count));
        cohort.P3StartTsComputedUtc = p3Start;
        cohort.P3EndTsComputedUtc = p3End;
        cohort.P3Count = p3.Count;
        cohort.ManualSortLossCount = p3MetricsAvailable ? Math.Max(0, cohort.VISCount - cohort.P3Count) : 0;
        cohort.ManualSortLossPct = p3MetricsAvailable ? AIHistoricalLearningJson.Pct(cohort.ManualSortLossCount, Math.Max(0, cohort.VISCount)) : null;
        cohort.ProductsPerBox = productsPerBox;
        cohort.ExpectedFullBoxCount = expectedFullBoxes;
        cohort.RemainingLooseProducts = looseProducts;
        cohort.PackagedProductEquivalent = p3MetricsAvailable && productsPerBox.HasValue ? expectedFullBoxes * productsPerBox.Value : null;
        cohort.SelectedBoxCount = selectedBoxCount;
        cohort.AverageBoxWeightG = AIHistoricalLearningJson.Avg(weights.Select(x => x.WeightG));
        cohort.MinimumBoxWeightG = weights.Count > 0 ? weights.Min(x => x.WeightG) : null;
        cohort.MaximumBoxWeightG = maxWeightG;
        cohort.BoxWeightStdDevG = boxStdG;
        cohort.UnderweightBoxCount = underweight;
        cohort.UnderweightBoxPct = underweightPct;
        cohort.AverageOverMinimumG = avgOverMinimumG;
        cohort.TotalOverMinimumKg = totalOverMinimumKg;
        cohort.UnderweightFullBoxLossUnits = underweightUnits;
        cohort.GiveawayKg = giveawayKg;
        cohort.GiveawayValue = giveawayValue;
        cohort.KnownPackagingLossValue = (giveawayValue.HasValue || underweightValue.HasValue) ? knownPackagingLossValue : null;
        cohort.PackagingValueCompleteness = !p3MetricsAvailable ? p3EvidenceStatus : selectedBoxCount == expectedFullBoxes && expectedFullBoxes > 0 ? "complete_expected_full_boxes" : expectedFullBoxes == 0 ? "no_full_boxes" : "partial_box_weights";
        cohort.ProducedProductsPerHour = p1.Count * 6m;
        cohort.P2ConfirmedProductsPerHour = p2.Count * 6m;
        cohort.VISProductsPerHour = vis.Count * 6m;
        cohort.P3ProductsPerHour = p3MetricsAvailable ? p3.Count * 6m : null;
        cohort.PackagedProductsPerHour = cohort.PackagedProductEquivalent.HasValue ? cohort.PackagedProductEquivalent.Value * 6m : null;
        cohort.ExpectedProductsPerHourFromMasterdata = limits?.ProductsPerHourTarget;
        cohort.ExpectedProductsPerHourFromHistoricalBaseline = historicalPphBaseline;
        cohort.ProductivityLossUnits = limits?.ProductsPerHourTarget is decimal targetPph ? Math.Max(0m, targetPph / 6m - p1.Count) : null;
        cohort.ProductivityLossPct = limits?.ProductsPerHourTarget is decimal targetPph2 && targetPph2 > 0 ? AIHistoricalLearningJson.Round2(Math.Max(0m, 1m - (p1.Count * 6m / targetPph2)) * 100m) : null;
        cohort.OeeAvailabilityLoss = null;
        cohort.OeePerformanceLoss = cohort.ProductivityLossPct;
        cohort.OeeQualityLoss = p1.Count > 0 ? AIHistoricalLearningJson.Round2((cohort.VISDefectCount + (p3MetricsAvailable ? cohort.ManualSortLossCount + p3OutOfSpec + underweightUnits.GetValueOrDefault() : 0m)) / p1.Count * 100m) : null;
        cohort.OeeTotal = ComputeOee(cohort.ProductivityLossPct, cohort.OeeQualityLoss);
        cohort.DiscardedDoughBatchVirtualProducts = await DiscardedVirtualProductsAsync(run, recipe, start, end, ct);
        cohort.P1AvgLength = AIHistoricalLearningJson.Avg(p1.Select(x => x.LengthMm));
        cohort.P1AvgWidth = AIHistoricalLearningJson.Avg(p1.Select(x => x.WidthMm));
        cohort.P1AvgHeight = AIHistoricalLearningJson.Avg(p1.Select(x => x.HeightMm));
        cohort.P1AvgVolume = AIHistoricalLearningJson.Avg(p1.Select(x => x.VolumeMm3));
        cohort.P2AvgLength = AIHistoricalLearningJson.Avg(p2.Select(x => x.LengthMm));
        cohort.P2AvgWidth = AIHistoricalLearningJson.Avg(p2.Select(x => x.WidthMm));
        cohort.P2AvgHeight = AIHistoricalLearningJson.Avg(p2.Select(x => x.HeightMm));
        cohort.P2AvgVolume = AIHistoricalLearningJson.Avg(p2.Select(x => x.VolumeMm3));
        cohort.P3AvgLength = AIHistoricalLearningJson.Avg(p3.Select(x => x.LengthMm));
        cohort.P3AvgWidth = AIHistoricalLearningJson.Avg(p3.Select(x => x.WidthMm));
        cohort.P3AvgHeight = AIHistoricalLearningJson.Avg(p3.Select(x => x.HeightMm));
        cohort.P3AvgVolume = AIHistoricalLearningJson.Avg(p3.Select(x => x.VolumeMm3));
        cohort.P1ToP2GrowthLength = Delta(cohort.P2AvgLength, cohort.P1AvgLength);
        cohort.P1ToP2GrowthWidth = Delta(cohort.P2AvgWidth, cohort.P1AvgWidth);
        cohort.P1ToP2GrowthHeight = Delta(cohort.P2AvgHeight, cohort.P1AvgHeight);
        cohort.P1ToP2GrowthVolume = Delta(cohort.P2AvgVolume, cohort.P1AvgVolume);
        cohort.P3OutOfSpecCount = p3OutOfSpec;
        cohort.P3OutOfSpecPct = p3MetricsAvailable ? AIHistoricalLearningJson.Pct(p3OutOfSpec, Math.Max(0, p3.Count)) : null;
        cohort.LineModelConfidence = ScoreLineModel(cohort, distanceMeters, weights.Count, expectedFullBoxes);
        cohort.DataCompletenessScore = ScoreCompleteness(cohort);
        cohort.DataQualityStatus = cohort.DataCompletenessScore >= 85m && cohort.LineModelConfidence >= 85m ? "Approved" : cohort.DataCompletenessScore >= 60m ? "Review" : "Incomplete";
        var priority = DeterminePriority(cohort, matched, p1, p2);
        cohort.DominantProblemCode = priority.Code;
        cohort.DominantProblemSummary = priority.Summary;
        cohort.DecisionPriorityJson = AIHistoricalLearningJson.Json(priority.Payload);
        cohort.RecommendationAllowed = priority.RecommendationAllowed && cohort.DataQualityStatus != "Incomplete";
        cohort.RecommendationBlockedReason = priority.BlockedReason;
        cohort.ActionReadinessStatus = cohort.RecommendationAllowed ? "EvidenceReadyForHumanReviewedNumericRecommendation" : "BlockedOrCollectMoreData";
        cohort.DecisionPolicyStatus = "AdvisoryOnlyHumanApprovalRequired";
        cohort.EvidenceJson = AIHistoricalLearningJson.Json(new
        {
            advisoryOnly = true,
            noMachineControl = true,
            lineModel = "P1-anchored 10-minute cohort; P2 strict one-to-one by product sequence; VIS count/flow aligned with shuffled order allowed; P3 computed from VIS timestamps plus encoder-speed travel; packaging derived from P3Count / ProductsPerBox.",
            p1SequenceRange = new { firstSeq, lastSeq, count = p1.Count },
            p2StrictMatching = new { matchedCount = matched.Count, p2Count = p2.Count },
            vis = new { firstTimestampUtc = visFirst, lastTimestampUtc = visLast, count = vis.Count, defects = cohort.VISDefectCount },
            p3 = new { p3StartComputedUtc = p3Start, p3EndComputedUtc = p3End, count = p3.Count, distanceMeters, encoderSpeedIntegrated = distanceMeters.HasValue && visFirst.HasValue, evidenceStatus = p3EvidenceStatus, metricsAvailable = p3MetricsAvailable },
            manualSorting = new { cohort.ManualSortLossCount, cohort.ManualSortLossPct, status = p3MetricsAvailable ? "Evaluated" : p3EvidenceStatus, interpretation = p3MetricsAvailable ? "VIS-to-P3 loss evaluated from observed downstream products." : "P3 has not been observed for this flow yet; do not interpret missing P3 as loss." },
            packaging = new { productsPerBox, expectedFullBoxes, looseProducts, selectedBoxCount, underweight, giveawayKg, status = p3MetricsAvailable ? cohort.PackagingValueCompleteness : p3EvidenceStatus },
            dimensions = new { cohort.P1ToP2GrowthLength, cohort.P1ToP2GrowthWidth, cohort.P1ToP2GrowthHeight, cohort.P1ToP2GrowthVolume, cohort.P3OutOfSpecCount, cohort.P3OutOfSpecPct },
            processTelemetry = "Stored in AI_MinuteProcessFeatureVectors and AI_ProcessStageFeatureVectors. Missing telemetry remains missing and is not invented."
        });

        cohort.Source = "ai-historical-learning";
        if (created) _db.AICohortFeatureVectors.Add(cohort);
        else
        {
            cohort.UpdatedAtUtc = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync(ct);

        await PersistProductMatchesAsync(cohort, p1BySeq, p2BySeq, matched, tolerances, ct);
        await PersistRowPositionFeaturesAsync(cohort, p1, p2, tolerances, ct);
        await PersistProcessFeatureVectorsAsync(cohort, run, product, limits, start, p3End ?? end, ct);
        await _db.SaveChangesAsync(ct);

        return (cohort, created, messages);
    }

    private async Task ClearChildFeaturesAsync(Guid cohortId, CancellationToken ct)
    {
        _db.AIProductP1P2Matches.RemoveRange(await _db.AIProductP1P2Matches.Where(x => x.CohortId == cohortId).ToListAsync(ct));
        _db.AIRowPositionFeatureVectors.RemoveRange(await _db.AIRowPositionFeatureVectors.Where(x => x.CohortId == cohortId).ToListAsync(ct));
        _db.AIMinuteProcessFeatureVectors.RemoveRange(await _db.AIMinuteProcessFeatureVectors.Where(x => x.CohortId == cohortId).ToListAsync(ct));
        _db.AIProcessStageFeatureVectors.RemoveRange(await _db.AIProcessStageFeatureVectors.Where(x => x.CohortId == cohortId).ToListAsync(ct));
        await _db.SaveChangesAsync(ct);
    }

    private async Task PersistProductMatchesAsync(AICohortFeatureVector cohort, Dictionary<int, MeasurementEvent> p1BySeq, Dictionary<int, MeasurementEvent> p2BySeq, IReadOnlyList<int> matched, Dictionary<PointCode, ProductTolerance> tolerances, CancellationToken ct)
    {
        var rows = new List<AIProductP1P2Match>();
        var target = tolerances.TryGetValue(PointCode.P2, out var tol) ? Midpoint(tol.LengthMinMm, tol.LengthMaxMm) : null;
        var deltas = matched.Select(seq => p2BySeq[seq].VolumeMm3 - p1BySeq[seq].VolumeMm3).ToList();
        var avgDelta = deltas.Count > 0 ? deltas.Average() : 0m;
        var stdDelta = Std(deltas);
        foreach (var seq in matched)
        {
            var p1 = p1BySeq[seq];
            var p2 = p2BySeq[seq];
            var deltaVolume = p2.VolumeMm3 - p1.VolumeMm3;
            rows.Add(new AIProductP1P2Match
            {
                CohortId = cohort.CohortId,
                ProductSeqInCohort = seq - (cohort.P1FirstSeq ?? seq) + 1,
                P1MeasurementId = p1.Id,
                P2MeasurementId = p2.Id,
                RowIndex = p1.RowIndex ?? p2.RowIndex,
                PosInRow = p1.PosInRow ?? p2.PosInRow,
                SideGroup = SideGroup(p1.PosInRow ?? p2.PosInRow),
                P1Length = p1.LengthMm,
                P1Width = p1.WidthMm,
                P1Height = p1.HeightMm,
                P1Volume = p1.VolumeMm3,
                P2Length = p2.LengthMm,
                P2Width = p2.WidthMm,
                P2Height = p2.HeightMm,
                P2Volume = p2.VolumeMm3,
                DeltaLength = p2.LengthMm - p1.LengthMm,
                DeltaWidth = p2.WidthMm - p1.WidthMm,
                DeltaHeight = p2.HeightMm - p1.HeightMm,
                DeltaVolume = deltaVolume,
                GrowthLengthPct = PctDelta(p2.LengthMm, p1.LengthMm),
                GrowthWidthPct = PctDelta(p2.WidthMm, p1.WidthMm),
                GrowthHeightPct = PctDelta(p2.HeightMm, p1.HeightMm),
                GrowthVolumePct = PctDelta(p2.VolumeMm3, p1.VolumeMm3),
                IsOutlier = stdDelta.HasValue && Math.Abs(deltaVolume - avgDelta) > stdDelta.Value * 2m,
                DeviationFromCohortAverage = deltaVolume - avgDelta,
                DeviationFromMasterdataTarget = target.HasValue ? p2.LengthMm - target.Value : null,
                Source = "ai-historical-learning"
            });
        }
        foreach (var g in rows.GroupBy(x => new { x.RowIndex, x.PosInRow }))
        {
            var rowAvg = g.Average(x => x.DeltaVolume);
            foreach (var item in g) item.DeviationFromRowAverage = item.DeltaVolume - rowAvg;
        }
        _db.AIProductP1P2Matches.AddRange(rows);
        await Task.CompletedTask;
    }

    private async Task PersistRowPositionFeaturesAsync(AICohortFeatureVector cohort, IReadOnlyList<MeasurementEvent> p1, IReadOnlyList<MeasurementEvent> p2, Dictionary<PointCode, ProductTolerance> tolerances, CancellationToken ct)
    {
        var features = new List<AIRowPositionFeatureVector>();
        AddRowFeatures(features, cohort.CohortId, "P1", p1, tolerances.TryGetValue(PointCode.P1, out var t1) ? t1 : null);
        AddRowFeatures(features, cohort.CohortId, "P2", p2, tolerances.TryGetValue(PointCode.P2, out var t2) ? t2 : null);
        _db.AIRowPositionFeatureVectors.AddRange(features);
        await Task.CompletedTask;
    }

    private static void AddRowFeatures(List<AIRowPositionFeatureVector> output, Guid cohortId, string pointCode, IReadOnlyList<MeasurementEvent> source, ProductTolerance? tolerance)
    {
        var cohortAvgLength = source.Count > 0 ? source.Average(x => x.LengthMm) : (decimal?)null;
        var cohortAvgWidth = source.Count > 0 ? source.Average(x => x.WidthMm) : (decimal?)null;
        var cohortAvgHeight = source.Count > 0 ? source.Average(x => x.HeightMm) : (decimal?)null;
        var cohortAvgVolume = source.Count > 0 ? source.Average(x => x.VolumeMm3) : (decimal?)null;
        foreach (var g in source.GroupBy(x => new { x.RowIndex, x.PosInRow }).OrderBy(x => x.Key.RowIndex).ThenBy(x => x.Key.PosInRow))
        {
            var list = g.ToList();
            var lengths = list.Select(x => x.LengthMm).ToList();
            var widths = list.Select(x => x.WidthMm).ToList();
            var heights = list.Select(x => x.HeightMm).ToList();
            var volumes = list.Select(x => x.VolumeMm3).ToList();
            var avgL = lengths.Average();
            var avgW = widths.Average();
            var avgH = heights.Average();
            var avgV = volumes.Average();
            output.Add(new AIRowPositionFeatureVector
            {
                CohortId = cohortId,
                PointCode = pointCode,
                RowIndex = g.Key.RowIndex,
                PosInRow = g.Key.PosInRow,
                SideGroup = SideGroup(g.Key.PosInRow),
                SampleCount = list.Count,
                AvgLength = Math.Round(avgL, 3),
                AvgWidth = Math.Round(avgW, 3),
                AvgHeight = Math.Round(avgH, 3),
                AvgVolume = Math.Round(avgV, 3),
                StdLength = Std(lengths),
                StdWidth = Std(widths),
                StdHeight = Std(heights),
                StdVolume = Std(volumes),
                CvLength = Cv(lengths),
                CvWidth = Cv(widths),
                CvHeight = Cv(heights),
                CvVolume = Cv(volumes),
                DeltaFromTargetLength = Midpoint(tolerance?.LengthMinMm, tolerance?.LengthMaxMm) is decimal tl ? avgL - tl : null,
                DeltaFromTargetWidth = Midpoint(tolerance?.WidthMinMm, tolerance?.WidthMaxMm) is decimal tw ? avgW - tw : null,
                DeltaFromTargetHeight = Midpoint(tolerance?.HeightMinMm, tolerance?.HeightMaxMm) is decimal th ? avgH - th : null,
                DeltaFromTargetVolume = Midpoint(tolerance?.VolumeMinMm3, tolerance?.VolumeMaxMm3) is decimal tv ? avgV - tv : null,
                DeltaFromCohortAvgLength = cohortAvgLength.HasValue ? avgL - cohortAvgLength.Value : null,
                DeltaFromCohortAvgWidth = cohortAvgWidth.HasValue ? avgW - cohortAvgWidth.Value : null,
                DeltaFromCohortAvgHeight = cohortAvgHeight.HasValue ? avgH - cohortAvgHeight.Value : null,
                DeltaFromCohortAvgVolume = cohortAvgVolume.HasValue ? avgV - cohortAvgVolume.Value : null,
                StabilityScore = 100m - Math.Min(100m, Math.Abs(Cv(volumes) ?? 0m)),
                Source = "ai-historical-learning"
            });
        }
    }

    private async Task PersistProcessFeatureVectorsAsync(AICohortFeatureVector cohort, Run run, Product product, ProductProcessLimits? limits, DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        var end = toUtc > fromUtc ? toUtc : fromUtc.AddMinutes(CohortMinutes);
        var telemetry = await _db.LineTelemetryEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= fromUtc && x.TsUtc <= end)
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);
        var encoders = await _db.EncoderEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= fromUtc && x.TsUtc <= end)
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);
        var dough = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && (x.Point == PointCode.P1 || x.Point == PointCode.P2) && x.TsUtc >= fromUtc && x.TsUtc <= end && x.DoughTemperatureC.HasValue)
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);

        var specs = ProcessMetricSpecs(limits).ToList();
        var minuteRows = new List<AIMinuteProcessFeatureVector>();
        for (var minute = AIHistoricalLearningJson.SnapDownUtc(fromUtc, 1); minute <= end; minute = minute.AddMinutes(1))
        {
            var next = minute.AddMinutes(1);
            var minuteTelemetry = telemetry.Where(x => x.TsUtc >= minute && x.TsUtc < next).ToList();
            var minuteEncoders = encoders.Where(x => x.TsUtc >= minute && x.TsUtc < next).ToList();
            var minuteDough = dough.Where(x => x.TsUtc >= minute && x.TsUtc < next).ToList();
            foreach (var spec in specs)
            {
                var values = spec.MetricCode switch
                {
                    "ENCODER_SPEED_MPS" => minuteEncoders.Where(x => !x.IsStopped && x.SpeedMps > 0m).Select(x => x.SpeedMps).ToList(),
                    "DOUGH_TEMPERATURE_C" => minuteDough.Select(x => x.DoughTemperatureC!.Value).ToList(),
                    _ => minuteTelemetry.Select(spec.ValueSelector).Where(x => x.HasValue).Select(x => x!.Value).ToList()
                };
                var source = minuteTelemetry.Select(x => x.SourceDeviceId).FirstOrDefault() ?? (values.Count > 0 ? spec.DefaultSource : null);
                minuteRows.Add(new AIMinuteProcessFeatureVector
                {
                    CohortId = cohort.CohortId,
                    RunId = run.Id,
                    ProductId = product.Id,
                    StageCode = spec.StageCode,
                    MetricCode = spec.MetricCode,
                    MinuteUtc = minute,
                    AvgValue = values.Count > 0 ? Math.Round(values.Average(), 3) : null,
                    MinValue = values.Count > 0 ? values.Min() : null,
                    MaxValue = values.Count > 0 ? values.Max() : null,
                    TargetValue = spec.Target,
                    LowerLimit = spec.Lower,
                    UpperLimit = spec.Upper,
                    OutOfRangeFlag = values.Count > 0 && ((spec.Lower.HasValue && values.Average() < spec.Lower.Value) || (spec.Upper.HasValue && values.Average() > spec.Upper.Value)),
                    SevereOutOfRangeFlag = values.Count > 0 && Severe(values.Average(), spec.Lower, spec.Upper),
                    SourceDevice = source,
                    SampleCount = values.Count,
                    MissingDataFlag = values.Count == 0,
                    Source = "ai-historical-learning"
                });
            }
        }
        _db.AIMinuteProcessFeatureVectors.AddRange(minuteRows);
        var stageRows = minuteRows.GroupBy(x => new { x.StageCode, x.MetricCode }).Select(g => StageFeature(cohort.CohortId, g.Key.StageCode, g.Key.MetricCode, g.ToList())).ToList();
        _db.AIProcessStageFeatureVectors.AddRange(stageRows);
    }

    private static AIProcessStageFeatureVector StageFeature(Guid cohortId, string stage, string metric, IReadOnlyList<AIMinuteProcessFeatureVector> rows)
    {
        var values = rows.Where(x => x.AvgValue.HasValue).Select(x => x.AvgValue!.Value).ToList();
        decimal? step = null;
        DateTime? stepAt = null;
        for (var i = 1; i < rows.Count; i++)
        {
            if (!rows[i - 1].AvgValue.HasValue || !rows[i].AvgValue.HasValue) continue;
            var diff = Math.Abs(rows[i].AvgValue!.Value - rows[i - 1].AvgValue!.Value);
            if (!step.HasValue || diff > step.Value) { step = diff; stepAt = rows[i].MinuteUtc; }
        }
        var sample = rows.FirstOrDefault();
        return new AIProcessStageFeatureVector
        {
            CohortId = cohortId,
            StageCode = stage,
            MetricCode = metric,
            MinuteCount = rows.Count,
            AvgValue = values.Count > 0 ? Math.Round(values.Average(), 3) : null,
            MinValue = values.Count > 0 ? values.Min() : null,
            MaxValue = values.Count > 0 ? values.Max() : null,
            TargetValue = sample?.TargetValue,
            LowerLimit = sample?.LowerLimit,
            UpperLimit = sample?.UpperLimit,
            OutOfRangeMinutePct = AIHistoricalLearningJson.Pct(rows.Count(x => x.OutOfRangeFlag), rows.Count),
            SevereOutOfRangeMinutePct = AIHistoricalLearningJson.Pct(rows.Count(x => x.SevereOutOfRangeFlag), rows.Count),
            StepChangeMagnitude = step,
            StepChangeAtUtc = stepAt,
            MissingMinuteCount = rows.Count(x => x.MissingDataFlag),
            DataQualityStatus = rows.All(x => x.MissingDataFlag) ? "Missing" : rows.Any(x => x.OutOfRangeFlag) ? "OutOfRangeEvidence" : "Observed",
            EvidenceJson = AIHistoricalLearningJson.Json(new { stage, metric, noCausalityClaimed = true, wording = "Process telemetry is root-cause context only when observed values are real, out of expected range, and align with downstream changes." }),
            Source = "ai-historical-learning"
        };
    }

    private sealed record MetricSpec(string StageCode, string MetricCode, Func<LineTelemetryEvent, decimal?> ValueSelector, decimal? Target, decimal? Lower, decimal? Upper, string DefaultSource);

    private static IEnumerable<MetricSpec> ProcessMetricSpecs(ProductProcessLimits? limits)
    {
        yield return new("PROOFER", "PROOFER_TEMPERATURE_C", x => x.ProoferTemperatureC, limits?.ProoferTemperatureTargetC, limits?.ProoferTemperatureMinC, limits?.ProoferTemperatureMaxC, "proofer");
        yield return new("PROOFER", "PROOFER_HUMIDITY_PCT", _ => null, null, null, null, "proofer");
        yield return new("PROOFER", "PROOFING_TIME_MIN", x => x.ProoferTimeMinutes, limits?.ProoferTimeTargetMinutes, limits?.ProoferTimeMinMinutes, limits?.ProoferTimeMaxMinutes, "proofer");
        yield return new("PROOFER", "DOUGH_TEMPERATURE_C", _ => null, null, 0m, 60m, "measurement");
        yield return new("LINE", "LINE_SPEED_MPS", x => x.LineSpeedMps, limits?.LineSpeedTargetMps, limits?.LineSpeedMinMps, limits?.LineSpeedMaxMps, "line");
        yield return new("LINE", "PRODUCTS_PER_HOUR", x => x.ProductsPerHour, limits?.ProductsPerHourTarget, limits?.ProductsPerHourMin, limits?.ProductsPerHourMax, "line");
        yield return new("LINE", "ENCODER_SPEED_MPS", _ => null, limits?.LineSpeedTargetMps, limits?.LineSpeedMinMps, limits?.LineSpeedMaxMps, "encoder");
        yield return new("OVEN", "OVEN_ZONE_1_TEMPERATURE_C", x => x.OvenZone1TemperatureC, limits?.OvenZone1TemperatureTargetC, limits?.OvenZone1TemperatureMinC, limits?.OvenZone1TemperatureMaxC, "oven");
        yield return new("OVEN", "OVEN_ZONE_2_TEMPERATURE_C", x => x.OvenZone2TemperatureC, limits?.OvenZone2TemperatureTargetC, limits?.OvenZone2TemperatureMinC, limits?.OvenZone2TemperatureMaxC, "oven");
        yield return new("OVEN", "OVEN_ZONE_3_TEMPERATURE_C", x => x.OvenZone3TemperatureC, limits?.OvenZone3TemperatureTargetC, limits?.OvenZone3TemperatureMinC, limits?.OvenZone3TemperatureMaxC, "oven");
        yield return new("OVEN", "OVEN_ZONE_4_TEMPERATURE_C", x => x.OvenZone4TemperatureC, limits?.OvenZone4TemperatureTargetC, limits?.OvenZone4TemperatureMinC, limits?.OvenZone4TemperatureMaxC, "oven");
        yield return new("COOLER_FREEZER", "COOLER_TEMPERATURE_C", x => x.CoolerTemperatureC, limits?.CoolerTemperatureTargetC, limits?.CoolerTemperatureMinC, limits?.CoolerTemperatureMaxC, "cooler");
        yield return new("COOLER_FREEZER", "FREEZER_TEMPERATURE_C", x => x.FreezerTemperatureC, limits?.FreezerTemperatureTargetC, limits?.FreezerTemperatureMinC, limits?.FreezerTemperatureMaxC, "freezer");
        yield return new("ENVIRONMENT", "AMBIENT_TEMPERATURE_C", x => x.AmbientTemperatureC, null, -10m, 60m, "ambient");
        yield return new("ENVIRONMENT", "AMBIENT_HUMIDITY_PCT", x => x.AmbientHumidityPct, null, 0m, 100m, "ambient");
    }

    private async Task<Run?> ResolveRunAsync(Guid? runId, CancellationToken ct)
    {
        if (runId.HasValue) return await _db.Runs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == runId.Value, ct);
        return await _db.Runs.AsNoTracking().OrderByDescending(x => x.StartUtc).FirstOrDefaultAsync(ct);
    }

    private async Task<List<Run>> ResolveRunsAsync(Guid? runId, int max, CancellationToken ct)
    {
        if (runId.HasValue)
        {
            var run = await _db.Runs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == runId.Value, ct);
            return run is null ? new List<Run>() : new List<Run> { run };
        }
        return await _db.Runs.AsNoTracking().OrderByDescending(x => x.StartUtc).Take(Math.Max(1, max)).ToListAsync(ct);
    }

    private static decimal? ComputeOee(decimal? productivityLossPct, decimal? qualityLossPct)
    {
        var performance = 100m - Math.Min(100m, Math.Max(0m, productivityLossPct ?? 0m));
        var quality = 100m - Math.Min(100m, Math.Max(0m, qualityLossPct ?? 0m));
        return Math.Round(performance * quality / 100m, 2);
    }

    private static (string Code, string Summary, bool RecommendationAllowed, string? BlockedReason, object Payload) DeterminePriority(AICohortFeatureVector c, IReadOnlyList<int> matched, IReadOnlyList<MeasurementEvent> p1, IReadOnlyList<MeasurementEvent> p2)
    {
        var p1p2Imbalance = RowLaneImbalancePct(p1, p2);
        var items = new List<object>();
        void Add(string code, int rank, string title, decimal value, string action, bool blocksPackaging)
        {
            items.Add(new { code, rank, title, value = Math.Round(value, 3), action, blocksPackagingOptimization = blocksPackaging });
        }
        if (c.UnderweightBoxCount > 0) Add("UNDERWEIGHT_BOX_RISK", 1, "Underweight boxes / legal metrology risk", c.UnderweightBoxCount, "Do not optimize giveaway. Investigate underweight boxes and packaging safety first.", true);
        if (c.ProductivityLossPct.GetValueOrDefault() >= 10m) Add("SEVERE_PRODUCTIVITY_LOSS", 2, "Severe productivity loss", c.ProductivityLossPct!.Value, "Review line-speed/stoppage context against mature comparable cohorts. Do not infer P3 or packaging loss while downstream data is pending.", false);
        if (c.P3OutOfSpecPct.GetValueOrDefault() > 0m) Add("P3_DIMENSIONAL_NONCOMPLIANCE", 3, "P3 dimensions outside masterdata", c.P3OutOfSpecPct!.Value, "Use observed P3 length/width/height/volume compliance before any packaging optimization.", true);
        if (p1p2Imbalance >= 5m) Add("P1_P2_ROW_LANE_IMBALANCE", 4, "P1/P2 row-lane dimensional imbalance", p1p2Imbalance, "Correct observed row/position dimensional uniformity before treating downstream giveaway as a packaging target problem.", true);
        if (c.ManualSortLossPct.HasValue && c.ManualSortLossPct.Value >= 5m) Add("HIGH_MANUAL_SORT_LOSS", 5, "High VIS to P3 manual sort loss", c.ManualSortLossPct.Value, "Investigate observed VIS defects and sorting loss before packaging target changes.", true);
        if (c.VISDefectRatePct.GetValueOrDefault() >= 3m) Add("HIGH_VIS_DEFECTS", 6, "High VIS/VIES defect rate", c.VISDefectRatePct!.Value, "Use oven/process quality context for observed VIS defects; do not infer P3 or packaging loss before downstream data arrives.", true);
        if (c.GiveawayKg.GetValueOrDefault() > 0m) Add("PACKAGING_GIVEAWAY", 7, "Packaging giveaway", c.GiveawayKg!.Value, "Optimize giveaway only after underweight, observed P3 compliance, observed P1/P2 uniformity, VIS defects, and observed manual sort loss are controlled.", false);
        if (items.Count == 0) Add("STABLE_OR_COLLECT_MORE_DATA", 99, "No dominant loss detected", 0m, "Continue monitoring and collect mature comparable cohorts.", false);
        var dominant = items.Select(x => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(x))!).OrderBy(x => x["rank"].GetInt32()).First();
        var code = dominant["code"].GetString() ?? "UNKNOWN";
        var title = dominant["title"].GetString() ?? code;
        var blocksPackaging = dominant.TryGetValue("blocksPackagingOptimization", out var b) && b.GetBoolean();
        return (code, title, code != "STABLE_OR_COLLECT_MORE_DATA", BlockingReasonForPriority(code, blocksPackaging), new { dominant = new { code, title }, priorityOrder = items, p1p2RowLaneImbalancePct = p1p2Imbalance, advisoryOnly = true });
    }


    private static string? BlockingReasonForPriority(string code, bool blocksPackaging)
    {
        if (!blocksPackaging) return null;
        return code switch
        {
            "UNDERWEIGHT_BOX_RISK" => "Numeric recommendation is blocked because observed underweight boxes are full-box legal/metrology risk.",
            "P3_DIMENSIONAL_NONCOMPLIANCE" => "Numeric recommendation is blocked because observed P3 dimensions are outside masterdata limits.",
            "P1_P2_ROW_LANE_IMBALANCE" => "Numeric recommendation is blocked because observed P1/P2 row-lane dimensional imbalance must be resolved first.",
            "HIGH_MANUAL_SORT_LOSS" => "Numeric recommendation is blocked because observed VIS to P3 manual sort loss is high.",
            "HIGH_VIS_DEFECTS" => "Numeric recommendation is blocked because observed VIS/VIES defect rate is high; P3 and packaging loss must not be inferred before downstream evidence arrives.",
            _ => "Numeric recommendation is blocked by a safety/evidence gate. Use only currently observed stage data and wait for downstream evidence when a cohort has not reached P3 or packaging."
        };
    }

    private static decimal RowLaneImbalancePct(IReadOnlyList<MeasurementEvent> p1, IReadOnlyList<MeasurementEvent> p2)
    {
        var source = p2.Count > 0 ? p2 : p1;
        var groups = source.Where(x => x.RowIndex.HasValue || x.PosInRow.HasValue).GroupBy(x => new { x.RowIndex, x.PosInRow }).Select(g => g.Average(x => x.VolumeMm3)).ToList();
        if (groups.Count < 2) return 0m;
        var avg = groups.Average();
        if (avg <= 0m) return 0m;
        return Math.Round((groups.Max() - groups.Min()) / avg * 100m, 2);
    }

    private async Task<decimal> DiscardedVirtualProductsAsync(Run run, ProductRecipe? recipe, DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await _db.BatchWasteEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && OeeService.DiscardedDoughWasteTypes.Contains(x.WasteType) && x.TsUtc >= start && x.TsUtc < end)
            .ToListAsync(ct);
        if (rows.Count == 0) return 0m;
        var sum = rows.Sum(x => x.EquivalentUnits);
        if (sum > 0m) return sum;
        return recipe?.ProductsPerBatch is int ppb && ppb > 0 ? rows.Count * ppb : 0m;
    }

    private static decimal ScoreLineModel(AICohortFeatureVector c, decimal? distanceMeters, int selectedBoxWeights, int expectedFullBoxes)
    {
        var score = 100m;
        if (c.P1Count <= 0) score -= 60m;
        if (c.P1ToP2MatchedCount < c.P1Count) score -= Math.Min(25m, (c.P1Count - c.P1ToP2MatchedCount) * 100m / Math.Max(1, c.P1Count));
        if (c.VISCount <= 0) score -= 20m;
        if (!distanceMeters.HasValue || !c.P3StartTsComputedUtc.HasValue || !c.P3EndTsComputedUtc.HasValue) score -= 20m;
        if (expectedFullBoxes > 0 && selectedBoxWeights < expectedFullBoxes) score -= 10m;
        return Math.Max(0m, Math.Min(100m, Math.Round(score, 2)));
    }

    private static decimal ScoreCompleteness(AICohortFeatureVector c)
    {
        var score = 0m;
        if (c.P1Count > 0) score += 20m;
        if (c.P1ToP2MatchedCount > 0) score += 20m;
        if (c.VISCount > 0) score += 15m;
        if (c.P3Count > 0) score += 20m;
        if (c.ExpectedFullBoxCount == 0 || c.SelectedBoxCount >= c.ExpectedFullBoxCount) score += 15m;
        if (c.ProductsPerBox.HasValue) score += 10m;
        return Math.Min(100m, score);
    }

    private static bool Within(decimal value, decimal? min, decimal? max)
    {
        if (min.HasValue && value < min.Value) return false;
        if (max.HasValue && value > max.Value) return false;
        return true;
    }
    private static decimal? Delta(decimal? a, decimal? b) => a.HasValue && b.HasValue ? Math.Round(a.Value - b.Value, 3) : null;
    private static decimal? PctDelta(decimal a, decimal b) => b == 0m ? null : Math.Round((a - b) / b * 100m, 3);
    private static decimal? Midpoint(decimal? min, decimal? max) => min.HasValue && max.HasValue ? Math.Round((min.Value + max.Value) / 2m, 3) : null;
    private static string SideGroup(int? pos) => pos is null ? "unknown" : pos <= 2 ? "left" : pos <= 4 ? "middle" : "right";
    private static decimal? Std(IReadOnlyList<decimal> values)
    {
        if (values.Count <= 1) return null;
        var avg = values.Average();
        var variance = values.Sum(x => (x - avg) * (x - avg)) / values.Count;
        return Math.Round((decimal)Math.Sqrt((double)variance), 3);
    }
    private static decimal? Cv(IReadOnlyList<decimal> values)
    {
        if (values.Count <= 1) return null;
        var avg = values.Average();
        if (avg == 0m) return null;
        var std = Std(values);
        return std.HasValue ? Math.Round(std.Value / avg * 100m, 3) : null;
    }
    private static bool Severe(decimal value, decimal? lower, decimal? upper)
    {
        if (!lower.HasValue || !upper.HasValue) return false;
        var band = Math.Max(0.001m, upper.Value - lower.Value);
        return value < lower.Value - band * 0.25m || value > upper.Value + band * 0.25m;
    }
}

public sealed class AIHistoricalLearningService
{
    private readonly AppDbContext _db;
    public AIHistoricalLearningService(AppDbContext db) { _db = db; }

    public async Task<object> CompareWithBestHistoricalBaselineAsync(AIComparableHistoryRequest request, CancellationToken ct)
    {
        var current = await ResolveCohortAsync(request.CohortId, request.ProductId, ct);
        if (current is null) return new { status = "no_cohort", advisoryOnly = true };
        var comparable = await ComparableQuery(current)
            .Where(x => x.CohortId != current.CohortId)
            .OrderByDescending(x => x.P1EndUtc)
            .Take(Math.Max(10, request.MaxResults))
            .ToListAsync(ct);
        var approved = comparable.Where(IsGoodHistoricalBaseline).ToList();
        return new
        {
            status = "ok",
            advisoryOnly = true,
            currentCohortId = current.CohortId,
            comparableSampleSize = comparable.Count,
            matureApprovedSampleSize = approved.Count,
            expectations = new
            {
                p1CountPer10m = Stats(approved.Select(x => (decimal?)x.P1Count)),
                p2GrowthHeight = Stats(approved.Select(x => x.P1ToP2GrowthHeight)),
                visDefectRatePct = Stats(approved.Select(x => x.VISDefectRatePct)),
                p3Count = Stats(approved.Select(x => (decimal?)x.P3Count)),
                manualSortLossPct = Stats(approved.Select(x => x.ManualSortLossPct)),
                averageBoxWeightG = Stats(approved.Select(x => x.AverageBoxWeightG)),
                giveawayKg = Stats(approved.Select(x => x.GiveawayKg)),
                underweightBoxCount = Stats(approved.Select(x => (decimal?)x.UnderweightBoxCount)),
                oeeTotal = Stats(approved.Select(x => x.OeeTotal))
            },
            bestStableBaseline = approved.OrderByDescending(x => x.OeeTotal ?? 0m).ThenBy(x => x.GiveawayKg ?? decimal.MaxValue).FirstOrDefault(),
            filterPolicy = "Same product/recipe/line/ProductsPerBox; mature data-quality-approved cohorts; excludes underweight boxes and impossible/incomplete downstream records for best stable baseline."
        };
    }

    public async Task<object> RecomputeSensitivityModelsAsync(Guid? productId, CancellationToken ct)
    {
        var cohorts = await _db.AICohortFeatureVectors.AsNoTracking()
            .Where(x => !productId.HasValue || x.ProductId == productId.Value)
            .Where(x => x.DataQualityStatus == "Approved" || x.DataQualityStatus == "Review")
            .OrderBy(x => x.P1EndUtc)
            .ToListAsync(ct);
        var stageRows = await _db.AIProcessStageFeatureVectors.AsNoTracking()
            .Where(x => cohorts.Select(c => c.CohortId).Contains(x.CohortId))
            .ToListAsync(ct);
        var relationships = new[]
        {
            new Relationship("PROOFER", "PROOFER_TEMPERATURE_C", "P1_TO_P2_GROWTH_HEIGHT"),
            new Relationship("PROOFER", "PROOFER_HUMIDITY_PCT", "P1_TO_P2_GROWTH_VOLUME"),
            new Relationship("PROOFER", "PROOFING_TIME_MIN", "P1_TO_P2_GROWTH_VOLUME"),
            new Relationship("PROOFER", "DOUGH_TEMPERATURE_C", "P1_P2_DIMENSIONAL_STABILITY"),
            new Relationship("OVEN", "OVEN_ZONE_2_TEMPERATURE_C", "VIS_DEFECT_RATE_PCT"),
            new Relationship("LINE", "LINE_SPEED_MPS", "PRODUCED_PRODUCTS_PER_HOUR"),
            new Relationship("COOLER_FREEZER", "COOLER_TEMPERATURE_C", "P3_DIMENSIONAL_DRIFT"),
            new Relationship("COOLER_FREEZER", "FREEZER_TEMPERATURE_C", "P3_DIMENSIONAL_DRIFT"),
            new Relationship("ROW_LANE", "P1_P2_VOLUME_VARIATION_PCT", "PACKAGING_GIVEAWAY_KG"),
            new Relationship("SORTING", "MANUAL_SORT_LOSS_PCT", "OEE_TOTAL"),
            new Relationship("PACKAGING", "AVERAGE_BOX_WEIGHT_G", "PACKAGING_GIVEAWAY_KG"),
            new Relationship("PACKAGING", "UNDERWEIGHT_BOX_COUNT", "UNDERWEIGHT_FULL_BOX_LOSS_UNITS")
        };
        var created = 0;
        foreach (var group in cohorts.GroupBy(x => new { x.ProductId, x.RecipeId, x.LineId, x.ShiftCode }))
        {
            foreach (var rel in relationships)
            {
                var pairs = BuildPairs(group.ToList(), stageRows, rel).ToList();
                var model = BuildSensitivity(group.Key.ProductId, group.Key.RecipeId, group.Key.LineId, group.Key.ShiftCode, rel, pairs);
                _db.AIHistoricalSensitivityModels.Add(model);
                created++;
            }
        }
        await _db.SaveChangesAsync(ct);
        return new { status = "ok", advisoryOnly = true, modelsCreated = created, cohortSampleSize = cohorts.Count, modelVersion = "sensitivity.linear.v1" };
    }

    private IQueryable<AICohortFeatureVector> ComparableQuery(AICohortFeatureVector current)
    {
        return _db.AICohortFeatureVectors.AsNoTracking()
            .Where(x => x.ProductId == current.ProductId)
            .Where(x => x.RecipeId == current.RecipeId || current.RecipeId == null)
            .Where(x => x.LineId == current.LineId || current.LineId == null)
            .Where(x => x.ProductsPerBox == current.ProductsPerBox || current.ProductsPerBox == null);
    }

    private async Task<AICohortFeatureVector?> ResolveCohortAsync(Guid? cohortId, Guid? productId, CancellationToken ct)
    {
        if (cohortId.HasValue) return await _db.AICohortFeatureVectors.AsNoTracking().FirstOrDefaultAsync(x => x.CohortId == cohortId.Value, ct);
        return await _db.AICohortFeatureVectors.AsNoTracking()
            .Where(x => !productId.HasValue || x.ProductId == productId.Value)
            .OrderByDescending(x => x.P1EndUtc)
            .FirstOrDefaultAsync(ct);
    }

    private static bool IsGoodHistoricalBaseline(AICohortFeatureVector x)
    {
        return (x.DataQualityStatus == "Approved" || x.DataCompletenessScore >= 85m)
               && x.P1Count > 0 && x.P2Count > 0 && x.VISCount > 0 && x.P3Count > 0
               && x.ProductsPerBox.HasValue
               && x.UnderweightBoxCount == 0
               && x.ManualSortLossCount >= 0
               && x.PackagingValueCompleteness != "unknown";
    }

    private sealed record Relationship(string StageCode, string InputMetricCode, string OutputMetricCode);
    private static IEnumerable<(decimal X, decimal Y)> BuildPairs(IReadOnlyList<AICohortFeatureVector> cohorts, IReadOnlyList<AIProcessStageFeatureVector> stageRows, Relationship relationship)
    {
        foreach (var cohort in cohorts)
        {
            decimal? input = relationship.StageCode switch
            {
                "ROW_LANE" => RowVariationProxy(cohort),
                "SORTING" => cohort.ManualSortLossPct,
                "PACKAGING" when relationship.InputMetricCode == "AVERAGE_BOX_WEIGHT_G" => cohort.AverageBoxWeightG,
                "PACKAGING" when relationship.InputMetricCode == "UNDERWEIGHT_BOX_COUNT" => cohort.UnderweightBoxCount,
                _ => stageRows.FirstOrDefault(x => x.CohortId == cohort.CohortId && x.StageCode == relationship.StageCode && x.MetricCode == relationship.InputMetricCode)?.AvgValue
            };
            var output = OutputMetric(cohort, relationship.OutputMetricCode);
            if (input.HasValue && output.HasValue) yield return (input.Value, output.Value);
        }
    }

    private static AIHistoricalSensitivityModel BuildSensitivity(Guid productId, Guid? recipeId, string? lineId, string? shiftCode, Relationship rel, IReadOnlyList<(decimal X, decimal Y)> pairs)
    {
        var sample = pairs.Count;
        var slope = sample >= 2 ? Slope(pairs) : null;
        var corr = sample >= 2 ? Correlation(pairs) : null;
        var residual = sample >= 2 && slope.HasValue ? ResidualError(pairs, slope.Value) : null;
        var confidence = sample < 30 || !corr.HasValue ? Math.Min(0.35m, sample / 100m) : Math.Min(0.95m, Math.Abs(corr.Value) * 0.75m + Math.Min(0.20m, sample / 500m));
        return new AIHistoricalSensitivityModel
        {
            ProductId = productId,
            RecipeId = recipeId,
            LineId = lineId,
            ShiftCode = shiftCode,
            StageCode = rel.StageCode,
            InputMetricCode = rel.InputMetricCode,
            OutputMetricCode = rel.OutputMetricCode,
            SampleSize = sample,
            EffectDirection = slope.GetValueOrDefault() > 0m ? "positive" : slope.GetValueOrDefault() < 0m ? "negative" : "unknown",
            EffectSize = slope,
            Correlation = corr,
            Confidence = Math.Round(confidence, 3),
            ResidualError = residual,
            RobustEffectSize = slope,
            ModelFamily = "robust-linear-lag-aware-v1",
            UsedByLlama = false,
            SupportsRecommendation = sample >= 30 && Math.Abs(corr ?? 0m) >= 0.35m,
            DriverRank = sample >= 30 && corr.HasValue ? (int?)Math.Max(1, 100 - (int)Math.Round(Math.Abs(corr.Value) * 100m)) : null,
            ApplicableContext = "Comparable cohorts only: same product/recipe/line where available and data-quality-approved or reviewable.",
            WeakCorrelationWarning = sample >= 30 && Math.Abs(corr ?? 0m) < 0.35m,
            NotEnoughHistoricalData = sample < 30,
            EvidenceJson = AIHistoricalLearningJson.Json(new { pairs = sample, wording = "Correlation is historical evidence, not automatic causality. Recommendations remain advisory-only and require human approval." }),
            Source = "ai-historical-learning"
        };
    }

    private static object Stats(IEnumerable<decimal?> values)
    {
        var list = values.Where(x => x.HasValue).Select(x => x!.Value).OrderBy(x => x).ToList();
        if (list.Count == 0) return new { sampleSize = 0 };
        return new
        {
            sampleSize = list.Count,
            expectedValue = Math.Round(list.Average(), 3),
            median = Percentile(list, 0.50m),
            p10 = Percentile(list, 0.10m),
            p25 = Percentile(list, 0.25m),
            p75 = Percentile(list, 0.75m),
            p90 = Percentile(list, 0.90m),
            stdDev = AICohortFeatureVectorServiceStd(list),
            coefficientOfVariation = list.Average() == 0m ? (decimal?)null : Math.Round((AICohortFeatureVectorServiceStd(list) ?? 0m) / list.Average() * 100m, 3)
        };
    }

    private static decimal? RowVariationProxy(AICohortFeatureVector c)
    {
        var values = new[] { c.P1ToP2GrowthLength, c.P1ToP2GrowthWidth, c.P1ToP2GrowthHeight, c.P1ToP2GrowthVolume }.Where(x => x.HasValue).Select(x => Math.Abs(x!.Value)).ToList();
        return values.Count > 0 ? values.Average() : null;
    }

    private static decimal? OutputMetric(AICohortFeatureVector c, string code) => code switch
    {
        "P1_TO_P2_GROWTH_HEIGHT" => c.P1ToP2GrowthHeight,
        "P1_TO_P2_GROWTH_VOLUME" => c.P1ToP2GrowthVolume,
        "P1_P2_DIMENSIONAL_STABILITY" => RowVariationProxy(c),
        "VIS_DEFECT_RATE_PCT" => c.VISDefectRatePct,
        "PRODUCED_PRODUCTS_PER_HOUR" => c.ProducedProductsPerHour,
        "P3_DIMENSIONAL_DRIFT" => c.P3OutOfSpecPct,
        "PACKAGING_GIVEAWAY_KG" => c.GiveawayKg,
        "OEE_TOTAL" => c.OeeTotal,
        "UNDERWEIGHT_FULL_BOX_LOSS_UNITS" => c.UnderweightFullBoxLossUnits,
        _ => null
    };

    private static decimal? Slope(IReadOnlyList<(decimal X, decimal Y)> pairs)
    {
        if (pairs.Count < 2) return null;
        var avgX = pairs.Average(p => p.X);
        var avgY = pairs.Average(p => p.Y);
        var denom = pairs.Sum(p => (p.X - avgX) * (p.X - avgX));
        if (denom == 0m) return null;
        return Math.Round(pairs.Sum(p => (p.X - avgX) * (p.Y - avgY)) / denom, 6);
    }
    private static decimal? Correlation(IReadOnlyList<(decimal X, decimal Y)> pairs)
    {
        if (pairs.Count < 2) return null;
        var avgX = pairs.Average(p => p.X);
        var avgY = pairs.Average(p => p.Y);
        var num = pairs.Sum(p => (p.X - avgX) * (p.Y - avgY));
        var sx = pairs.Sum(p => (p.X - avgX) * (p.X - avgX));
        var sy = pairs.Sum(p => (p.Y - avgY) * (p.Y - avgY));
        if (sx == 0m || sy == 0m) return null;
        return Math.Round(num / (decimal)Math.Sqrt((double)(sx * sy)), 6);
    }
    private static decimal? ResidualError(IReadOnlyList<(decimal X, decimal Y)> pairs, decimal slope)
    {
        if (pairs.Count < 2) return null;
        var intercept = pairs.Average(p => p.Y) - slope * pairs.Average(p => p.X);
        var mse = pairs.Average(p => (p.Y - (intercept + slope * p.X)) * (p.Y - (intercept + slope * p.X)));
        return Math.Round((decimal)Math.Sqrt((double)mse), 3);
    }
    private static decimal Percentile(IReadOnlyList<decimal> sorted, decimal p)
    {
        if (sorted.Count == 0) return 0m;
        var idx = (sorted.Count - 1) * p;
        var lo = (int)Math.Floor(idx);
        var hi = (int)Math.Ceiling(idx);
        if (lo == hi) return sorted[lo];
        var weight = idx - lo;
        return Math.Round(sorted[lo] * (1m - weight) + sorted[hi] * weight, 3);
    }
    private static decimal? AICohortFeatureVectorServiceStd(IReadOnlyList<decimal> values)
    {
        if (values.Count <= 1) return null;
        var avg = values.Average();
        var variance = values.Sum(x => (x - avg) * (x - avg)) / values.Count;
        return Math.Round((decimal)Math.Sqrt((double)variance), 3);
    }
}

public sealed class AINumericRecommendationSolverService
{
    private readonly AppDbContext _db;
    private readonly AIHistoricalLearningService _history;
    public AINumericRecommendationSolverService(AppDbContext db, AIHistoricalLearningService history) { _db = db; _history = history; }

    public async Task<object> GenerateAsync(AINumericRecommendationRequest request, CancellationToken ct)
    {
        var cohort = request.CohortId.HasValue
            ? await _db.AICohortFeatureVectors.FirstOrDefaultAsync(x => x.CohortId == request.CohortId.Value, ct)
            : await AICohortFeatureVectorService.PreferredLearningCohortQuery(_db.AICohortFeatureVectors).FirstOrDefaultAsync(ct);
        if (cohort is null) return new { status = "no_cohort", advisoryOnly = true, message = "Analyze a 10-minute cohort first." };

        if (request.Force)
        {
            _db.AINumericRecommendationCandidates.RemoveRange(await _db.AINumericRecommendationCandidates.Where(x => x.CohortId == cohort.CohortId && x.Status == "Draft").ToListAsync(ct));
            await _db.SaveChangesAsync(ct);
        }

        await _history.RecomputeSensitivityModelsAsync(cohort.ProductId, ct);
        var models = await _db.AIHistoricalSensitivityModels.AsNoTracking()
            .Where(x => x.ProductId == cohort.ProductId && (x.LineId == cohort.LineId || x.LineId == null || cohort.LineId == null))
            .OrderByDescending(x => x.ComputedAtUtc)
            .ToListAsync(ct);
        var candidates = new List<AINumericRecommendationCandidate>();
        var hardBlock = HardSafetyBlock(cohort);
        if (hardBlock is not null)
        {
            candidates.Add(BlockedCandidate(cohort, hardBlock.Value.Code, hardBlock.Value.Reason));
        }
        else
        {
            var dominant = cohort.DominantProblemCode ?? string.Empty;
            if (dominant.Contains("P1_P2", StringComparison.OrdinalIgnoreCase))
                candidates.Add(BuildProcessCandidate(cohort, models, "PROOFER", "PROOFER_TEMPERATURE_C", "P1_TO_P2_GROWTH_HEIGHT", "proofer temperature adjustment", "C", 1.2m));
            else if (dominant.Contains("VIS", StringComparison.OrdinalIgnoreCase))
                candidates.Add(BuildProcessCandidate(cohort, models, "OVEN", "OVEN_ZONE_2_TEMPERATURE_C", "VIS_DEFECT_RATE_PCT", "oven zone 2 investigation/adjustment", "C", 3m));
            else if (dominant.Contains("P3", StringComparison.OrdinalIgnoreCase))
                candidates.Add(BuildProcessCandidate(cohort, models, "COOLER_FREEZER", "COOLER_TEMPERATURE_C", "P3_DIMENSIONAL_DRIFT", "cooler/freezer investigation/adjustment", "C", 1m));
            else if (dominant.Contains("PACKAGING_GIVEAWAY", StringComparison.OrdinalIgnoreCase))
                candidates.Add(BuildPackagingCandidate(cohort, models));
            else if (dominant.Contains("PRODUCTIVITY", StringComparison.OrdinalIgnoreCase))
                candidates.Add(BuildProcessCandidate(cohort, models, "LINE", "LINE_SPEED_MPS", "PRODUCED_PRODUCTS_PER_HOUR", "line speed review", "m/s", 0.03m));
            else
                candidates.Add(BlockedCandidate(cohort, "COLLECT_MORE_DATA", "No dominant numeric adjustment is supported by the current cohort. Continue collecting mature comparable cohorts."));
        }
        _db.AINumericRecommendationCandidates.AddRange(candidates);
        await _db.SaveChangesAsync(ct);
        return new { status = candidates.Any(x => x.Status == "Draft" && x.BlockedReason == null) ? "recommendation_created" : "no_numeric_recommendation", advisoryOnly = true, noMachineControl = true, candidates };
    }

    public async Task<object> SimulateAsync(Guid candidateId, CancellationToken ct)
    {
        var candidate = await _db.AINumericRecommendationCandidates.Include(x => x.Cohort).FirstOrDefaultAsync(x => x.Id == candidateId, ct);
        if (candidate is null) return new { status = "not_found", advisoryOnly = true };
        var simulation = new AIRecommendationSimulationResult
        {
            RecommendationCandidateId = candidate.Id,
            CohortId = candidate.CohortId,
            ExpectedOeeChangeMin = candidate.ExpectedOeeImprovement.HasValue ? Math.Max(0m, candidate.ExpectedOeeImprovement.Value * 0.65m) : null,
            ExpectedOeeChangeMax = candidate.ExpectedOeeImprovement.HasValue ? candidate.ExpectedOeeImprovement.Value * 1.25m : null,
            ExpectedProductsPerHourChange = candidate.ExpectedProductivityImprovement,
            ExpectedManualSortLossChangePct = candidate.ExpectedManualSortLossReduction.HasValue ? -candidate.ExpectedManualSortLossReduction : null,
            ExpectedVISDefectRateChangePct = candidate.ExpectedVISDefectReduction.HasValue ? -candidate.ExpectedVISDefectReduction : null,
            ExpectedP3ComplianceChangePct = candidate.RecommendationType.Contains("cooler", StringComparison.OrdinalIgnoreCase) ? 1.5m : null,
            ExpectedAverageBoxWeightChangeG = candidate.ParameterCode.Contains("PACK", StringComparison.OrdinalIgnoreCase) ? candidate.ProposedAdjustment : null,
            ExpectedGiveawayChangeKg = candidate.ExpectedPackagingGiveawayReductionKg.HasValue ? -candidate.ExpectedPackagingGiveawayReductionKg : null,
            ExpectedUnderweightRiskChangePct = candidate.UnderweightSafetyStatus == "Safe" ? 0m : null,
            ExpectedEconomicValue = candidate.ExpectedEconomicValue,
            Confidence = candidate.Confidence,
            VerificationWindowCohorts = candidate.VerificationWindowCohorts,
            SimulationJson = AIHistoricalLearningJson.Json(new
            {
                advisoryOnly = true,
                recommendation = candidate.RecommendationType,
                parameter = candidate.ParameterCode,
                proposedAdjustment = candidate.ProposedAdjustment,
                expected = new { candidate.ExpectedOeeImprovement, candidate.ExpectedManualSortLossReduction, candidate.ExpectedVISDefectReduction, candidate.ExpectedPackagingGiveawayReductionKg },
                safety = "Simulation does not apply changes. Human review and line validation are required."
            }),
            Source = "ai-historical-learning"
        };
        _db.AIRecommendationSimulationResults.Add(simulation);
        await _db.SaveChangesAsync(ct);
        return new { status = "simulated", advisoryOnly = true, simulation };
    }

    public async Task<object> VerifyAsync(AIVerificationRequest request, CancellationToken ct)
    {
        var candidate = await _db.AINumericRecommendationCandidates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.RecommendationCandidateId, ct);
        if (candidate is null) return new { status = "not_found", advisoryOnly = true };
        var baseline = await _db.AICohortFeatureVectors.AsNoTracking().FirstAsync(x => x.CohortId == candidate.CohortId, ct);
        var after = await _db.AICohortFeatureVectors.AsNoTracking()
            .Where(x => x.ProductId == baseline.ProductId && x.LineId == baseline.LineId && x.P1StartUtc > baseline.P1StartUtc)
            .OrderBy(x => x.P1StartUtc)
            .Take(candidate.VerificationWindowCohorts)
            .ToListAsync(ct);
        var completed = after.Count >= candidate.VerificationWindowCohorts;
        var oeeAfter = after.Count > 0 ? after.Where(x => x.OeeTotal.HasValue).Select(x => x.OeeTotal!.Value).DefaultIfEmpty().Average() : (decimal?)null;
        var manualAfter = after.Count > 0 ? after.Where(x => x.ManualSortLossPct.HasValue).Select(x => x.ManualSortLossPct!.Value).DefaultIfEmpty().Average() : (decimal?)null;
        var visAfter = after.Count > 0 ? after.Where(x => x.VISDefectRatePct.HasValue).Select(x => x.VISDefectRatePct!.Value).DefaultIfEmpty().Average() : (decimal?)null;
        var giveAfter = after.Count > 0 ? after.Where(x => x.GiveawayKg.HasValue).Select(x => x.GiveawayKg!.Value).DefaultIfEmpty().Average() : (decimal?)null;
        var verification = new AIRecommendationVerificationResult
        {
            RecommendationCandidateId = candidate.Id,
            BaselineCohortId = baseline.CohortId,
            HumanApprovedAtUtc = request.HumanApproved ? DateTime.UtcNow : null,
            CompletedVerificationCohorts = after.Count,
            PlannedVerificationCohorts = candidate.VerificationWindowCohorts,
            VerificationCompletedAtUtc = completed ? DateTime.UtcNow : null,
            VerificationStatus = !request.HumanApproved ? "PendingHumanApproval" : completed ? "Measured" : "WaitingForNextCohorts",
            ObservedOeeChange = oeeAfter.HasValue && baseline.OeeTotal.HasValue ? Math.Round(oeeAfter.Value - baseline.OeeTotal.Value, 3) : null,
            ObservedManualSortLossChangePct = manualAfter.HasValue && baseline.ManualSortLossPct.HasValue ? Math.Round(manualAfter.Value - baseline.ManualSortLossPct.Value, 3) : null,
            ObservedVISDefectRateChangePct = visAfter.HasValue && baseline.VISDefectRatePct.HasValue ? Math.Round(visAfter.Value - baseline.VISDefectRatePct.Value, 3) : null,
            ObservedGiveawayChangeKg = giveAfter.HasValue && baseline.GiveawayKg.HasValue ? Math.Round(giveAfter.Value - baseline.GiveawayKg.Value, 3) : null,
            ObservedUnderweightRiskChangePct = after.Count > 0 ? after.Select(x => (decimal)x.UnderweightBoxCount).DefaultIfEmpty().Average() - baseline.UnderweightBoxCount : null,
            Success = completed && oeeAfter.HasValue && baseline.OeeTotal.HasValue && oeeAfter.Value >= baseline.OeeTotal.Value,
            VerificationJson = AIHistoricalLearningJson.Json(new { request.Comment, advisoryOnly = true, appliedExternallyByHumansOnly = true, cohorts = after.Select(x => x.CohortId).ToList() }),
            Source = "ai-historical-learning"
        };
        _db.AIRecommendationVerificationResults.Add(verification);
        var outcome = new AIRecommendationOutcomeVerification
        {
            RecommendationCandidateId = candidate.Id,
            AppliedByHuman = request.HumanApproved,
            AppliedAtUtc = request.HumanApproved ? DateTime.UtcNow : null,
            ClaimedAdjustment = request.Comment,
            VerificationStartCohortId = after.FirstOrDefault()?.CohortId,
            VerificationEndCohortId = after.LastOrDefault()?.CohortId,
            ExpectedMetricChangesJson = AIHistoricalLearningJson.Json(new
            {
                candidate.ExpectedOeeImprovement,
                candidate.ExpectedProductivityImprovement,
                candidate.ExpectedManualSortLossReduction,
                candidate.ExpectedVISDefectReduction,
                candidate.ExpectedP3ComplianceChange,
                candidate.ExpectedAverageBoxWeightChangeG,
                candidate.ExpectedPackagingGiveawayReductionKg,
                candidate.ExpectedUnderweightRiskChangePct,
                candidate.ExpectedEconomicValue
            }),
            ActualMetricChangesJson = AIHistoricalLearningJson.Json(new
            {
                verification.ObservedOeeChange,
                verification.ObservedManualSortLossChangePct,
                verification.ObservedVISDefectRateChangePct,
                verification.ObservedGiveawayChangeKg,
                verification.ObservedUnderweightRiskChangePct,
                completedCohorts = after.Select(x => x.CohortId).ToList()
            }),
            SuccessStatus = verification.VerificationStatus,
            SuccessRate = completed ? (verification.Success ? 100m : 0m) : null,
            ReasonIfFailed = completed && !verification.Success ? "Observed metrics did not meet or improve the deterministic success criterion." : null,
            EngineerNotes = "Verification records human-approved external actions only. AI did not write production-control settings.",
            LlamaReasoningTraceId = candidate.LlamaReasoningTraceId,
            Source = "ai-historical-learning"
        };
        _db.AIRecommendationOutcomeVerifications.Add(outcome);
        await _db.SaveChangesAsync(ct);
        return new { status = verification.VerificationStatus, advisoryOnly = true, verification, outcome };
    }

    private static (string Code, string Reason)? HardSafetyBlock(AICohortFeatureVector c)
    {
        if (c.UnderweightBoxCount > 0) return ("UNDERWEIGHT_RISK_BLOCK", "Underweight boxes are full-box legal/metrology loss risk. Packaging giveaway optimization is blocked.");
        if (c.P3OutOfSpecCount > 0) return ("P3_DIMENSION_BLOCK", "P3 dimensions are outside masterdata length/width/height/volume limits; do not optimize packaging target.");
        if (c.ManualSortLossPct.HasValue && c.ManualSortLossPct.Value >= 10m) return ("MANUAL_SORT_LOSS_BLOCK", "Observed VIS to P3 manual sort loss is high. This gate applies only after P3 evidence is available; pending P3 arrival must not be treated as loss.");
        if ((c.VISDefectRatePct ?? 0m) >= 7m) return ("VIS_DEFECT_BLOCK", "Observed VIS/VIES defects are high. Review oven/process quality context; do not infer P3 or packaging loss before downstream evidence arrives.");
        return null;
    }

    private static AINumericRecommendationCandidate BlockedCandidate(AICohortFeatureVector c, string code, string reason) => new()
    {
        CohortId = c.CohortId,
        ProductId = c.ProductId,
        RecommendationType = code == "COLLECT_MORE_DATA" ? "collect-more-data recommendation" : "do-not-change recommendation",
        ParameterCode = code,
        HistoricalSampleSize = 0,
        Confidence = 0m,
        SuccessProbability = 0m,
        Status = "Blocked",
        BlockedReason = reason,
        UnderweightSafetyStatus = c.UnderweightBoxCount > 0 ? "Unsafe" : "NotEvaluated",
        HumanApprovalRequired = true,
        AdvisoryOnly = true,
        HistoricalBasisJson = AIHistoricalLearningJson.Json(new { reason, advisoryOnly = true }),
        RiskJson = AIHistoricalLearningJson.Json(new { riskIfApplied = "Changing a target while higher-priority risk exists may increase loss or legal metrology risk.", riskIfNotApplied = "Continue monitoring and fix dominant driver first." }),
        EvidenceJson = AIHistoricalLearningJson.Json(new { c.CohortId, c.DominantProblemCode, c.DominantProblemSummary, reason, advisoryOnly = true, machineControlAllowed = false }),
        Source = "ai-historical-learning"
    };

    private static AINumericRecommendationCandidate BuildProcessCandidate(AICohortFeatureVector c, IReadOnlyList<AIHistoricalSensitivityModel> models, string stage, string inputMetric, string outputMetric, string recommendationType, string unit, decimal maxStep)
    {
        var model = models.FirstOrDefault(x => x.StageCode == stage && x.InputMetricCode == inputMetric && x.OutputMetricCode == outputMetric && !x.NotEnoughHistoricalData && x.Confidence >= 0.60m);
        if (model is null) return BlockedCandidate(c, "INSUFFICIENT_HISTORY", $"Not enough historical sensitivity evidence for {inputMetric} -> {outputMetric}. Numeric adjustment is blocked.");
        var direction = model.EffectSize.GetValueOrDefault() == 0m ? 1m : Math.Sign(model.EffectSize.Value);
        var proposed = AIHistoricalLearningJson.Clamp(maxStep * direction, -maxStep, maxStep);
        return new AINumericRecommendationCandidate
        {
            CohortId = c.CohortId,
            ProductId = c.ProductId,
            SensitivityModelId = model.Id,
            RecommendationType = recommendationType,
            ParameterCode = inputMetric,
            ProposedAdjustment = proposed,
            Unit = unit,
            HistoricalSampleSize = model.SampleSize,
            Confidence = model.Confidence ?? 0m,
            ExpectedOeeImprovement = Math.Round(Math.Abs(proposed * model.EffectSize.GetValueOrDefault()) * 0.25m, 3),
            ExpectedProductivityImprovement = outputMetric.Contains("PRODUCTS_PER_HOUR") ? Math.Abs(proposed * model.EffectSize.GetValueOrDefault()) : null,
            ExpectedP3ComplianceChange = outputMetric.Contains("P3") ? Math.Abs(proposed * model.EffectSize.GetValueOrDefault()) : null,
            ExpectedAverageBoxWeightChangeG = inputMetric.Contains("PACK") ? proposed : null,
            ExpectedUnderweightRiskChangePct = c.UnderweightBoxCount == 0 ? 0m : null,
            SuccessProbability = Math.Round(Math.Min(0.90m, Math.Max(0.30m, (model.Confidence ?? 0m) * 0.92m)), 3),
            ExpectedManualSortLossReduction = c.ManualSortLossPct.GetValueOrDefault() > 0m ? Math.Min(c.ManualSortLossPct.Value, Math.Abs(proposed * model.EffectSize.GetValueOrDefault())) : null,
            ExpectedVISDefectReduction = outputMetric.Contains("VIS") ? Math.Abs(proposed * model.EffectSize.GetValueOrDefault()) : null,
            UnderweightSafetyStatus = c.UnderweightBoxCount == 0 ? "Safe" : "Unsafe",
            RiskLevel = model.Confidence >= 0.75m ? "Medium" : "High",
            Status = "Draft",
            HistoricalBasisJson = AIHistoricalLearningJson.Json(new { model.SampleSize, model.EffectSize, model.Correlation, model.Confidence, model.ApplicableContext }),
            RiskJson = AIHistoricalLearningJson.Json(new { riskIfApplied = "Could worsen downstream quality if stage causality is misread; verify over next 3 completed 10-minute cohorts.", riskIfNotApplied = "Dominant loss may continue." }),
            EvidenceJson = AIHistoricalLearningJson.Json(new { advisoryOnly = true, noMachineControl = true, stageCausality = $"{stage} is allowed only for downstream metric {outputMetric}; no automatic causality claimed." }),
            Source = "ai-historical-learning"
        };
    }

    private static AINumericRecommendationCandidate BuildPackagingCandidate(AICohortFeatureVector c, IReadOnlyList<AIHistoricalSensitivityModel> models)
    {
        var model = models.FirstOrDefault(x => x.StageCode == "PACKAGING" && x.InputMetricCode == "AVERAGE_BOX_WEIGHT_G" && !x.NotEnoughHistoricalData && x.Confidence >= 0.60m);
        if (model is null) return BlockedCandidate(c, "INSUFFICIENT_HISTORY", "Not enough safe historical box-weight sensitivity evidence. No packaging numeric adjustment is allowed yet.");
        var proposed = c.AverageBoxWeightG.HasValue && c.MinimumBoxWeightG.HasValue ? -Math.Min(4m, Math.Max(0m, c.AverageBoxWeightG.Value - c.MinimumBoxWeightG.Value) * 0.25m) : -2m;
        return new AINumericRecommendationCandidate
        {
            CohortId = c.CohortId,
            ProductId = c.ProductId,
            SensitivityModelId = model.Id,
            RecommendationType = "packaging target review",
            ParameterCode = "PACK_AVERAGE_WEIGHT_TARGET_G",
            CurrentObservedValue = c.AverageBoxWeightG,
            TargetValue = c.AverageBoxWeightG.HasValue ? c.AverageBoxWeightG.Value + proposed : null,
            ProposedAdjustment = proposed,
            Unit = "g",
            HistoricalSampleSize = model.SampleSize,
            Confidence = model.Confidence ?? 0m,
            ExpectedPackagingGiveawayReductionKg = c.GiveawayKg.HasValue ? Math.Min(c.GiveawayKg.Value, Math.Abs(proposed) * c.ExpectedFullBoxCount / 1000m) : null,
            ExpectedEconomicValue = c.GiveawayValue,
            ExpectedAverageBoxWeightChangeG = proposed,
            ExpectedUnderweightRiskChangePct = 0m,
            SuccessProbability = Math.Round(Math.Min(0.90m, Math.Max(0.30m, (model.Confidence ?? 0m) * 0.92m)), 3),
            UnderweightSafetyStatus = "Safe",
            RiskLevel = "Medium",
            Status = "Draft",
            HistoricalBasisJson = AIHistoricalLearningJson.Json(new { model.SampleSize, model.EffectSize, model.Correlation, model.Confidence, rule = "Only allowed because underweight, P3 dimensional compliance, P1/P2 imbalance, VIS defects and manual sort loss gates are clear." }),
            RiskJson = AIHistoricalLearningJson.Json(new { riskIfApplied = "Underweight risk must be monitored every full box; stop if any underweight box appears.", riskIfNotApplied = "Giveaway cost may continue." }),
            EvidenceJson = AIHistoricalLearningJson.Json(new { advisoryOnly = true, noBreadToBoxIdentity = true, packagingFromP3Count = true, expectedFullBoxCount = c.ExpectedFullBoxCount }),
            Source = "ai-historical-learning"
        };
    }
}
