using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Bakery.Api.Services;

public sealed record AICohortReviewRequest(Guid? RunId = null, DateTime? NowUtc = null, bool Force = false);
public sealed record AICohortHistoryRequest(Guid? RunId = null, Guid? ProductId = null, int MaxResults = 50);
public sealed record AIFineTuneReviewRequest(Guid? RunId = null, Guid? CohortFlowWindowId = null, DateTime? NowUtc = null);
public sealed record AICohortMatureRefreshRequest(Guid? RunId = null, DateTime? NowUtc = null, int MaxWindows = 12, bool IncludeNotReady = false);

public sealed record AIPackagingMatchResult(
    int MatchedProductCount,
    int MatchedBoxCount,
    decimal? AverageBoxWeightG,
    decimal? MinimumBoxWeightG,
    int UnderweightBoxCount,
    decimal? UnderweightRiskPct,
    decimal? GiveawayKg,
    decimal? GiveawayValue,
    decimal? UnderweightFullBoxLossKg,
    decimal? UnderweightFullBoxLossValue,
    decimal? PackagingRejectValue,
    decimal? NetPackagingLossValue,
    decimal? KnownPackagingLossValue,
    string PackagingLossValueCompleteness,
    AICohortMatchingMode MatchingMode,
    bool IsPartial,
    DateTime? ExpectedDownstreamReadyAtUtc,
    string PackagingStatus,
    string Explanation,
    string MatchJson);

internal static class AICohortJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = false };
    public static string Json(object value) => JsonSerializer.Serialize(value, Options);
    public static decimal? Avg(IEnumerable<decimal> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : Math.Round(list.Average(), 3);
    }
    public static decimal? Pct(int part, int whole) => whole <= 0 ? null : Math.Round(part / (decimal)whole * 100m, 2);
    public static decimal Clamp(decimal value, decimal min, decimal max) => Math.Min(max, Math.Max(min, value));
    public static decimal Round2(decimal value) => Math.Round(value, 2);
    public static decimal Round3(decimal value) => Math.Round(value, 3);
    public static DateTime SnapDownUtc(DateTime value, int snapMinutes)
    {
        var utc = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
        var safeSnap = Math.Max(1, snapMinutes);
        var snapTicks = TimeSpan.FromMinutes(safeSnap).Ticks;
        return new DateTime(utc.Ticks - (utc.Ticks % snapTicks), DateTimeKind.Utc);
    }
}

public sealed class AIPackagingCohortMatcherService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;

    public AIPackagingCohortMatcherService(AppDbContext db, IConfiguration configuration)
    {
        _db = db;
        _configuration = configuration;
    }

    public async Task<AIPackagingMatchResult> MatchAsync(Run run, Product product, ProductProcessLimits? limits, DateTime p3StartUtc, DateTime p3EndUtc, int p3Count, int p3ProductsBeforeCohort, CancellationToken ct)
    {
        // Accepted line model: packaging is not matched by an independent time window.
        // The package cohort is derived from the number of products that reached P3 and
        // the masterdata products-per-box target. Box weights are selected by chronological
        // box index within the run, using the P3 cumulative product count as the anchor.
        var productsPerBox = Math.Max(1, (int)Math.Ceiling(limits?.PackProductsPerBoxTarget ?? 1m));
        var expectedFullBoxCount = p3Count / productsPerBox;
        var remainingLooseProducts = p3Count % productsPerBox;
        var priorFullBoxOffset = Math.Max(0, p3ProductsBeforeCohort / productsPerBox);
        var priorCarryoverProducts = Math.Max(0, p3ProductsBeforeCohort % productsPerBox);
        var expectedMatchedProducts = expectedFullBoxCount * productsPerBox;
        var estimatedReadyAt = p3EndUtc;

        if (p3Count <= 0)
        {
            var noP3Json = AICohortJson.Json(new
            {
                status = "NoP3Pieces",
                matching = "count_based_from_p3_products_per_box",
                p3Count,
                productsPerBox,
                expectedFullBoxCount = 0,
                remainingLooseProducts = 0,
                limitation = "No P3 pieces are available; packaging boxes cannot be derived for this 10-minute cohort."
            });
            return new(0, 0, null, null, 0, null, null, null, null, null, null, null, null, "unknown", AICohortMatchingMode.NotAvailable, true, estimatedReadyAt, "NoP3Pieces", "No P3 pieces are available for count-based packaging analysis.", noP3Json);
        }

        if (expectedFullBoxCount <= 0)
        {
            var tooSmallJson = AICohortJson.Json(new
            {
                status = "NoCompleteBoxesFromP3Count",
                matching = "count_based_from_p3_products_per_box",
                p3Count,
                productsPerBox,
                expectedFullBoxCount,
                remainingLooseProducts,
                priorFullBoxOffset,
                priorCarryoverProducts,
                packagingQualityScore = 15m,
                limitation = "P3 count is below one full box according to masterdata ProductsPerBox; weight loss cannot be calculated for a complete packaging unit."
            });
            return new(0, 0, null, null, 0, null, null, null, null, null, null, null, null, "unknown", AICohortMatchingMode.Partial, true, estimatedReadyAt, "NoCompleteBoxesFromP3Count", "P3 count does not close a full packaging box for this 10-minute cohort.", tooSmallJson);
        }

        var loads = await _db.PackagingLoadEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id)
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);
        var weights = await _db.PackagingWeightEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id)
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);

        var selectedLoads = loads.Skip(priorFullBoxOffset).Take(expectedFullBoxCount).ToList();
        var selectedWeights = weights.Skip(priorFullBoxOffset).Take(expectedFullBoxCount).ToList();
        var totalLoadEventsInRun = loads.Count;
        var totalWeightEventsInRun = weights.Count;
        var selectedLoadProductOverage = Math.Max(0, selectedLoads.Sum(x => Math.Max(0, x.ProductsInBox)) - expectedMatchedProducts);
        var missingBoxWeights = Math.Max(0, expectedFullBoxCount - selectedWeights.Count);
        var missingLoadRecords = Math.Max(0, expectedFullBoxCount - selectedLoads.Count);
        var loadProductTotal = selectedLoads.Sum(x => Math.Max(0, x.ProductsInBox));
        var loadCountMatchesMasterdata = selectedLoads.Count == 0 || selectedLoads.All(x => Math.Max(0, x.ProductsInBox) == productsPerBox || x.TargetProductsInBox == productsPerBox);
        var hasBoundaryCarryover = priorCarryoverProducts > 0 || remainingLooseProducts > 0;

        if (weights.Count == 0)
        {
            var json = AICohortJson.Json(new
            {
                status = "CountBasedFromP3MissingBoxWeights",
                matching = "count_based_from_p3_products_per_box",
                p3Count,
                productsPerBox,
                expectedFullBoxCount,
                remainingLooseProducts,
                priorFullBoxOffset,
                priorCarryoverProducts,
                selectedLoadCount = selectedLoads.Count,
                selectedLoadProducts = loadProductTotal,
                matchedProducts = 0,
                matchedBoxes = 0,
                packagingQualityScore = 10m,
                limitations = new[]
                {
                    "Packaging is derived from P3 count and masterdata ProductsPerBox, not from a time window.",
                    "No box weight events are available, so average weight, underweight risk and giveaway cannot be calculated.",
                    "Review is allowed, but fine-tuning advice must remain blocked until enough box weights exist for the expected full boxes."
                }
            });
            return new(0, 0, null, null, 0, null, null, null, null, null, null, null, null, "unknown", AICohortMatchingMode.Partial, true, estimatedReadyAt, "CountBasedFromP3MissingBoxWeights", "P3 count defines expected boxes, but box weights are missing.", json);
        }

        var avgWeight = AICohortJson.Avg(selectedWeights.Select(x => x.WeightG));
        decimal? minWeight = selectedWeights.Count == 0 ? (decimal?)null : selectedWeights.Min(x => x.WeightG);
        var minAllowed = limits?.PackAverageWeightMinG;
        var target = limits?.PackAverageWeightTargetG;
        var underCount = minAllowed.HasValue ? selectedWeights.Count(x => x.WeightG < minAllowed.Value) : 0;
        var underPct = selectedWeights.Count == 0 ? null : AICohortJson.Pct(underCount, selectedWeights.Count);
        decimal? giveawayKg = target.HasValue && selectedWeights.Count > 0 ? AICohortJson.Round3(selectedWeights.Sum(x => Math.Max(0m, x.WeightG - target.Value)) / 1000m) : null;
        var fullBoxLossBasisG = target ?? minAllowed;
        decimal? underKg = fullBoxLossBasisG.HasValue && underCount > 0
            ? AICohortJson.Round3(underCount * fullBoxLossBasisG.Value / 1000m)
            : null;
        decimal? valuePerBox = product.ValuePerUnit.HasValue ? AICohortJson.Round2(product.ValuePerUnit.Value * productsPerBox) : null;
        decimal? giveawayValue = giveawayKg.HasValue && product.ValuePerUnit.HasValue && product.NominalUnitWeightG_P3.HasValue && product.NominalUnitWeightG_P3.Value > 0m
            ? AICohortJson.Round2(giveawayKg.Value * 1000m / product.NominalUnitWeightG_P3.Value * product.ValuePerUnit.Value)
            : null;
        decimal? underValue = valuePerBox.HasValue ? AICohortJson.Round2(underCount * valuePerBox.Value) : null;
        decimal? packagingRejectValue = null;
        decimal? knownLossValue = giveawayValue.HasValue || underValue.HasValue
            ? AICohortJson.Round2((giveawayValue ?? 0m) + (underValue ?? 0m))
            : null;
        var valueCompleteness = packagingRejectValue.HasValue
            ? "full"
            : knownLossValue.HasValue ? "partial_known_components_only" : "unknown";
        decimal? netValue = valueCompleteness == "full"
            ? AICohortJson.Round2((giveawayValue ?? 0m) + (underValue ?? 0m) + packagingRejectValue!.Value)
            : null;

        var weightCoverage = expectedFullBoxCount <= 0 ? 0m : AICohortJson.Round2(selectedWeights.Count / (decimal)expectedFullBoxCount * 100m);
        var loadCoverage = expectedFullBoxCount <= 0 ? 0m : AICohortJson.Round2(selectedLoads.Count / (decimal)expectedFullBoxCount * 100m);
        var boundaryPenalty = hasBoundaryCarryover ? 10m : 0m;
        var loadPenalty = selectedLoads.Count > 0 && !loadCountMatchesMasterdata ? 10m : 0m;
        var overagePenalty = selectedLoadProductOverage > 0 ? 15m : 0m;
        var missingWeightPenalty = missingBoxWeights > 0 ? Math.Min(50m, missingBoxWeights * 10m) : 0m;
        var packagingQualityScore = AICohortJson.Clamp(AICohortJson.Round2(weightCoverage - boundaryPenalty - loadPenalty - missingWeightPenalty - overagePenalty), 0m, 100m);
        var completeWeights = selectedWeights.Count >= expectedFullBoxCount;
        var isClean = completeWeights && !hasBoundaryCarryover && loadCountMatchesMasterdata && selectedLoadProductOverage == 0;
        var status = isClean
            ? "CountBasedFromP3Complete"
            : !completeWeights
                ? "CountBasedFromP3PartialMissingWeights"
                : hasBoundaryCarryover
                    ? "CountBasedFromP3BoundaryCarryover"
                    : selectedLoadProductOverage > 0
                        ? "CountBasedFromP3LoadProductOverage"
                    : !loadCountMatchesMasterdata
                        ? "CountBasedFromP3LoadCountMismatch"
                        : "CountBasedFromP3Partial";
        var mode = isClean ? AICohortMatchingMode.Inferred : AICohortMatchingMode.Partial;
        var matchedBoxes = selectedWeights.Count;
        var matchedProducts = Math.Min(expectedMatchedProducts, matchedBoxes * productsPerBox);
        var explanation = isClean
            ? "Packaging is derived by count from P3 output and masterdata ProductsPerBox; selected box weights are the next expected boxes by run order. No time-window matching is used."
            : "Packaging is count-based from P3, but the packaging evidence is partial due to missing weights, boundary carryover, or load-count mismatch.";
        var limitations = new List<string>
        {
            "Packaging is derived from P3Count / masterdata ProductsPerBox, not from an independent time window.",
            "Box weight selection is chronological by expected box index within the run; there is still no per-bread or per-box product identity.",
            "Only complete boxes are used for average/min/underweight/giveaway calculations.",
            "Packaging mechanical reject value is unavailable in the current schema and remains null rather than a silent zero."
        };
        if (remainingLooseProducts > 0) limitations.Add("P3 count leaves loose products that do not close a full box in this 10-minute cohort; they are reported separately and not forced into a full box.");
        if (priorCarryoverProducts > 0) limitations.Add("The cohort starts in the middle of a packaging box based on cumulative P3 count; first selected box may contain carryover from the previous cohort.");
        if (missingBoxWeights > 0) limitations.Add("Not enough packaging weight events exist for the expected full boxes from this P3 cohort.");
        if (selectedLoadProductOverage > 0) limitations.Add("Selected packaging load/count records contain more products than the P3-derived complete boxes; packaging evidence is treated as partial.");
        if (selectedLoads.Count > 0 && !loadCountMatchesMasterdata) limitations.Add("Selected packaging load/count records do not consistently match masterdata ProductsPerBox.");

        var matchJson = AICohortJson.Json(new
        {
            status,
            mode = mode.ToString(),
            matching = "count_based_from_p3_products_per_box",
            p3Count,
            p3ProductsBeforeCohort,
            productsPerBox,
            expectedFullBoxCount,
            remainingLooseProducts,
            priorFullBoxOffset,
            priorCarryoverProducts,
            matchedProducts,
            matchedBoxes,
            weightCoveragePct = weightCoverage,
            loadCoveragePct = loadCoverage,
            packagingQualityScore,
            totals = new { totalLoadEventsInRun, totalWeightEventsInRun, selectedLoadProductTotal = loadProductTotal, expectedMatchedProducts, selectedLoadProductOverage },
            selectedWeights = selectedWeights.Select((x, i) => new { boxIndex = priorFullBoxOffset + i + 1, x.TsUtc, x.WeightG }),
            selectedLoads = selectedLoads.Select((x, i) => new { boxIndex = priorFullBoxOffset + i + 1, x.TsUtc, x.ProductsInBox, x.TargetProductsInBox }),
            pairs = selectedWeights.Select((x, i) => new { boxIndex = priorFullBoxOffset + i + 1, weightTsUtc = x.TsUtc, x.WeightG, load = i < selectedLoads.Count ? new { selectedLoads[i].TsUtc, selectedLoads[i].ProductsInBox, selectedLoads[i].TargetProductsInBox } : null }),
            missingBoxWeights,
            missingLoadRecords,
            boundary = new { hasBoundaryCarryover, priorCarryoverProducts, remainingLooseProducts },
            losses = new { giveawayKg, giveawayValue, underweightFullBoxLossKg = underKg, underweightFullBoxLossValue = underValue, packagingRejectValue, knownPackagingLossValue = knownLossValue, netPackagingLossValue = netValue, valueCompleteness },
            limitations
        });

        return new(matchedProducts, matchedBoxes, avgWeight, minWeight, underCount, underPct, giveawayKg, giveawayValue, underKg, underValue, packagingRejectValue, netValue, knownLossValue, valueCompleteness, mode, !isClean, estimatedReadyAt, status, explanation, matchJson);
    }

}

public sealed class AIRowBalanceAnalysisService
{
    public string Analyze(IReadOnlyCollection<MeasurementEvent> p1, IReadOnlyCollection<MeasurementEvent> p2, IReadOnlyCollection<MeasurementEvent> p3)
    {
        var source = p2.Any(x => x.PosInRow.HasValue || x.RowIndex.HasValue) ? p2 : p1;
        if (source.Count == 0 || !source.Any(x => x.PosInRow.HasValue || x.RowIndex.HasValue))
            return AICohortJson.Json(new { positions = 0, dominantPattern = "not_available", confidence = 0m, limitations = new[] { "RowIndex/PosInRow are missing for this cohort." } });

        var stats = source
            .GroupBy(x => new { Row = x.RowIndex ?? 0, Pos = x.PosInRow ?? 0 })
            .Where(g => g.Key.Row >= 0 && g.Key.Pos >= 0)
            .Select(g => new RowPositionStat(
                g.Key.Row,
                g.Key.Pos,
                $"R{g.Key.Row}:P{g.Key.Pos}",
                AICohortJson.Avg(g.Select(x => x.EstimatedWeightG)) ?? 0m,
                AICohortJson.Avg(g.Select(x => x.LengthMm)) ?? 0m,
                AICohortJson.Avg(g.Select(x => x.WidthMm)) ?? 0m,
                AICohortJson.Avg(g.Select(x => x.HeightMm)) ?? 0m,
                AICohortJson.Avg(g.Select(x => x.VolumeMm3)) ?? 0m,
                g.Count()))
            .OrderBy(x => x.RowIndex)
            .ThenBy(x => x.PosInRow)
            .ToList();
        if (stats.Count == 0)
            return AICohortJson.Json(new { positions = 0, dominantPattern = "not_available", confidence = 0m, limitations = new[] { "RowIndex/PosInRow values are present but not usable for row balance grouping." } });
        // Use dimensions/volume as the primary row-lane uniformity signal. Estimated weight is kept for audit only,
        // because density can be wrong and packaging accuracy is driven by real product dimensions.
        var global = AICohortJson.Avg(stats.Select(x => x.AverageVolumeMm3)) ?? 0m;
        var distinctPositions = stats.Select(x => x.PosInRow).Distinct().OrderBy(x => x).ToList();
        var n = distinctPositions.Count;
        var leftPos = distinctPositions.Take(Math.Max(1, n / 3)).ToHashSet();
        var midPos = distinctPositions.Skip(leftPos.Count).Take(Math.Max(1, n / 3)).ToHashSet();
        var rightPos = distinctPositions.Skip(leftPos.Count + midPos.Count).ToHashSet();
        if (rightPos.Count == 0) rightPos.Add(distinctPositions.Last());
        var left = stats.Where(x => leftPos.Contains(x.PosInRow)).ToList();
        var middle = stats.Where(x => midPos.Contains(x.PosInRow)).ToList();
        var right = stats.Where(x => rightPos.Contains(x.PosInRow)).ToList();
        decimal? leftAvg = AICohortJson.Avg(left.Select(x => x.AverageVolumeMm3));
        decimal? middleAvg = AICohortJson.Avg(middle.Select(x => x.AverageVolumeMm3));
        decimal? rightAvg = AICohortJson.Avg(right.Select(x => x.AverageVolumeMm3));
        var rowDeviation = global == 0m ? 0m : AICohortJson.Round2((stats.Max(x => x.AverageVolumeMm3) - stats.Min(x => x.AverageVolumeMm3)) / Math.Abs(global) * 100m);
        var dominant = "balanced_or_minor_variation";
        if (leftAvg.HasValue && middleAvg.HasValue && rightAvg.HasValue && global != 0m)
        {
            if (leftAvg.Value < ((middleAvg.Value + rightAvg.Value) / 2m) * 0.985m) dominant = "left_side_smaller";
            else if (rightAvg.Value < ((middleAvg.Value + leftAvg.Value) / 2m) * 0.985m) dominant = "right_side_smaller";
            else if (Math.Abs(leftAvg.Value - rightAvg.Value) / Math.Abs(global) > 0.015m) dominant = "left_to_right_drift";
        }
        var worst = stats.Select(x => new
            {
                coordinate = x.Coordinate,
                rowIndex = x.RowIndex,
                posInRow = x.PosInRow,
                averageLengthMm = x.AverageLengthMm,
                averageWidthMm = x.AverageWidthMm,
                averageHeightMm = x.AverageHeightMm,
                averageVolumeMm3 = x.AverageVolumeMm3,
                averageEstimatedWeightG = x.AverageEstimatedWeightG,
                deviationPct = global == 0m ? 0m : AICohortJson.Round2((x.AverageVolumeMm3 - global) / Math.Abs(global) * 100m),
                count = x.Count
            })
            .OrderByDescending(x => Math.Abs(x.deviationPct)).Take(5);
        var limitations = new List<string>();
        if (n < 3) limitations.Add("Less than 3 physical positions are available; left/middle/right zoning is approximate.");
        limitations.Add("Primary row/lane uniformity is based on dimensions/volume, not estimated weight, because density may be wrong and dimensional variation drives packaging giveaway/underweight risk.");
        if (p3.Any(x => !x.RowIndex.HasValue && !x.PosInRow.HasValue)) limitations.Add("P3 row impact is inferred because P3 has no strict row linkage after manual sorting.");
        return AICohortJson.Json(new
        {
            positions = stats.Count,
            physicalCoordinateGrouping = "RowIndex + PosInRow",
            left = Zone(left, leftAvg, global),
            middle = Zone(middle, middleAvg, global),
            right = Zone(right, rightAvg, global),
            worstPositions = worst,
            rowToRowDimensionDeviationPct = rowDeviation,
            rowToRowDeviationPct = rowDeviation,
            dominantPattern = dominant,
            dimensionUniformity = new
            {
                primaryMetric = "averageVolumeMm3_by_RowIndex_PosInRow",
                packagingImpact = "Large middle/side dimensional differences create mixed product sizes and can force packaging overweight giveaway or underweight full-box loss.",
                leftAverageVolumeMm3 = leftAvg,
                middleAverageVolumeMm3 = middleAvg,
                rightAverageVolumeMm3 = rightAvg,
                maxPositionVolumeDeviationPct = rowDeviation,
                requiresLateralCorrection = rowDeviation >= 1.5m || dominant != "balanced_or_minor_variation"
            },
            confidence = Math.Min(0.95m, 0.35m + Math.Min(0.30m, source.Count / 100m) + (p2.Count > 0 ? 0.20m : 0m)),
            confirmedAt = p2.Count > 0 ? new[] { "P1", "P2" } : new[] { "P1" },
            inferredAt = p3.Any(x => !x.RowIndex.HasValue && !x.PosInRow.HasValue) ? new[] { "P3" } : Array.Empty<string>(),
            limitations
        });
    }

    private sealed record RowPositionStat(int RowIndex, int PosInRow, string Coordinate, decimal AverageEstimatedWeightG, decimal AverageLengthMm, decimal AverageWidthMm, decimal AverageHeightMm, decimal AverageVolumeMm3, int Count);

    private static object Zone(IEnumerable<RowPositionStat> rows, decimal? avgVolume, decimal globalVolume)
    {
        var list = rows.ToList();
        return new
        {
            coordinates = list.Select(x => x.Coordinate).ToArray(),
            rows = list.Select(x => x.RowIndex).Distinct().OrderBy(x => x).ToArray(),
            positions = list.Select(x => x.PosInRow).Distinct().OrderBy(x => x).ToArray(),
            averageVolumeMm3 = avgVolume,
            averageLengthMm = AICohortJson.Avg(list.Select(x => x.AverageLengthMm)),
            averageWidthMm = AICohortJson.Avg(list.Select(x => x.AverageWidthMm)),
            averageHeightMm = AICohortJson.Avg(list.Select(x => x.AverageHeightMm)),
            averageEstimatedWeightG = AICohortJson.Avg(list.Select(x => x.AverageEstimatedWeightG)),
            deviationPct = avgVolume.HasValue && globalVolume != 0m ? AICohortJson.Round2((avgVolume.Value - globalVolume) / Math.Abs(globalVolume) * 100m) : (decimal?)null,
            count = list.Sum(x => x.Count)
        };
    }
}

public sealed class AICohortBenchmarkService
{
    private readonly AppDbContext _db;
    public AICohortBenchmarkService(AppDbContext db) => _db = db;

    public async Task<string> CompareAsync(AICohortFlowWindow current, Product product, CancellationToken ct)
    {
        var limits = product.ProcessLimits;
        var baseHistQuery = _db.AICohortFlowWindows.AsNoTracking()
            .Where(x => x.ProductId == current.ProductId && x.Id != current.Id && x.P1Count > 0);
        var totalCandidateCount = await baseHistQuery.CountAsync(ct);

        var histQuery = baseHistQuery.Where(x => x.IsMatured && !x.IsPartial && x.TrustRate >= 55m);
        if (current.RecipeId.HasValue)
            histQuery = histQuery.Where(x => x.RecipeId == current.RecipeId);
        if (!string.IsNullOrWhiteSpace(current.LineId))
            histQuery = histQuery.Where(x => x.LineId == current.LineId || x.LineId == null);

        var hist = await histQuery
            .OrderByDescending(x => x.BucketStartUtc)
            .Take(240)
            .ToListAsync(ct);

        var p1Tol = product.Tolerances.FirstOrDefault(x => x.Point == PointCode.P1);
        var p2Tol = product.Tolerances.FirstOrDefault(x => x.Point == PointCode.P2);
        var p3Tol = product.Tolerances.FirstOrDefault(x => x.Point == PointCode.P3);
        var stability = Stability(hist.Take(3).ToList(), current);
        var benchmarkQuality = BenchmarkQuality(hist.Count, totalCandidateCount);

        var capabilityRunIds = await _db.Runs.AsNoTracking()
            .Where(x => x.ProductId == current.ProductId)
            .OrderByDescending(x => x.StartUtc)
            .Select(x => x.Id)
            .Take(20)
            .ToListAsync(ct);
        var capBox = await CapabilityFromPackagingWeightsAsync(capabilityRunIds, limits?.PackAverageWeightMinG, limits?.PackAverageWeightMaxG, ct);
        var capP1 = await CapabilityFromMeasurementsAsync(capabilityRunIds, PointCode.P1, p1Tol?.WeightMinG, p1Tol?.WeightMaxG, ct);
        var capP2 = await CapabilityFromMeasurementsAsync(capabilityRunIds, PointCode.P2, p2Tol?.WeightMinG, p2Tol?.WeightMaxG, ct);
        var capP3 = await CapabilityFromMeasurementsAsync(capabilityRunIds, PointCode.P3, p3Tol?.WeightMinG, p3Tol?.WeightMaxG, ct);

        return AICohortJson.Json(new
        {
            historicalSampleCount = hist.Count,
            totalCandidateCount,
            filteredOutCount = Math.Max(0, totalCandidateCount - hist.Count),
            filterPolicy = new
            {
                sameProduct = true,
                sameRecipeWhenAvailable = current.RecipeId.HasValue,
                sameLineWhenAvailable = !string.IsNullOrWhiteSpace(current.LineId),
                requiresMature = true,
                excludesPartial = true,
                minimumTrustRate = 55
            },
            benchmarkQuality,
            metrics = new
            {
                producedProductsPerHour = Metric(current.ProducedProductsPerHour ?? current.ProductsPerHour, hist.Select(x => x.ProducedProductsPerHour ?? x.ProductsPerHour), limits?.ProductsPerHourTarget),
                p2ConfirmedProductsPerHour = Metric(current.P2ConfirmedProductsPerHour, hist.Select(x => x.P2ConfirmedProductsPerHour), limits?.ProductsPerHourTarget),
                visInspectedProductsPerHour = Metric(current.VisInspectedProductsPerHour, hist.Select(x => x.VisInspectedProductsPerHour), null),
                preManualSortSellableProductsPerHour = Metric(current.PreManualSortSellableProductsPerHour, hist.Select(x => x.PreManualSortSellableProductsPerHour), null),
                inferredP3OutputPerHour = Metric(current.InferredP3OutputPerHour, hist.Select(x => x.InferredP3OutputPerHour), null),
                inferredPackagedSellableProductsPerHour = Metric(current.InferredPackagedSellableProductsPerHour, hist.Select(x => x.InferredPackagedSellableProductsPerHour), null),
                productsPerHour = Metric(current.ProductsPerHour, hist.Select(x => x.ProductsPerHour), limits?.ProductsPerHourTarget),
                sellableProductsPerHour = Metric(current.SellableProductsPerHour, hist.Select(x => x.SellableProductsPerHour), limits?.ProductsPerHourTarget),
                visDefectRatePct = Metric(current.VisDefectRatePct, hist.Select(x => x.VisDefectRatePct), 0m),
                p3RejectRatePct = Metric(current.P3RejectRatePct, hist.Select(x => x.P3RejectRatePct), 0m),
                averageBoxWeightG = Metric(current.AverageBoxWeightG, hist.Select(x => x.AverageBoxWeightG), limits?.PackAverageWeightTargetG),
                underweightRiskPct = Metric(current.UnderweightRiskPct, hist.Select(x => x.UnderweightRiskPct), 0m),
                averageP1EstimatedWeightG = Metric(current.AverageP1EstimatedWeightG, hist.Select(x => x.AverageP1EstimatedWeightG), null),
                averageP2EstimatedWeightG = Metric(current.AverageP2EstimatedWeightG, hist.Select(x => x.AverageP2EstimatedWeightG), null),
                averageP3EstimatedWeightG = Metric(current.AverageP3EstimatedWeightG, hist.Select(x => x.AverageP3EstimatedWeightG), null)
            },
            rollingBaseline = new
            {
                last20 = Rolling(hist, current, 20),
                last40 = Rolling(hist, current, 40),
                last60 = Rolling(hist, current, 60),
                last80 = Rolling(hist, current, 80)
            },
            historicalBaseline = new
            {
                lastRunCount = hist.Select(x => x.RunId).Distinct().Take(10).Count(),
                lastCohortCount = hist.Count,
                preManualSortSellableProductsPerHour = Metric(current.PreManualSortSellableProductsPerHour, hist.Select(x => x.PreManualSortSellableProductsPerHour), null),
                inferredP3OutputPerHour = Metric(current.InferredP3OutputPerHour, hist.Select(x => x.InferredP3OutputPerHour), null),
                inferredPackagedSellableProductsPerHour = Metric(current.InferredPackagedSellableProductsPerHour, hist.Select(x => x.InferredPackagedSellableProductsPerHour), null),
                sellableProductsPerHour = Metric(current.SellableProductsPerHour, hist.Select(x => x.SellableProductsPerHour), limits?.ProductsPerHourTarget),
                netPackagingLossValue = Metric(current.NetPackagingLossValue, hist.Select(x => x.NetPackagingLossValue), 0m)
            },
            bestStableCohort = BestStable(hist),
            signalStability = stability,
            capability = new
            {
                note = "Cp/Cpk is calculated from raw individual measurements or raw box weights only. It is not calculated from cohort averages to avoid false precision.",
                boxWeightG = capBox,
                p1EstimatedWeightG = capP1,
                p2EstimatedWeightG = capP2,
                p3EstimatedWeightG = capP3
            },
            warnings = BenchmarkWarnings(hist.Count, totalCandidateCount, stability).ToArray(),
            advisoryOnly = true
        });
    }

    private async Task<object> CapabilityFromMeasurementsAsync(IReadOnlyCollection<Guid> runIds, PointCode point, decimal? lsl, decimal? usl, CancellationToken ct)
    {
        if (runIds.Count == 0) return Capability(Array.Empty<decimal?>(), lsl, usl, $"raw_{point}_measurements");
        var values = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => runIds.Contains(x.RunId) && x.Point == point)
            .OrderByDescending(x => x.TsUtc)
            .Select(x => (decimal?)x.EstimatedWeightG)
            .Take(1000)
            .ToListAsync(ct);
        return Capability(values, lsl, usl, $"raw_{point}_estimated_weight_measurements");
    }

    private async Task<object> CapabilityFromPackagingWeightsAsync(IReadOnlyCollection<Guid> runIds, decimal? lsl, decimal? usl, CancellationToken ct)
    {
        if (runIds.Count == 0) return Capability(Array.Empty<decimal?>(), lsl, usl, "raw_packaging_box_weights");
        var values = await _db.PackagingWeightEvents.AsNoTracking()
            .Where(x => runIds.Contains(x.RunId))
            .OrderByDescending(x => x.TsUtc)
            .Select(x => (decimal?)x.WeightG)
            .Take(1000)
            .ToListAsync(ct);
        return Capability(values, lsl, usl, "raw_packaging_box_weights");
    }

    private static object BenchmarkQuality(int sampleCount, int totalCandidateCount)
    {
        var grade = sampleCount >= 30 ? "high" : sampleCount >= 10 ? "medium" : sampleCount >= 5 ? "low" : "insufficient";
        return new
        {
            grade,
            usableMatureCohorts = sampleCount,
            totalCandidateCohorts = totalCandidateCount,
            excludedCohorts = Math.Max(0, totalCandidateCount - sampleCount),
            explanation = grade == "insufficient"
                ? "Benchmark sample is too small after filtering partial/low-trust cohorts; do not use it for aggressive recommendations."
                : "Benchmark is based only on mature, non-partial, sufficiently trusted cohorts."
        };
    }

    private static object Rolling(IReadOnlyCollection<AICohortFlowWindow> hist, AICohortFlowWindow current, int minutes)
    {
        var from = current.BucketEndUtc.AddMinutes(-minutes);
        var sample = hist.Where(x => x.BucketEndUtc >= from && x.BucketEndUtc < current.BucketEndUtc).ToList();
        return new
        {
            minutes,
            sampleCount = sample.Count,
            producedProductsPerHour = Metric(current.ProducedProductsPerHour ?? current.ProductsPerHour, sample.Select(x => x.ProducedProductsPerHour ?? x.ProductsPerHour), null),
            preManualSortSellableProductsPerHour = Metric(current.PreManualSortSellableProductsPerHour, sample.Select(x => x.PreManualSortSellableProductsPerHour), null),
            inferredP3OutputPerHour = Metric(current.InferredP3OutputPerHour, sample.Select(x => x.InferredP3OutputPerHour), null),
            inferredPackagedSellableProductsPerHour = Metric(current.InferredPackagedSellableProductsPerHour, sample.Select(x => x.InferredPackagedSellableProductsPerHour), null),
            productsPerHour = Metric(current.ProductsPerHour, sample.Select(x => x.ProductsPerHour), null),
            sellableProductsPerHour = Metric(current.SellableProductsPerHour, sample.Select(x => x.SellableProductsPerHour), null),
            visDefectRatePct = Metric(current.VisDefectRatePct, sample.Select(x => x.VisDefectRatePct), null),
            averageBoxWeightG = Metric(current.AverageBoxWeightG, sample.Select(x => x.AverageBoxWeightG), null),
            underweightRiskPct = Metric(current.UnderweightRiskPct, sample.Select(x => x.UnderweightRiskPct), null),
            p3RejectRatePct = Metric(current.P3RejectRatePct, sample.Select(x => x.P3RejectRatePct), null),
            netPackagingLossValue = Metric(current.NetPackagingLossValue, sample.Select(x => x.NetPackagingLossValue), null)
        };
    }

    private static object? BestStable(IEnumerable<AICohortFlowWindow> hist)
    {
        return hist.Where(x => x.TrustRate >= 70m && x.IsMatured && !x.IsPartial)
            .OrderBy(x => x.NetPackagingLossValue ?? decimal.MaxValue)
            .ThenBy(x => x.UnderweightRiskPct ?? decimal.MaxValue)
            .ThenByDescending(x => x.SellableProductsPerHour ?? 0m)
            .Select(x => new
            {
                x.Id,
                x.BucketStartUtc,
                x.BucketEndUtc,
                x.SellableProductsPerHour,
                x.VisDefectRatePct,
                x.P3RejectRatePct,
                x.AverageBoxWeightG,
                x.UnderweightRiskPct,
                x.NetPackagingLossValue,
                x.TrustRate
            })
            .FirstOrDefault();
    }

    private sealed record StabilityResult(bool IsStable, decimal? SellableProductsPerHourCvPct, decimal? VisDefectRateStdDev, decimal? AverageBoxWeightCvPct, decimal? UnderweightRiskStdDev, decimal? P3RejectRateStdDev, int SampleCount, string Explanation);

    private static StabilityResult Stability(IReadOnlyCollection<AICohortFlowWindow> recent, AICohortFlowWindow current)
    {
        var sellable = Values(recent.Select(x => x.SellableProductsPerHour).Append(current.SellableProductsPerHour));
        var defects = Values(recent.Select(x => x.VisDefectRatePct).Append(current.VisDefectRatePct));
        var box = Values(recent.Select(x => x.AverageBoxWeightG).Append(current.AverageBoxWeightG));
        var under = Values(recent.Select(x => x.UnderweightRiskPct).Append(current.UnderweightRiskPct));
        var p3Reject = Values(recent.Select(x => x.P3RejectRatePct).Append(current.P3RejectRatePct));
        var sampleCount = new[] { sellable.Count, defects.Count, box.Count, under.Count, p3Reject.Count }.Max();
        if (sampleCount < 3) return new(false, null, null, null, null, null, sampleCount, "Need at least 3 mature trusted cohorts for stability scoring.");
        var sellableCv = CoeffVar(sellable);
        var defectStd = Std(defects);
        var boxCv = CoeffVar(box);
        var underStd = Std(under);
        var p3Std = Std(p3Reject);
        var stable = sellableCv <= 7.5m && defectStd <= 2.0m && boxCv <= 1.5m && underStd <= 0.75m && p3Std <= 1.5m;
        return new(stable, sellableCv, AICohortJson.Round3(defectStd), boxCv, AICohortJson.Round3(underStd), AICohortJson.Round3(p3Std), sampleCount, stable ? "Latest mature trusted cohorts are stable enough for cautious comparison." : "Latest mature trusted cohorts show instability in throughput, defects, box weight, underweight risk, or P3 rejects; advice should be conservative.");
    }

    private static IEnumerable<string> BenchmarkWarnings(int sampleCount, int totalCandidateCount, StabilityResult stability)
    {
        if (!stability.IsStable) yield return "unstable_signal: Signal is unstable across latest mature trusted cohorts; avoid aggressive recommendations based on one cohort.";
        if (sampleCount < 5) yield return "low_benchmark_quality: Historical usable cohort sample is small after filtering partial/low-trust cohorts.";
        if (totalCandidateCount > sampleCount) yield return "baseline_filtered: Partial or low-trust historical cohorts were excluded from the benchmark baseline.";
    }

    private static object Metric(decimal? current, IEnumerable<decimal?> values, decimal? target)
    {
        var v = Values(values).OrderBy(x => x).ToList();
        return new
        {
            current,
            target,
            deltaToTarget = current.HasValue && target.HasValue ? AICohortJson.Round3(current.Value - target.Value) : (decimal?)null,
            deltaToTargetPct = current.HasValue && target.HasValue && target.Value != 0m ? AICohortJson.Round2((current.Value - target.Value) / Math.Abs(target.Value) * 100m) : (decimal?)null,
            sampleCount = v.Count,
            mean = AICohortJson.Avg(v),
            median = Percentile(v, 0.50m),
            p10 = Percentile(v, 0.10m),
            p25 = Percentile(v, 0.25m),
            p75 = Percentile(v, 0.75m),
            p90 = Percentile(v, 0.90m),
            stdDev = AICohortJson.Round3(Std(v)),
            coefficientOfVariationPct = CoeffVar(v),
            min = v.Count > 0 ? v.First() : (decimal?)null,
            max = v.Count > 0 ? v.Last() : (decimal?)null
        };
    }

    private static object Capability(IEnumerable<decimal?> values, decimal? lsl, decimal? usl, string source)
    {
        var v = Values(values).ToList();
        if (v.Count < 30 || !lsl.HasValue || !usl.HasValue || usl <= lsl)
            return new { available = false, source, sampleCount = v.Count, reason = "Need at least 30 raw observations and valid LSL/USL from masterdata." };
        var mean = v.Average();
        var std = Std(v);
        if (std <= 0m) return new { available = false, source, sampleCount = v.Count, reason = "Standard deviation is zero." };
        return new
        {
            available = true,
            source,
            sampleCount = v.Count,
            lsl,
            usl,
            mean = AICohortJson.Round3(mean),
            stdDev = AICohortJson.Round3(std),
            cp = AICohortJson.Round3((usl.Value - lsl.Value) / (6m * std)),
            cpk = AICohortJson.Round3(Math.Min((usl.Value - mean) / (3m * std), (mean - lsl.Value) / (3m * std)))
        };
    }

    private static List<decimal> Values(IEnumerable<decimal?> values) => values.Where(x => x.HasValue).Select(x => x!.Value).ToList();

    private static decimal? Percentile(IReadOnlyList<decimal> sorted, decimal p)
    {
        if (sorted.Count == 0) return null;
        if (sorted.Count == 1) return sorted[0];
        var rank = (sorted.Count - 1) * (double)p;
        var lo = (int)Math.Floor(rank);
        var hi = (int)Math.Ceiling(rank);
        var w = (decimal)(rank - lo);
        return AICohortJson.Round3(sorted[lo] + (sorted[hi] - sorted[lo]) * w);
    }

    private static decimal Std(IReadOnlyList<decimal> v)
    {
        if (v.Count < 2) return 0m;
        var mean = v.Average();
        return (decimal)Math.Sqrt(v.Sum(x => (double)((x - mean) * (x - mean))) / (v.Count - 1));
    }

    private static decimal CoeffVar(IReadOnlyList<decimal> v)
    {
        var mean = v.Count == 0 ? 0m : v.Average();
        return mean == 0m ? 0m : AICohortJson.Round2(Math.Abs(Std(v) / mean) * 100m);
    }
}

public sealed class AICohortFlowWindowService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly AIPackagingCohortMatcherService _packaging;
    private readonly AIRowBalanceAnalysisService _rows;
    private readonly AICohortBenchmarkService _benchmarks;
    private readonly AIFineTunePredictionService _prediction;

    public AICohortFlowWindowService(AppDbContext db, IConfiguration configuration, AIPackagingCohortMatcherService packaging, AIRowBalanceAnalysisService rows, AICohortBenchmarkService benchmarks, AIFineTunePredictionService prediction)
    {
        _db = db; _configuration = configuration; _packaging = packaging; _rows = rows; _benchmarks = benchmarks; _prediction = prediction;
    }

    public async Task<object> CreateOrUpdateLatest20Async(AICohortReviewRequest req, CancellationToken ct)
    {
        var run = req.RunId.HasValue
            ? await _db.Runs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.RunId.Value, ct)
            : await _db.Runs.AsNoTracking().OrderByDescending(x => x.Status == RunStatus.Running).ThenByDescending(x => x.Status == RunStatus.Draining).ThenByDescending(x => x.StartUtc).FirstOrDefaultAsync(ct);
        if (run == null) return new { status = "no_run", message = "No run was found for AI cohort review." };

        var nowUtc = req.NowUtc ?? DateTime.UtcNow;
        var minutes = _configuration.GetValue<int?>("Advisor:Cohort:WindowMinutes") ?? 10;
        var bucketSnapMinutes = _configuration.GetValue<int?>("Advisor:Cohort:BucketSnapMinutes") ?? 1;
        var end = AICohortJson.SnapDownUtc(nowUtc, bucketSnapMinutes);
        var start = end.AddMinutes(-minutes);
        return await CreateOrUpdateWindowForRunAsync(run, start, end, minutes, nowUtc, ct);
    }

    public async Task<object> RefreshPartialCohortsAsync(AICohortMatureRefreshRequest req, CancellationToken ct)
    {
        var nowUtc = req.NowUtc ?? DateTime.UtcNow;
        var maxWindows = Math.Min(50, Math.Max(1, req.MaxWindows));
        var query = _db.AICohortFlowWindows.AsNoTracking()
            .Where(x => x.IsPartial || !x.IsMatured);
        if (req.RunId.HasValue) query = query.Where(x => x.RunId == req.RunId.Value);
        if (!req.IncludeNotReady)
            query = query.Where(x => !x.ExpectedDownstreamReadyAtUtc.HasValue || x.ExpectedDownstreamReadyAtUtc.Value <= nowUtc);

        var windows = await query
            .OrderByDescending(x => x.BucketEndUtc)
            .Take(maxWindows)
            .ToListAsync(ct);

        var refreshed = new List<object>();
        foreach (var window in windows)
        {
            var run = await _db.Runs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == window.RunId, ct);
            if (run == null)
            {
                refreshed.Add(new { window.Id, status = "run_missing", window.BucketStartUtc, window.BucketEndUtc });
                continue;
            }
            var result = await CreateOrUpdateWindowForRunAsync(run, window.BucketStartUtc, window.BucketEndUtc, window.WindowMinutes <= 0 ? 10 : window.WindowMinutes, nowUtc, ct);
            refreshed.Add(new { window.Id, window.BucketStartUtc, window.BucketEndUtc, status = "refreshed", result });
        }

        return new
        {
            status = "refresh_complete",
            advisoryOnly = true,
            refreshedCount = refreshed.Count,
            refreshed,
            boundary = "Refresh recalculates AI analysis records only. It does not write PLC, SCADA, HMI, recipes, machines, or production settings."
        };
    }

    private async Task<object> CreateOrUpdateWindowForRunAsync(Run run, DateTime start, DateTime end, int minutes, DateTime nowUtc, CancellationToken ct)
    {
        var p1 = await _db.MeasurementEvents.AsNoTracking().Where(x => x.RunId == run.Id && x.Point == PointCode.P1 && x.TsUtc >= start && x.TsUtc < end).OrderBy(x => x.PieceSeqIndex).ToListAsync(ct);
        if (p1.Count == 0) return new { status = "no_p1_data", runId = run.Id, bucketStartUtc = start, bucketEndUtc = end, message = "No P1 pieces were found in the last 10 minutes; a physical cohort cannot be created." };

        var product = await _db.Products.AsNoTracking().Include(x => x.ProcessLimits).Include(x => x.Tolerances).Include(x => x.Recipes).FirstAsync(x => x.Id == run.ProductId, ct);
        var currentRecipe = product.Recipes.FirstOrDefault(x => x.IsCurrent);
        var sequencedP1 = p1.Where(x => x.PieceSeqIndex > 0).ToList();
        var sequenceCoveragePct = p1.Count == 0 ? 0m : AICohortJson.Round2(sequencedP1.Count / (decimal)p1.Count * 100m);
        var p1SeqList = sequencedP1.Select(x => x.PieceSeqIndex).Distinct().OrderBy(x => x).ToList();
        var sequenceUsable = p1SeqList.Count > 0 && sequenceCoveragePct >= 80m;
        int? seqStart = sequenceUsable ? p1SeqList.Min() : null;
        int? seqEnd = sequenceUsable ? p1SeqList.Max() : null;
        var dataQuality = DataQuality(p1, sequenceUsable, seqStart, seqEnd);
        var p1Cohort = sequenceUsable ? DeduplicateMeasurementsByPieceSeq(p1) : p1.ToList();
        var p2Raw = sequenceUsable
            ? await _db.MeasurementEvents.AsNoTracking().Where(x => x.RunId == run.Id && x.Point == PointCode.P2 && p1SeqList.Contains(x.PieceSeqIndex)).OrderBy(x => x.PieceSeqIndex).ThenBy(x => x.TsUtc).ToListAsync(ct)
            : new List<MeasurementEvent>();
        var p2 = DeduplicateMeasurementsByPieceSeq(p2Raw);
        var p1PhysicalCount = p1Cohort.Count;

        // Real line model accepted for this bakery line:
        // P1 -> P2 preserves physical layout and can be checked one-to-one.
        // After P2, VIS/VIES receives the same product flow very quickly but in shuffled order.
        // No products are expected to be lost before VIS, so VIS is evaluated as a short
        // delayed 10-minute cohort by time/count, not by exact physical identity.
        // P3 is also time-window inferred after VIS/manual sorting; fewer products at P3
        // are expected because manual sorting can remove products.
        var downstreamIdentityModel = "P1_P2_STRICT__VIS_TIME_COUNT__P3_TIME_COUNT_AFTER_MANUAL_SORT__PACKAGING_COUNT_FROM_P3_PRODUCTS_PER_BOX";
        var visDelayMinutes = _configuration.GetValue<int?>("Advisor:Cohort:P1ToVisDelayMinutes") ?? 7;
        var visSearchMinutes = _configuration.GetValue<int?>("Advisor:Cohort:VisSearchWindowMinutes") ?? 10;
        var visStart = start.AddMinutes(visDelayMinutes);
        var visEnd = end.AddMinutes(visDelayMinutes).AddMinutes(visSearchMinutes);
        var vis = await _db.VisualDefectEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= visStart && x.TsUtc < visEnd)
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);
        var visMatchingMode = "time_count_cohort_fast_flow";
        var visCoveragePct = AICohortJson.Pct(CountDistinctVisProducts(vis), p1PhysicalCount) ?? 0m;
        if (vis.Count == 0)
            dataQuality = AddQualityWarning(dataQuality, "VIS/VIES has no observations in the delayed cohort window; review is allowed but downstream defect evidence is missing.");
        else if (visCoveragePct < (_configuration.GetValue<decimal?>("Advisor:Cohort:MinimumVisCoveragePctForGoodQuality") ?? 70m))
            dataQuality = AddQualityWarning(dataQuality, $"VIS/VIES product count is lower than expected for the P1/P2 10-minute cohort ({visCoveragePct:0.#}% coverage). Treat VIS conclusions as lower trust.");

        dataQuality = AddDownstreamSequenceQuality(dataQuality, p2Raw, Array.Empty<MeasurementEvent>(), vis);

        var visToP3DelayMinutes = product.VisToP3Minutes ?? (_configuration.GetValue<int?>("Advisor:Cohort:VisToP3DelayMinutes") ?? (_configuration.GetValue<int?>("Advisor:Cohort:P1ToP3DelayMinutes") ?? 25));
        var p3DelayMinutes = visDelayMinutes + visToP3DelayMinutes;
        var p3SearchMinutes = _configuration.GetValue<int?>("Advisor:Cohort:P3SearchWindowMinutes") ?? 10;
        var p3Start = start.AddMinutes(p3DelayMinutes);
        var p3End = end.AddMinutes(p3DelayMinutes).AddMinutes(p3SearchMinutes);
        var p3ExpectedWindowStart = p3Start;
        var p3ExpectedWindowEnd = p3End;
        var p3 = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.Point == PointCode.P3 && x.TsUtc >= p3ExpectedWindowStart && x.TsUtc < p3ExpectedWindowEnd)
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);
        var p3Mode = p3.Count > 0 ? AICohortMatchingMode.Inferred : AICohortMatchingMode.NotAvailable;
        var p3Inference = EvaluateP3Inference(p3, p1PhysicalCount, CountDistinctVisProducts(vis), p3ExpectedWindowStart, p3ExpectedWindowEnd);
        if (p3Inference.IsContaminated)
            dataQuality = AddQualityWarning(dataQuality, "P3 inferred window appears contaminated or overlapping because observed P3 count is above the plausible upstream count.");
        if (p3Inference.IsAmbiguous && !p3Inference.IsContaminated)
            dataQuality = AddQualityWarning(dataQuality, "P3 inferred window is plausible only with reduced confidence; downstream P3 evidence remains time-window inferred after manual sorting.");

        var rowBalancePreviewForProcess = _rows.Analyze(p1Cohort, p2, p3);
        var p2DimensionalVariation = RowLaneBlocksPackagingOptimization(rowBalancePreviewForProcess);
        var visLossOrDefects = (visCoveragePct < 95m) || (CountDistinctDefectiveVisProducts(vis) > 0);
        var p3DimensionalOrSortLoss = p3Inference.IsAmbiguous || p3Inference.IsContaminated || (p3.Count > 0 && CountP3Rejects(p3, product.Tolerances.FirstOrDefault(x => x.Point == PointCode.P3)) > 0);
        var processContext = await BuildProcessContextAsync(run.Id, product.ProcessLimits, start, end, visStart, visEnd, p3ExpectedWindowStart, p3ExpectedWindowEnd, p1Cohort, p2, p2DimensionalVariation, visLossOrDefects, p3DimensionalOrSortLoss, ct);
        if (processContext.HasSevereOutOfRange)
            dataQuality = AddQualityWarning(dataQuality, "Process/environment telemetry has out-of-range values in this cohort window; use it as possible root-cause evidence only when it coincides with real dimensional, VIS/P3, productivity, or packaging loss.");
        else if (!processContext.HasTelemetry)
            dataQuality = AddQualityWarning(dataQuality, "Process/environment telemetry is missing for this cohort; proofer, oven, ambient, humidity, and dough-temperature influence cannot be evaluated.");

        if (p3.Count > 0) { p3Start = p3.Min(x => x.TsUtc); p3End = p3.Max(x => x.TsUtc); }
        var p3ProductsBeforeCohort = await _db.MeasurementEvents.AsNoTracking()
            .CountAsync(x => x.RunId == run.Id && x.Point == PointCode.P3 && x.TsUtc < p3ExpectedWindowStart, ct);

        var pack = await _packaging.MatchAsync(run, product, product.ProcessLimits, p3Start, p3End, p3.Count, p3ProductsBeforeCohort, ct);
        var p3Tol = product.Tolerances.FirstOrDefault(x => x.Point == PointCode.P3);
        var p3Rejects = CountP3Rejects(p3, p3Tol);
        var visProductCount = CountDistinctVisProducts(vis);
        var visDefects = CountDistinctDefectiveVisProducts(vis);
        var interval = Math.Max(1m, (decimal)(end - start).TotalMinutes);
        // Step 4 output split: after VIS/manual sorting, there is no single exact final
        // sellable/hour KPI. Keep legacy fields for compatibility, but persist explicit
        // stage-specific KPIs so operators do not read upstream P1 output as final packaged output.
        var producedProductsPerHour = AICohortJson.Round2(p1PhysicalCount / interval * 60m);
        var p2ConfirmedProductsPerHour = AICohortJson.Round2(p2.Count / interval * 60m);
        var visInspectedProductsPerHour = AICohortJson.Round2(visProductCount / interval * 60m);
        var preManualBaseCount = p2.Count > 0 ? p2.Count : p1PhysicalCount;
        var preManualSortSellableCount = Math.Max(0, preManualBaseCount - Math.Min(visDefects, preManualBaseCount));
        var preManualSortSellableProductsPerHour = AICohortJson.Round2(preManualSortSellableCount / interval * 60m);
        var manualSortReferenceCount = visProductCount > 0 ? Math.Min(preManualBaseCount, visProductCount) : preManualBaseCount;
        int? manualSortLossEstimate = p3.Count > 0 && !p3Inference.IsContaminated ? Math.Max(0, manualSortReferenceCount - p3.Count) : null;
        decimal? manualSortLossPct = manualSortLossEstimate.HasValue && manualSortReferenceCount > 0
            ? AICohortJson.Round2(manualSortLossEstimate.Value / (decimal)manualSortReferenceCount * 100m)
            : null;
        var p3ObservationMinutes = Math.Max(1m, (decimal)(p3ExpectedWindowEnd - p3ExpectedWindowStart).TotalMinutes);
        decimal? inferredP3OutputProductsPerHour = p3.Count > 0 && !p3Inference.IsContaminated
            ? AICohortJson.Round2(p3.Count / p3ObservationMinutes * 60m)
            : null;
        decimal? inferredPackagedSellableProductsPerHour = pack.MatchedProductCount > 0 && !p3Inference.IsContaminated
            ? AICohortJson.Round2(pack.MatchedProductCount / interval * 60m)
            : null;
        var pph = producedProductsPerHour;
        var sellablePph = inferredPackagedSellableProductsPerHour ?? inferredP3OutputProductsPerHour ?? preManualSortSellableProductsPerHour;
        var completeness = Completeness(p1PhysicalCount, p2.Count, visProductCount, p3.Count, pack.MatchedBoxCount);
        var partial = !sequenceUsable || dataQuality.HasSequenceGap || dataQuality.HasDuplicateSequences || dataQuality.HasOutOfOrderTimestamps || p2.Count < p1PhysicalCount || visProductCount == 0 || p3.Count == 0 || p3Inference.IsAmbiguous || p3Inference.IsContaminated || pack.IsPartial;
        var matured = pack.ExpectedDownstreamReadyAtUtc.HasValue && pack.ExpectedDownstreamReadyAtUtc.Value <= nowUtc && !partial && p3.Count > 0;
        var recentCohorts = await _db.AICohortFlowWindows.AsNoTracking()
            .Where(x => x.ProductId == run.ProductId && x.BucketEndUtc < end)
            .OrderByDescending(x => x.BucketEndUtc)
            .Take(3)
            .ToListAsync(ct);
        var firstP1Utc = p1.Min(x => x.TsUtc);
        var trust = Trust(completeness, p3Mode, p1PhysicalCount, p2.Count, visProductCount, p3.Count, p3Inference, pack, matured, product.ProcessLimits, recentCohorts, nowUtc, firstP1Utc, pack.ExpectedDownstreamReadyAtUtc, dataQuality, processContext);

        var existing = await _db.AICohortFlowWindows.FirstOrDefaultAsync(x => x.RunId == run.Id && x.BucketStartUtc == start && x.BucketEndUtc == end, ct);
        var c = existing ?? new AICohortFlowWindow { Id = Guid.NewGuid(), RunId = run.Id, ProductId = run.ProductId, BucketStartUtc = start, BucketEndUtc = end, Source = "ai-cohort-flow" };
        c.ProductId = run.ProductId; c.RecipeId = currentRecipe?.Id; c.RecipeVersion = currentRecipe?.Version.ToString(); c.LineId = run.LineId; c.ShiftCode = await ResolveShiftCodeAsync(start, ct); c.WindowMinutes = minutes;
        c.PieceSeqStart = seqStart; c.PieceSeqEnd = seqEnd; c.P1Count = p1PhysicalCount; c.P2Count = p2.Count; c.VisTotalCount = visProductCount; c.VisDefectCount = visDefects; c.VisDefectRatePct = AICohortJson.Pct(visDefects, p1PhysicalCount);
        c.P3Count = p3.Count; c.P3RejectCount = p3Rejects; c.P3RejectRatePct = AICohortJson.Pct(p3Rejects, p3.Count); c.PackagingMatchedProductCount = pack.MatchedProductCount; c.PackagingMatchedBoxCount = pack.MatchedBoxCount;
        FillAverages(c, p1Cohort, p2, p3); c.AverageBoxWeightG = pack.AverageBoxWeightG; c.MinimumBoxWeightG = pack.MinimumBoxWeightG; c.UnderweightBoxCount = pack.UnderweightBoxCount; c.UnderweightRiskPct = pack.UnderweightRiskPct;
        c.GiveawayKg = pack.GiveawayKg; c.GiveawayValue = pack.GiveawayValue; c.UnderweightFullBoxLossKg = pack.UnderweightFullBoxLossKg; c.UnderweightFullBoxLossValue = pack.UnderweightFullBoxLossValue; c.PackagingRejectValue = pack.PackagingRejectValue; c.NetPackagingLossValue = pack.NetPackagingLossValue; c.KnownPackagingLossValue = pack.KnownPackagingLossValue; c.PackagingLossValueCompleteness = pack.PackagingLossValueCompleteness;
        c.ProductsPerHour = pph; c.SellableProductsPerHour = sellablePph;
        c.ProducedProductsPerHour = producedProductsPerHour; c.P2ConfirmedProductsPerHour = p2ConfirmedProductsPerHour; c.VisInspectedProductsPerHour = visInspectedProductsPerHour;
        c.PreManualSortSellableProductsPerHour = preManualSortSellableProductsPerHour; c.ManualSortLossEstimate = manualSortLossEstimate; c.ManualSortLossPct = manualSortLossPct;
        c.InferredP3OutputPerHour = inferredP3OutputProductsPerHour; c.InferredPackagedSellableProductsPerHour = inferredPackagedSellableProductsPerHour;
        c.DataCompletenessScore = completeness; c.TrustRate = trust.Rate; c.TrustExplanation = trust.Explanation; c.MatchingMode = WeakestMatchingMode(p3Mode, pack.MatchingMode);
        c.IsMatured = matured; c.IsPartial = partial; c.ExpectedDownstreamReadyAtUtc = pack.ExpectedDownstreamReadyAtUtc;
        var rowBalanceJson = _rows.Analyze(p1Cohort, p2, p3);
        c.RowBalanceJson = rowBalanceJson;
        c.PackagingMatchJson = pack.MatchJson;
        c.EvidenceJson = Evidence(p1Cohort, p2, vis, visMatchingMode, visCoveragePct, downstreamIdentityModel, visStart, visEnd, p3, p3Tol, p3ExpectedWindowStart, p3ExpectedWindowEnd, p3Start, p3End, p3Mode, p3Inference, pack, product.ProcessLimits, trust, dataQuality, processContext, new
        {
            producedProductsPerHour,
            p2ConfirmedProductsPerHour,
            visInspectedProductsPerHour,
            preManualSortSellableProductsPerHour,
            preManualSortSellableCount,
            manualSortReferenceCount,
            manualSortLossEstimate,
            manualSortLossPct,
            inferredP3OutputProductsPerHour,
            inferredPackagedSellableProductsPerHour,
            legacyProductsPerHour = pph,
            legacySellableProductsPerHour = sellablePph,
            finalSellableOutputIsInferred = true,
            explanation = "Produced/hour is measured at P1. Pre-manual-sort sellable is P2/VIS based. P3 and packaged sellable/hour are inferred downstream after manual sorting, not exact product traceability."
        });
        c.BenchmarkComparisonJson = await _benchmarks.CompareAsync(c, product, ct);
        var decision = DecisionPriority(c, product.ProcessLimits, rowBalanceJson, c.EvidenceJson, c.PackagingMatchJson, processContext.Json);
        c.DominantProblemCode = decision.Code;
        c.DominantProblemSummary = decision.Summary;
        c.DecisionPriorityJson = decision.Json;
        c.DominantPriority = decision.Code;
        c.RequiresMoreEvidence = trust.Rate < 60m || partial || p3Inference.BlocksAdvice || pack.IsPartial;
        c.BlocksActionableRecommendation = c.RequiresMoreEvidence || DecisionBlocksPackagingOptimization(c);
        c.HumanReviewRequired = true;
        c.ReliabilityStatus = c.RequiresMoreEvidence ? "NeedsMoreEvidence" : c.BlocksActionableRecommendation ? "HumanReviewRequired" : "CohortEvidenceReadyForReview";
        c.BenchmarkGateStatus = SignalStability(c).IsStable ? "stable_signal" : "signal_unstable_or_benchmark_not_ready";
        c.DataQualityStatus = dataQuality.Warnings.Length > 0 || partial ? "warnings_or_partial" : "sufficient";
        c.DecisionPolicyStatus = c.BlocksActionableRecommendation ? "PackagingOptimizationBlockedByPriority" : "AdvisoryOnlyHumanApprovalRequired";
        c.NoAdviceReasonCode = c.RequiresMoreEvidence ? "cohort_evidence_incomplete_or_low_trust" : DecisionBlocksPackagingOptimization(c) ? "dominant_upstream_issue_blocks_packaging_target_change" : null;
        c.AlertJson = Alerts(c, product.ProcessLimits, rowBalanceJson, c.BenchmarkComparisonJson);
        c.PredictionJson = PredictionSnapshot(c, trust, pack, p3Mode, p3Inference);
        c.UpdatedAtUtc = DateTime.UtcNow;
        var status = existing == null ? "created" : "updated";
        if (existing == null) _db.AICohortFlowWindows.Add(c);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (existing == null)
        {
            // Step 3 hardening: two operators can click Review at the same time.
            // The DB unique key is the final guard; on a race, reload the row and
            // return it instead of surfacing a 500 to the factory-floor UI.
            _db.Entry(c).State = EntityState.Detached;
            c = await _db.AICohortFlowWindows.FirstAsync(x => x.RunId == run.Id && x.BucketStartUtc == start && x.BucketEndUtc == end, ct);
            status = "updated_after_concurrent_create";
        }

        var existingMatches = await _db.AICohortPackagingMatches.Where(x => x.CohortFlowWindowId == c.Id).ToListAsync(ct);
        var nextAttemptNo = existingMatches.Count == 0 ? 1 : existingMatches.Max(x => x.AttemptNo) + 1;
        foreach (var previous in existingMatches.Where(x => x.IsCurrent))
        {
            previous.IsCurrent = false;
            previous.SupersededAtUtc = DateTime.UtcNow;
            previous.UpdatedAtUtc = DateTime.UtcNow;
        }
        _db.AICohortPackagingMatches.Add(new AICohortPackagingMatch { CohortFlowWindowId = c.Id, RunId = run.Id, ProductId = run.ProductId, AttemptNo = nextAttemptNo, IsCurrent = true, EstimatedPackagingStartUtc = p3Start, EstimatedPackagingEndUtc = pack.ExpectedDownstreamReadyAtUtc ?? p3End, SourceP3Count = p3.Count, MatchedProductCount = pack.MatchedProductCount, MatchedBoxCount = pack.MatchedBoxCount, CoveragePct = p3.Count == 0 ? 0m : Math.Min(100m, AICohortJson.Round2(pack.MatchedProductCount / (decimal)p3.Count * 100m)), MatchingMode = pack.MatchingMode, PackagingStatus = pack.PackagingStatus, Explanation = pack.Explanation, MatchJson = pack.MatchJson, Source = "ai-cohort-flow" });
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent refresh may win the single-row packaging-match upsert.
            // Keep the cohort result available; the explicit unique index prevents
            // duplicate audit rows and a later refresh can reconcile the match row.
            status = status == "created" ? "created_packaging_match_race_recovered" : status + "_packaging_match_race_recovered";
        }
        return new { status, advisoryOnly = true, cohort = c, concurrencySafe = true };
        }

    public async Task<object> GetSummaryAsync(CancellationToken ct)
    {
        var latest = await _db.AICohortFlowWindows.AsNoTracking().OrderByDescending(x => x.BucketEndUtc).FirstOrDefaultAsync(ct);
        var latestPartial = await _db.AICohortFlowWindows.AsNoTracking().Where(x => x.IsPartial || !x.IsMatured).OrderByDescending(x => x.BucketEndUtc).FirstOrDefaultAsync(ct);
        var latestMature = await _db.AICohortFlowWindows.AsNoTracking().Where(x => x.IsMatured && !x.IsPartial).OrderByDescending(x => x.BucketEndUtc).FirstOrDefaultAsync(ct);
        var latestReviewReady = await _db.AICohortFlowWindows.AsNoTracking().Where(x => x.IsMatured && !x.IsPartial && x.TrustRate >= 55m).OrderByDescending(x => x.BucketEndUtc).FirstOrDefaultAsync(ct);
        var latestFineTuneReady = _prediction.AllowsConservativeAdviceWithInferredP3 ? latestReviewReady : null;
        var lowTrustCount = await _db.AICohortFlowWindows.CountAsync(x => x.TrustRate < 40m, ct);
        var unstableCount = await _db.AICohortFlowWindows.CountAsync(x => x.BenchmarkGateStatus == "signal_unstable_or_benchmark_not_ready", ct);
        var dataQualityWarningCount = await _db.AICohortFlowWindows.CountAsync(x => x.DataQualityStatus == "warnings_or_partial", ct);
        var weakPackagingCount = await _db.AICohortFlowWindows.CountAsync(x => x.MatchingMode == AICohortMatchingMode.Partial || x.MatchingMode == AICohortMatchingMode.NotAvailable || x.PackagingMatchedBoxCount <= 0, ct);
        var nowForSummary = DateTime.UtcNow;
        var staleIncompleteCount = await _db.AICohortFlowWindows.CountAsync(x => x.IsPartial && x.ExpectedDownstreamReadyAtUtc.HasValue && x.ExpectedDownstreamReadyAtUtc.Value <= nowForSummary, ct);
        return new
        {
            total = await _db.AICohortFlowWindows.CountAsync(ct),
            matured = await _db.AICohortFlowWindows.CountAsync(x => x.IsMatured, ct),
            partial = await _db.AICohortFlowWindows.CountAsync(x => x.IsPartial, ct),
            lowTrust = lowTrustCount,
            unstableSignal = unstableCount,
            dataQuality = new
            {
                cohortsWithWarnings = dataQualityWarningCount,
                weakPackagingCohorts = weakPackagingCount,
                staleIncompleteCohorts = staleIncompleteCount,
                noAdviceAnalyticsEndpoint = "GET /ai-advisor/fine-tune/no-advice-analytics",
                pilotGuidance = "During pilot, repeated data-quality warnings or weak packaging evidence should trigger sensor/process evidence review, not aggressive tuning."
            },
            latest,
            latestPartial,
            latestMature,
            latestReviewReady,
            latestFineTuneReady,
            fineTunePolicy = new { p3Policy = _prediction.P3InferredAdvicePolicy, adviceAllowedByDefault = _prediction.AllowsConservativeAdviceWithInferredP3, label = _prediction.AllowsConservativeAdviceWithInferredP3 ? "fine_tune_ready" : "review_ready_only" },
            latestMaturityState = latest == null ? null : MaturityState(latest, DateTime.UtcNow),
            latestPartialMaturityState = latestPartial == null ? null : MaturityState(latestPartial, DateTime.UtcNow),
            latestMatureMaturityState = latestMature == null ? null : MaturityState(latestMature, DateTime.UtcNow),
            latestReviewReadyMaturityState = latestReviewReady == null ? null : MaturityState(latestReviewReady, DateTime.UtcNow),
            latestFineTuneReadyMaturityState = latestFineTuneReady == null ? null : MaturityState(latestFineTuneReady, DateTime.UtcNow),
            maturityGuidance = new
            {
                earlySignal = "<10 minutes: low-trust signal only.",
                review20To40 = "20-40 minutes: low/medium trust depending on P3 arrival.",
                review40To60 = "40-60 minutes: medium trust if P3 is complete and packaging is partial.",
                review60Plus = "60+ minutes: high trust only when flow to packaging is complete or strongly matched."
            },
            refreshEndpoint = "POST /ai-advisor/cohorts/refresh-mature",
            advisoryOnlyBoundary = "AI Cohort Flow writes analysis records only and cannot modify machines, PLC, SCADA, HMI, recipes, or production settings."
        };
    }

    private static bool HasDataQualityWarning(string? evidenceJson, string? alertJson)
    {
        if (!string.IsNullOrWhiteSpace(alertJson) && alertJson.Contains("DATA_QUALITY_WARNING", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.IsNullOrWhiteSpace(evidenceJson)) return false;
        try
        {
            using var doc = JsonDocument.Parse(evidenceJson);
            if (!doc.RootElement.TryGetProperty("dataQuality", out var dq)) return false;
            if (dq.TryGetProperty("severeFlags", out var severe) && severe.ValueKind == JsonValueKind.Array && severe.GetArrayLength() > 0) return true;
            if (dq.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array && warnings.GetArrayLength() > 0) return true;
            return false;
        }
        catch (JsonException)
        {
            return true;
        }
    }

    private static bool HasWeakPackagingEvidence(string? packagingMatchJson)
    {
        if (string.IsNullOrWhiteSpace(packagingMatchJson)) return false;
        try
        {
            using var doc = JsonDocument.Parse(packagingMatchJson);
            var root = doc.RootElement;
            var status = root.TryGetProperty("status", out var statusEl) ? statusEl.GetString() ?? string.Empty : string.Empty;
            if (status.Contains("Partial", StringComparison.OrdinalIgnoreCase) || status.Contains("Ambiguous", StringComparison.OrdinalIgnoreCase) || status.Contains("Only", StringComparison.OrdinalIgnoreCase)) return true;
            if (root.TryGetProperty("packagingQualityScore", out var scoreEl) && scoreEl.TryGetDecimal(out var score) && score < 90m) return true;
            return false;
        }
        catch (JsonException)
        {
            return true;
        }
    }

    public async Task<object> GetHistoryAsync(AICohortHistoryRequest req, CancellationToken ct)
    {
        var q = _db.AICohortFlowWindows.AsNoTracking().AsQueryable();
        if (req.RunId.HasValue) q = q.Where(x => x.RunId == req.RunId.Value); if (req.ProductId.HasValue) q = q.Where(x => x.ProductId == req.ProductId.Value);
        return await q.OrderByDescending(x => x.BucketEndUtc).Take(Math.Min(250, Math.Max(1, req.MaxResults))).ToListAsync(ct);
    }

    private async Task<string?> ResolveShiftCodeAsync(DateTime tsUtc, CancellationToken ct)
    {
        var shifts = await _db.ShiftCalendars.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.SortOrder).ToListAsync(ct);
        if (shifts.Count == 0) return null;
        var time = tsUtc.TimeOfDay;
        foreach (var shift in shifts)
        {
            var start = new TimeSpan(shift.StartHour, shift.StartMinute, 0);
            var end = start.Add(TimeSpan.FromMinutes(shift.DurationMinutes));
            var matches = end.TotalDays < 1
                ? time >= start && time < end
                : time >= start || time < end.Subtract(TimeSpan.FromDays(1));
            if (matches) return shift.ShiftCode;
        }
        return shifts.FirstOrDefault()?.ShiftCode;
    }

    private sealed record AITrustResult(decimal Rate, string Classification, string Explanation, string ComponentsJson);
    private sealed record ProcessContextSummary(string Json, bool HasTelemetry, int OutOfRangeMetricCount, bool HasSevereOutOfRange, bool LikelyInfluencing, string[] Warnings);
    private sealed record CohortDataQuality(decimal SequenceCoveragePct, bool SequenceUsable, bool HasSequenceGap, int MissingSequenceCount, bool HasOutOfOrderTimestamps, int DuplicateP1SequenceCount, int DuplicateDownstreamSequenceCount, bool HasDuplicateSequences, string[] Warnings);

    private sealed record P3InferenceQuality(
        decimal QualityScore,
        string Status,
        int WindowObservedCount,
        int UpstreamReferenceCount,
        int ExpectedMin,
        int ExpectedMax,
        int ManualSortLossEstimate,
        decimal ManualSortLossPct,
        bool IsPlausible,
        bool IsContaminated,
        bool IsAmbiguous,
        bool IsLowOutput,
        bool HasNoData,
        decimal CountPlausibilityScore,
        decimal OverlapRiskScore,
        decimal LineStopRiskScore,
        decimal DelayConfidenceScore,
        string[] Warnings)
    {
        public bool BlocksAdvice => HasNoData || IsContaminated || IsAmbiguous || QualityScore < 70m;
    }

    private P3InferenceQuality EvaluateP3Inference(IReadOnlyCollection<MeasurementEvent> p3, int p1Count, int visProductCount, DateTime expectedStartUtc, DateTime expectedEndUtc)
    {
        var upstream = Math.Max(0, visProductCount > 0 ? visProductCount : p1Count);
        var observed = p3.Count;
        var expectedMinPct = _configuration.GetValue<decimal?>("Advisor:Cohort:P3ExpectedMinPctOfUpstream") ?? 50m;
        var expectedMaxPct = _configuration.GetValue<decimal?>("Advisor:Cohort:P3ExpectedMaxPctOfUpstream") ?? 100m;
        var boundaryRiskSeconds = _configuration.GetValue<int?>("Advisor:Cohort:P3BoundaryRiskSeconds") ?? 30;
        var lineStopGapMinutes = _configuration.GetValue<int?>("Advisor:Cohort:P3LineStopGapMinutes") ?? 5;
        var expectedMin = upstream <= 0 ? 0 : (int)Math.Floor(upstream * expectedMinPct / 100m);
        var expectedMax = upstream <= 0 ? p1Count : (int)Math.Ceiling(upstream * expectedMaxPct / 100m);
        expectedMax = Math.Max(expectedMin, expectedMax);
        var warnings = new List<string>();

        if (observed == 0)
        {
            warnings.Add("No P3 events were observed in the inferred P3 window. This may mean not arrived yet, sensor outage, or a wrong delay model.");
            return new(0m, "P3_NOT_ARRIVED_OR_NO_DATA", observed, upstream, expectedMin, expectedMax, Math.Max(0, upstream), upstream > 0 ? 100m : 0m, false, false, true, true, true, 0m, 0m, 0m, 25m, warnings.ToArray());
        }

        var manualSortLoss = Math.Max(0, upstream - observed);
        var manualSortLossPct = upstream <= 0 ? 0m : AICohortJson.Round2(manualSortLoss / (decimal)upstream * 100m);
        var contaminated = upstream > 0 && observed > expectedMax;
        var lowOutput = upstream > 0 && observed < expectedMin;

        var boundaryRisk = 0m;
        if (p3.Count > 0)
        {
            var first = p3.Min(x => x.TsUtc);
            var last = p3.Max(x => x.TsUtc);
            if ((first - expectedStartUtc).TotalSeconds <= boundaryRiskSeconds || (expectedEndUtc - last).TotalSeconds <= boundaryRiskSeconds)
                boundaryRisk = 20m;
        }

        var lineStopRisk = 0m;
        var ordered = p3.OrderBy(x => x.TsUtc).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            if ((ordered[i].TsUtc - ordered[i - 1].TsUtc).TotalMinutes > lineStopGapMinutes)
            {
                lineStopRisk = 15m;
                break;
            }
        }

        var countPlausibility = contaminated
            ? 0m
            : lowOutput
                ? 45m
                : 100m;
        if (contaminated) warnings.Add("P3 observed count is above the plausible upstream count; the inferred window is likely contaminated by adjacent/overlapping products.");
        if (lowOutput) warnings.Add("P3 observed count is below the configured plausible range; this may be real manual sorting loss or missing P3 data.");
        if (boundaryRisk > 0m) warnings.Add("P3 events touch the inferred window boundary; adjacent-window overlap risk is elevated.");
        if (lineStopRisk > 0m) warnings.Add("Large gaps exist inside the P3 inferred window; line stop or sparse data risk is elevated.");

        var delayConfidence = 80m;
        var quality = AICohortJson.Clamp(
            AICohortJson.Round2((countPlausibility * 0.55m) + (delayConfidence * 0.20m) + ((100m - boundaryRisk) * 0.15m) + ((100m - lineStopRisk) * 0.10m)),
            0m,
            100m);
        if (contaminated) quality = Math.Min(quality, 35m);
        else if (lowOutput || boundaryRisk > 0m || lineStopRisk > 0m) quality = Math.Min(quality, 65m);

        var ambiguous = contaminated || lowOutput || boundaryRisk > 0m || lineStopRisk > 0m;
        var status = contaminated
            ? "P3_WINDOW_CONTAMINATED_OR_OVERLAPPING"
            : lowOutput
                ? "P3_LOW_OUTPUT_OR_MANUAL_SORT_LOSS_HIGH"
                : boundaryRisk > 0m
                    ? "P3_BOUNDARY_OVERLAP_RISK"
                    : lineStopRisk > 0m
                        ? "P3_LINE_STOP_OR_SPARSE_WINDOW_RISK"
                        : "P3_PLAUSIBLE_INFERRED_WINDOW";

        return new(quality, status, observed, upstream, expectedMin, expectedMax, manualSortLoss, manualSortLossPct, !ambiguous, contaminated, ambiguous, lowOutput, false, countPlausibility, boundaryRisk, lineStopRisk, delayConfidence, warnings.ToArray());
    }

    private async Task<ProcessContextSummary> BuildProcessContextAsync(Guid runId, ProductProcessLimits? limits, DateTime p1Start, DateTime p1End, DateTime visStart, DateTime visEnd, DateTime p3Start, DateTime p3End, IReadOnlyCollection<MeasurementEvent> p1, IReadOnlyCollection<MeasurementEvent> p2, bool p2DimensionalVariationObserved, bool visLossOrDefectsObserved, bool p3DimensionalOrSortLossObserved, CancellationToken ct)
    {
        var telemetryStart = p1Start;
        var telemetryEnd = p3End > p1End ? p3End : p1End;
        var telemetry = await _db.LineTelemetryEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.TsUtc >= telemetryStart && x.TsUtc < telemetryEnd)
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);

        var metrics = new List<object>();
        var warnings = new List<string>();
        var severe = 0;
        var outOfRange = 0;

        decimal? ConfigDecimal(string key) => _configuration.GetValue<decimal?>(key);

        void AddMetric(string code, string label, string stage, string stagePath, string[] primarySignals, IEnumerable<decimal?> rawValues, decimal? min, decimal? target, decimal? max, string unit, string impact)
        {
            var values = rawValues.Where(x => x.HasValue).Select(x => x!.Value).ToList();
            var samples = values.Count;
            decimal? avg = samples > 0 ? Math.Round(values.Average(), 3) : null;
            decimal? minObserved = samples > 0 ? values.Min() : null;
            decimal? maxObserved = samples > 0 ? values.Max() : null;
            var below = min.HasValue ? values.Count(x => x < min.Value) : 0;
            var above = max.HasValue ? values.Count(x => x > max.Value) : 0;
            var bad = below + above;
            var badPct = samples > 0 ? AICohortJson.Round2(bad / (decimal)samples * 100m) : (decimal?)null;
            var hasLimits = min.HasValue || max.HasValue || target.HasValue;
            var severity = !hasLimits || samples == 0 || bad == 0
                ? "ok"
                : badPct >= 20m ? "critical" : "watch";
            if (bad > 0)
            {
                outOfRange++;
                if (severity == "critical") severe++;
                warnings.Add($"{label} had {badPct:0.#}% out-of-range samples in the cohort process window.");
            }
            metrics.Add(new
            {
                code,
                label,
                stage,
                stagePath,
                primarySignals,
                samples,
                average = avg,
                minObserved,
                maxObserved,
                target,
                minLimit = min,
                maxLimit = max,
                unit,
                outOfRangeSamples = bad,
                outOfRangePct = badPct,
                severity,
                impact,
                interpretation = samples == 0
                    ? "No actual telemetry for this factor in the cohort window. Do not use it as root-cause evidence."
                    : hasLimits
                        ? "Use as possible root-cause evidence only when it is out of range and coincides with real product loss, dimensional drift, VIS/P3 loss, or packaging variation."
                        : "Context-only telemetry because no masterdata/configured limit exists. Do not use alone for recommendations."
            });
        }

        AddMetric("PROOFER_TEMPERATURE", "Proofer temperature", "proofer", "P1_TO_P2", new[] { "P1_TO_P2_DIMENSIONAL_GROWTH", "P2_DIMENSIONAL_UNIFORMITY" }, telemetry.Select(x => x.ProoferTemperatureC), limits?.ProoferTemperatureMinC, limits?.ProoferTemperatureTargetC, limits?.ProoferTemperatureMaxC, "C", "Proofer is between P1 and P2. Temperature can directly affect P2 dimensional growth, volume, and line uniformity relative to P1.");
        AddMetric("PROOFER_TIME", "Proofer time", "proofer", "P1_TO_P2", new[] { "P1_TO_P2_DIMENSIONAL_GROWTH", "P2_DIMENSIONAL_UNIFORMITY" }, telemetry.Select(x => x.ProoferTimeMinutes), limits?.ProoferTimeMinMinutes, limits?.ProoferTimeTargetMinutes, limits?.ProoferTimeMaxMinutes, "min", "Proofer time is between P1 and P2. It can directly affect how much products grow by P2 and whether rows/positions become dimensionally uneven.");
        AddMetric("LINE_SPEED", "Line speed", "line", "ALL_STAGES_TIMING", new[] { "COHORT_TIMING", "P3_WINDOW_ALIGNMENT", "PRODUCTIVITY" }, telemetry.Select(x => x.LineSpeedMps), limits?.LineSpeedMinMps, limits?.LineSpeedTargetMps, limits?.LineSpeedMaxMps, "m/s", "Line speed affects timing between stations, productivity, spacing, and the VIS/P3 cohort windows; use it to validate count/time alignment.");
        AddMetric("PRODUCTS_PER_HOUR", "Telemetry products/hour", "line", "ALL_STAGES_PRODUCTIVITY", new[] { "PRODUCTIVITY", "COHORT_COUNT_VALIDATION" }, telemetry.Select(x => x.ProductsPerHour), limits?.ProductsPerHourMin, limits?.ProductsPerHourTarget, limits?.ProductsPerHourMax, "products/h", "Use telemetry products/hour to validate the 10-minute count model and productivity changes.");
        AddMetric("OVEN_ZONE_1_TEMP", "Oven zone 1 temperature", "oven", "P2_TO_VIS", new[] { "VIS_DEFECTS", "BAKE_QUALITY", "POST_BAKE_DIMENSIONS" }, telemetry.Select(x => x.OvenZone1TemperatureC), limits?.OvenZone1TemperatureMinC, limits?.OvenZone1TemperatureTargetC, limits?.OvenZone1TemperatureMaxC, "C", "Oven is after P2 and before VIS. Zone temperature can influence bake quality, VIS defects, crust/color defects, and post-bake dimensions.");
        AddMetric("OVEN_ZONE_2_TEMP", "Oven zone 2 temperature", "oven", "P2_TO_VIS", new[] { "VIS_DEFECTS", "BAKE_QUALITY", "POST_BAKE_DIMENSIONS" }, telemetry.Select(x => x.OvenZone2TemperatureC), limits?.OvenZone2TemperatureMinC, limits?.OvenZone2TemperatureTargetC, limits?.OvenZone2TemperatureMaxC, "C", "Oven is after P2 and before VIS. Zone temperature can influence bake quality, VIS defects, crust/color defects, and post-bake dimensions.");
        AddMetric("OVEN_ZONE_3_TEMP", "Oven zone 3 temperature", "oven", "P2_TO_VIS", new[] { "VIS_DEFECTS", "BAKE_QUALITY", "POST_BAKE_DIMENSIONS" }, telemetry.Select(x => x.OvenZone3TemperatureC), limits?.OvenZone3TemperatureMinC, limits?.OvenZone3TemperatureTargetC, limits?.OvenZone3TemperatureMaxC, "C", "Oven is after P2 and before VIS. Zone temperature can influence bake quality, VIS defects, crust/color defects, and post-bake dimensions.");
        AddMetric("OVEN_ZONE_4_TEMP", "Oven zone 4 temperature", "oven", "P2_TO_VIS", new[] { "VIS_DEFECTS", "BAKE_QUALITY", "POST_BAKE_DIMENSIONS" }, telemetry.Select(x => x.OvenZone4TemperatureC), limits?.OvenZone4TemperatureMinC, limits?.OvenZone4TemperatureTargetC, limits?.OvenZone4TemperatureMaxC, "C", "Oven is after P2 and before VIS. Zone temperature can influence bake quality, VIS defects, crust/color defects, and post-bake dimensions.");
        AddMetric("COOLER_TEMPERATURE", "Cooler temperature", "cooling", "VIS_TO_P3", new[] { "P3_DIMENSIONAL_COMPLIANCE", "POST_VIS_DIMENSION_STABILIZATION" }, telemetry.Select(x => x.CoolerTemperatureC), limits?.CoolerTemperatureMinC, limits?.CoolerTemperatureTargetC, limits?.CoolerTemperatureMaxC, "C", "Cooler is after VIS and before P3 when present. It can affect stabilized dimensions observed at P3 and handling before packaging.");
        AddMetric("FREEZER_TEMPERATURE", "Freezer temperature", "freezing", "VIS_TO_P3", new[] { "P3_DIMENSIONAL_COMPLIANCE", "POST_VIS_DIMENSION_STABILIZATION" }, telemetry.Select(x => x.FreezerTemperatureC), limits?.FreezerTemperatureMinC, limits?.FreezerTemperatureTargetC, limits?.FreezerTemperatureMaxC, "C", "Freezer is after VIS and before P3 when present. It can affect dimensions and handling before P3.");
        AddMetric("AMBIENT_TEMPERATURE", "Ambient temperature", "environment", "CROSS_STAGE_CONTEXT", new[] { "PROOFING_RESPONSE", "COOLING_RESPONSE", "DIMENSIONAL_STABILITY" }, telemetry.Select(x => x.AmbientTemperatureC), ConfigDecimal("Advisor:ProcessContext:AmbientTemperatureMinC"), ConfigDecimal("Advisor:ProcessContext:AmbientTemperatureTargetC"), ConfigDecimal("Advisor:ProcessContext:AmbientTemperatureMaxC"), "C", "Ambient temperature is cross-stage context. It may influence proofing and cooling response, but only when actual readings exist and align with observed losses.");
        AddMetric("AMBIENT_HUMIDITY", "Ambient humidity", "environment", "CROSS_STAGE_CONTEXT", new[] { "PROOFING_RESPONSE", "CRUST_SURFACE", "DIMENSIONAL_STABILITY" }, telemetry.Select(x => x.AmbientHumidityPct), ConfigDecimal("Advisor:ProcessContext:AmbientHumidityMinPct"), ConfigDecimal("Advisor:ProcessContext:AmbientHumidityTargetPct"), ConfigDecimal("Advisor:ProcessContext:AmbientHumidityMaxPct"), "%", "Ambient humidity is cross-stage context. It may influence dough surface, proofing response, crust, and dimensional consistency.");
        AddMetric("DOUGH_TEMPERATURE", "Dough temperature P1/P2", "dough", "P1_TO_P2", new[] { "P1_TO_P2_DIMENSIONAL_GROWTH", "PROOFING_RESPONSE" }, p1.Concat(p2).Select(x => x.DoughTemperatureC), ConfigDecimal("Advisor:ProcessContext:DoughTemperatureMinC"), ConfigDecimal("Advisor:ProcessContext:DoughTemperatureTargetC"), ConfigDecimal("Advisor:ProcessContext:DoughTemperatureMaxC"), "C", "Dough temperature at P1/P2 can influence proofing response and P2 dimensional growth; use only when measured.");

        var hasTelemetry = telemetry.Count > 0 || p1.Any(x => x.DoughTemperatureC.HasValue) || p2.Any(x => x.DoughTemperatureC.HasValue);
        if (!hasTelemetry)
            warnings.Add("No process/environment telemetry was present for this cohort. The AI must not claim proofer, oven, ambient, humidity, line speed, or dough-temperature causality.");

        var prooferOut = metrics.Any(m => IsMetricOutOfRange(m, "PROOFER_TEMPERATURE") || IsMetricOutOfRange(m, "PROOFER_TIME") || IsMetricOutOfRange(m, "DOUGH_TEMPERATURE"));
        var ovenOut = metrics.Any(m => IsMetricOutOfRange(m, "OVEN_ZONE_1_TEMP") || IsMetricOutOfRange(m, "OVEN_ZONE_2_TEMP") || IsMetricOutOfRange(m, "OVEN_ZONE_3_TEMP") || IsMetricOutOfRange(m, "OVEN_ZONE_4_TEMP"));
        var coolingOut = metrics.Any(m => IsMetricOutOfRange(m, "COOLER_TEMPERATURE") || IsMetricOutOfRange(m, "FREEZER_TEMPERATURE"));
        var lineTimingOut = metrics.Any(m => IsMetricOutOfRange(m, "LINE_SPEED") || IsMetricOutOfRange(m, "PRODUCTS_PER_HOUR"));
        var ambientOut = metrics.Any(m => IsMetricOutOfRange(m, "AMBIENT_TEMPERATURE") || IsMetricOutOfRange(m, "AMBIENT_HUMIDITY"));

        var stageInfluence = new[]
        {
            new
            {
                stage = "P1_TO_P2",
                equipment = "proofer",
                locationRule = "The proofer is between P1 and P2.",
                factors = new[] { "PROOFER_TEMPERATURE", "PROOFER_TIME", "DOUGH_TEMPERATURE", "AMBIENT_TEMPERATURE", "AMBIENT_HUMIDITY" },
                primarySignals = new[] { "P1_TO_P2_DIMENSIONAL_GROWTH", "P2_DIMENSIONAL_UNIFORMITY", "ROW_LANE_DIMENSION_IMBALANCE" },
                observedLossOrVariation = p2DimensionalVariationObserved,
                outOfRange = prooferOut || ambientOut,
                likelyInfluencing = (prooferOut || ambientOut) && p2DimensionalVariationObserved,
                interpretation = "Use proofer temperature, humidity context, proofer time, and dough temperature to explain P2 growth or P1/P2 dimensional non-uniformity when they are out of range."
            },
            new
            {
                stage = "P2_TO_VIS",
                equipment = "oven",
                locationRule = "The oven is after P2 and before VIS.",
                factors = new[] { "OVEN_ZONE_1_TEMP", "OVEN_ZONE_2_TEMP", "OVEN_ZONE_3_TEMP", "OVEN_ZONE_4_TEMP", "LINE_SPEED" },
                primarySignals = new[] { "VIS_DEFECT_RATE", "BAKE_DEFECTS", "POST_BAKE_DIMENSIONS" },
                observedLossOrVariation = visLossOrDefectsObserved,
                outOfRange = ovenOut || lineTimingOut,
                likelyInfluencing = (ovenOut || lineTimingOut) && visLossOrDefectsObserved,
                interpretation = "Use oven temperature and line speed to explain VIS defects or post-bake quality only when they are out of range and VIS defects/losses are observed."
            },
            new
            {
                stage = "VIS_TO_P3",
                equipment = "cooler_freezer",
                locationRule = "Cooler/freezer is after VIS and before P3 when present.",
                factors = new[] { "COOLER_TEMPERATURE", "FREEZER_TEMPERATURE", "LINE_SPEED" },
                primarySignals = new[] { "P3_DIMENSIONAL_COMPLIANCE", "MANUAL_SORT_LOSS", "P3_COUNT_WINDOW" },
                observedLossOrVariation = p3DimensionalOrSortLossObserved,
                outOfRange = coolingOut || lineTimingOut,
                likelyInfluencing = (coolingOut || lineTimingOut) && p3DimensionalOrSortLossObserved,
                interpretation = "Use cooler/freezer temperature and timing to explain P3 dimensional drift or VIS-to-P3 loss only when those losses are observed."
            }
        };
        var stageInfluenceCount = stageInfluence.Count(x => x.likelyInfluencing);

        var json = AICohortJson.Json(new
        {
            model = "process_environment_context_for_20_minute_cohort",
            processFlowMap = new
            {
                p1ToP2 = new { equipment = "proofer", rule = "Proofer is between P1 and P2 and can directly influence P2 dimensional growth from P1." },
                p2ToVis = new { equipment = "oven", rule = "Oven is after P2 and before VIS and can influence VIS defects and post-bake quality." },
                visToP3 = new { equipment = "cooler/freezer", rule = "Cooler/freezer is after VIS and before P3 and can influence P3 dimensions/stabilization." },
                packaging = new { equipment = "packaging", rule = "Packaging uses P3Count / ProductsPerBox; it does not explain upstream P1/P2/VIS/P3 dimensional causes." }
            },
            telemetryWindow = new { startUtc = telemetryStart, endUtc = telemetryEnd, p1 = new { p1Start, p1End }, vis = new { visStart, visEnd }, p3 = new { p3Start, p3End } },
            hasTelemetry,
            telemetryEvents = telemetry.Count,
            outOfRangeMetricCount = outOfRange,
            hasSevereOutOfRange = severe > 0,
            likelyInfluencing = severe > 0 || stageInfluenceCount > 0,
            likelyInfluencingStageCount = stageInfluenceCount,
            stageInfluence,
            rule = "Process factors are stage-specific context, not automatic proof. Proofer can explain P1-to-P2 growth; oven can explain VIS defects after P2; cooler/freezer can explain P3 dimensions after VIS. Use only when out-of-range telemetry coincides with the matching observed loss stage.",
            priority = "Never prioritize process telemetry over observed underweight risk, P3 dimensional non-compliance, or direct P1/P2 row-lane dimensional evidence unless it is out of range and aligned with the observed loss.",
            metrics,
            warnings
        });
        return new ProcessContextSummary(json, hasTelemetry, outOfRange, severe > 0, severe > 0 || stageInfluenceCount > 0, warnings.ToArray());
    }

    private static bool IsMetricOutOfRange(object metric, string code)
    {
        try
        {
            var t = metric.GetType();
            var metricCode = t.GetProperty("code")?.GetValue(metric)?.ToString();
            if (!string.Equals(metricCode, code, StringComparison.OrdinalIgnoreCase)) return false;
            var samples = Convert.ToInt32(t.GetProperty("samples")?.GetValue(metric) ?? 0);
            var outSamples = Convert.ToInt32(t.GetProperty("outOfRangeSamples")?.GetValue(metric) ?? 0);
            return samples > 0 && outSamples > 0;
        }
        catch
        {
            return false;
        }
    }

    private static CohortDataQuality DataQuality(IReadOnlyCollection<MeasurementEvent> p1, bool sequenceUsable, int? seqStart, int? seqEnd)
    {
        var warnings = new List<string>();
        var sequenced = p1.Where(x => x.PieceSeqIndex > 0).OrderBy(x => x.PieceSeqIndex).ToList();
        var coverage = p1.Count == 0 ? 0m : AICohortJson.Round2(sequenced.Count / (decimal)p1.Count * 100m);
        if (!sequenceUsable) warnings.Add("PieceSeqIndex coverage is insufficient; strict sequence matching is disabled.");
        var distinctSeq = sequenced.Select(x => x.PieceSeqIndex).Distinct().Count();
        var duplicateP1 = Math.Max(0, sequenced.Count - distinctSeq);
        if (duplicateP1 > 0) warnings.Add($"Duplicate P1 PieceSeqIndex values detected: {duplicateP1} duplicate measurement row(s) were collapsed to product-level identity.");
        var expectedSpan = sequenceUsable && seqStart.HasValue && seqEnd.HasValue ? Math.Max(0, seqEnd.Value - seqStart.Value + 1) : 0;
        var missing = Math.Max(0, expectedSpan - distinctSeq);
        var hasGap = sequenceUsable && missing > 0;
        if (hasGap) warnings.Add($"PieceSeqIndex gap detected: {missing} missing sequence position(s) in the P1 cohort span; downstream matching uses the exact P1 piece set, not the min/max range.");
        var hasOutOfOrder = sequenced.Zip(sequenced.Skip(1), (a, b) => a.TsUtc > b.TsUtc).Any(x => x);
        if (hasOutOfOrder) warnings.Add("P1 timestamps are not monotonic by PieceSeqIndex; timing-based downstream matching is less reliable.");
        return new(coverage, sequenceUsable, hasGap, missing, hasOutOfOrder, duplicateP1, 0, duplicateP1 > 0, warnings.ToArray());
    }

    private static CohortDataQuality AddDownstreamSequenceQuality(CohortDataQuality current, IReadOnlyCollection<MeasurementEvent> p2Raw, IReadOnlyCollection<MeasurementEvent> p3Raw, IReadOnlyCollection<VisualDefectEvent> visRaw)
    {
        var warnings = current.Warnings.ToList();
        var duplicateP2 = DuplicateSequenceRows(p2Raw);
        var duplicateP3 = DuplicateSequenceRows(p3Raw);
        var duplicateVisRows = Math.Max(0, visRaw.Count(x => x.PieceSeqIndex > 0) - visRaw.Where(x => x.PieceSeqIndex > 0).Select(x => x.PieceSeqIndex).Distinct().Count());
        // VIS/VIES can legitimately emit multiple defect rows for one product.
        // Treat those as an aggregation note, not as a severe duplicate identity fault.
        var downstreamDuplicates = duplicateP2 + duplicateP3;
        if (duplicateP2 > 0) warnings.Add($"Duplicate P2 PieceSeqIndex values detected: {duplicateP2} duplicate row(s) were collapsed before metrics were calculated.");
        if (duplicateP3 > 0) warnings.Add($"Duplicate P3 PieceSeqIndex values detected: {duplicateP3} duplicate row(s) were collapsed before metrics were calculated.");
        if (duplicateVisRows > 0) warnings.Add($"VIS/VIES emitted multiple rows for the same PieceSeqIndex; defect counts are aggregated at product level, not event-row level.");
        return current with
        {
            DuplicateDownstreamSequenceCount = downstreamDuplicates,
            HasDuplicateSequences = current.HasDuplicateSequences || downstreamDuplicates > 0,
            Warnings = warnings.ToArray()
        };
    }

    private static CohortDataQuality AddQualityWarning(CohortDataQuality current, string warning)
    {
        var warnings = current.Warnings.ToList();
        if (!warnings.Contains(warning)) warnings.Add(warning);
        return current with { Warnings = warnings.ToArray() };
    }

    private static decimal DataQualityScore(CohortDataQuality dataQuality, int p1Count, int p2Count, int visCount, int p3Count, P3InferenceQuality p3Inference, AIPackagingMatchResult pack)
    {
        var score = 100m;
        if (!dataQuality.SequenceUsable) score -= 25m;
        if (dataQuality.HasSequenceGap) score -= Math.Min(20m, 5m + dataQuality.MissingSequenceCount);
        if (dataQuality.HasDuplicateSequences) score -= Math.Min(20m, 5m + dataQuality.DuplicateP1SequenceCount + dataQuality.DuplicateDownstreamSequenceCount);
        if (dataQuality.HasOutOfOrderTimestamps) score -= 15m;
        if (p1Count < 20) score -= 10m;
        if (p1Count > 0 && p2Count < p1Count) score -= Math.Min(15m, AICohortJson.Round2((p1Count - p2Count) / (decimal)p1Count * 15m));
        if (visCount == 0) score -= 10m;
        if (p3Count == 0) score -= 15m;
        if (p3Inference.IsContaminated) score -= 30m;
        else if (p3Inference.IsAmbiguous) score -= 15m;
        score -= Math.Max(0m, (100m - p3Inference.QualityScore) * 0.20m);
        var packagingQuality = ExtractDecimal(pack.MatchJson, "packagingQualityScore");
        if (!packagingQuality.HasValue) score -= 20m;
        else score -= Math.Max(0m, (100m - packagingQuality.Value) * 0.25m);
        if (pack.IsPartial || pack.MatchingMode is AICohortMatchingMode.Partial or AICohortMatchingMode.NotAvailable) score -= 15m;
        return AICohortJson.Clamp(AICohortJson.Round2(score), 0m, 100m);
    }

    private static object DataQualityEvidence(CohortDataQuality dataQuality, int p1Count, int p2Count, int visCount, int p3Count, P3InferenceQuality p3Inference, AIPackagingMatchResult pack)
    {
        var score = DataQualityScore(dataQuality, p1Count, p2Count, visCount, p3Count, p3Inference, pack);
        var packagingQuality = ExtractDecimal(pack.MatchJson, "packagingQualityScore");
        var p2CoveragePct = AICohortJson.Pct(p2Count, p1Count);
        var visCoveragePct = AICohortJson.Pct(visCount, p1Count);
        var severe = new List<string>();
        if (!dataQuality.SequenceUsable) severe.Add("p1_sequence_not_usable");
        if (dataQuality.HasSequenceGap) severe.Add("p1_sequence_gap");
        if (dataQuality.HasDuplicateSequences) severe.Add("duplicate_piece_sequence_rows");
        if (dataQuality.HasOutOfOrderTimestamps) severe.Add("timestamp_order_risk");
        if (p3Inference.IsContaminated) severe.Add("p3_window_contaminated_or_overlapping");
        if (p3Inference.IsAmbiguous && !p3Inference.IsLowOutput) severe.Add("p3_window_ambiguous");
        if (pack.IsPartial) severe.Add("packaging_partial_or_ambiguous");
        return new
        {
            score,
            grade = score >= 85m ? "good" : score >= 65m ? "watch" : score >= 45m ? "weak" : "blocked",
            sequenceCoveragePct = dataQuality.SequenceCoveragePct,
            p2CoveragePct,
            visCoveragePct,
            p3ObservedCount = p3Count,
            p3CountWindowQualityScore = p3Inference.QualityScore,
            p3CountWindowStatus = p3Inference.Status,
            manualSortLossEstimate = p3Inference.ManualSortLossEstimate,
            manualSortLossPct = p3Inference.ManualSortLossPct,
            packagingQualityScore = packagingQuality,
            packagingStatus = pack.PackagingStatus,
            warnings = dataQuality.Warnings,
            severeFlags = severe,
            stationScores = new
            {
                p1Sequence = dataQuality.SequenceUsable && !dataQuality.HasSequenceGap && dataQuality.DuplicateP1SequenceCount == 0 ? "good" : "watch",
                p2StrictAlignment = p1Count > 0 && p2CoveragePct.HasValue && p2CoveragePct.Value >= 95m ? "good" : "watch",
                vis = visCount > 0 ? "available_time_count_cohort" : "missing",
                p3AfterManualSort = p3Count > 0 ? (p3Inference.QualityScore >= 75m ? "plausible_time_inferred_after_manual_sort" : "weak_or_ambiguous_time_inferred") : "missing",
                packaging = packagingQuality.HasValue ? (packagingQuality.Value >= 90m ? "good_count_based_from_p3" : "weak_or_ambiguous") : "not_available"
            },
            interpretation = score >= 85m
                ? "Data quality is good enough for mature review, subject to the advisory-only boundary."
                : score >= 65m
                    ? "Data quality is usable for review but should not support aggressive fine-tuning without stable downstream evidence."
                    : "Data quality is weak. Use review-only interpretation and block fine-tuning advice until evidence improves."
        };
    }

    private static decimal? ExtractDecimal(string json, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var value)) return value;
        }
        catch (JsonException) { }
        return null;
    }

    private static int DuplicateSequenceRows(IEnumerable<MeasurementEvent> rows)
    {
        var sequenced = rows.Where(x => x.PieceSeqIndex > 0).ToList();
        return Math.Max(0, sequenced.Count - sequenced.Select(x => x.PieceSeqIndex).Distinct().Count());
    }

    private static List<MeasurementEvent> DeduplicateMeasurementsByPieceSeq(IEnumerable<MeasurementEvent> rows) => rows
        .OrderBy(x => x.PieceSeqIndex)
        .ThenBy(x => x.TsUtc)
        .GroupBy(x => x.PieceSeqIndex > 0 ? x.PieceSeqIndex.ToString() : x.Id.ToString())
        .Select(g => g.First())
        .OrderBy(x => x.PieceSeqIndex)
        .ThenBy(x => x.TsUtc)
        .ToList();

    private static List<MeasurementEvent> DeduplicateMeasurementsByPieceUid(IEnumerable<MeasurementEvent> rows) => rows
        .OrderBy(x => x.TsUtc)
        .GroupBy(x => string.IsNullOrWhiteSpace(x.PieceUid) ? x.Id.ToString() : x.PieceUid)
        .Select(g => g.First())
        .OrderBy(x => x.TsUtc)
        .ToList();


    private static int CountDistinctVisProducts(IEnumerable<VisualDefectEvent> vis)
    {
        var rows = vis.ToList();
        var sequenced = rows.Where(x => x.PieceSeqIndex > 0).Select(x => x.PieceSeqIndex).Distinct().Count();
        return sequenced > 0 ? sequenced : rows.Count;
    }

    private static int CountDistinctDefectiveVisProducts(IEnumerable<VisualDefectEvent> vis)
    {
        var rows = vis.Where(x => x.IsDefect).ToList();
        var sequenced = rows.Where(x => x.PieceSeqIndex > 0).Select(x => x.PieceSeqIndex).Distinct().Count();
        return sequenced > 0 ? sequenced : rows.Count;
    }

    private static decimal Completeness(int p1, int p2, int vis, int p3, int boxes) => p1 <= 0 ? 0m : AICohortJson.Round2((0.20m + Math.Min(1m, p2 / (decimal)p1) * 0.30m + (vis > 0 ? 0.15m : 0m) + (p3 > 0 ? 0.20m : 0m) + (boxes > 0 ? 0.15m : 0m)) * 100m);

    private static AITrustResult Trust(decimal completeness, AICohortMatchingMode p3Mode, int p1, int p2, int vis, int p3, P3InferenceQuality p3Inference, AIPackagingMatchResult pack, bool mature, ProductProcessLimits? limits, IReadOnlyCollection<AICohortFlowWindow> recent, DateTime nowUtc, DateTime firstP1Utc, DateTime? expectedReadyUtc, CohortDataQuality dataQuality, ProcessContextSummary processContext)
    {
        var minutesSinceP1Start = Math.Max(0m, (decimal)(nowUtc - firstP1Utc).TotalMinutes);
        var classification = minutesSinceP1Start < 20m
            ? "early_signal_under_20m"
            : minutesSinceP1Start < 40m
                ? "review_20_40m_low_medium_trust"
                : minutesSinceP1Start < 60m
                    ? "review_40_60m_medium_if_p3_complete"
                    : "review_60m_plus_high_only_if_full_flow";

        var p2Ratio = p1 <= 0 ? 0m : Math.Min(1m, p2 / (decimal)p1);
        var visRatio = p1 <= 0 ? 0m : Math.Min(1m, vis / (decimal)p1);
        var p3Ratio = p1 <= 0 ? 0m : Math.Min(1m, p3 / (decimal)p1);
        // P3 count is downstream observed output after manual sorting, not expected to equal P1.
        var p3Available = p3 > 0;
        var packagingComplete = pack.MatchedBoxCount > 0 && pack.MatchingMode != AICohortMatchingMode.NotAvailable && !pack.IsPartial;
        var flowComplete = p2Ratio >= 0.95m && visRatio > 0m && p3Available && packagingComplete;

        var dataScore = completeness * 0.22m;
        var maturityScore = classification switch
        {
            "early_signal_under_20m" => 2m,
            "review_20_40m_low_medium_trust" => p3Available ? 9m : 5m,
            "review_40_60m_medium_if_p3_complete" => p3Available ? 15m : 8m,
            _ => flowComplete ? 23m : 13m
        };
        // P3 is always inferred on this physical line after manual sorting.
        // Trust therefore scores the plausibility of the P3 count/window rather than a product-identity mode.
        var p3MatchScore = p3Inference.QualityScore >= 85m ? 12m
            : p3Inference.QualityScore >= 70m ? 9m
            : p3Inference.QualityScore >= 50m ? 4m
            : p3Inference.QualityScore > 0m ? 1m
            : 0m;
        var packagingScore = pack.MatchingMode switch
        {
            AICohortMatchingMode.Inferred => pack.IsPartial ? 3m : 7m,
            AICohortMatchingMode.Partial => 2m,
            AICohortMatchingMode.Strict => 12m,
            AICohortMatchingMode.Linked => 10m,
            _ => 0m
        };
        var volumeScore = p1 >= 100 ? 8m : p1 >= 50 ? 6m : p1 >= 20 ? 4m : p1 >= 5 ? 1m : 0m;
        var flowScore = flowComplete ? 14m : (p2Ratio >= 0.80m && p3Available ? 6m : 2m);
        var stabilityScore = StabilityScore(recent, p3, pack.MatchedBoxCount);
        var benchmarkScore = recent.Count(x => x.IsMatured && !x.IsPartial && x.TrustRate >= 55m) >= 5 ? 4m : 1m;
        var masterdataScore = HasCoreMasterdata(limits) ? 5m : 1m;

        var raw = dataScore + maturityScore + p3MatchScore + packagingScore + volumeScore + flowScore + stabilityScore + benchmarkScore + masterdataScore;
        if (!dataQuality.SequenceUsable) raw -= 10m;
        if (dataQuality.HasSequenceGap) raw -= 8m;
        if (dataQuality.HasDuplicateSequences) raw -= 7m;
        if (dataQuality.HasOutOfOrderTimestamps) raw -= 6m;
        if (processContext.HasSevereOutOfRange) raw -= 6m;
        else if (processContext.OutOfRangeMetricCount > 0) raw -= 3m;
        if (!processContext.HasTelemetry) raw -= 2m;
        if (p1 < 20) raw -= 6m;
        if (p3 == 0) raw -= 10m;
        if (p3Inference.IsContaminated) raw -= 18m;
        else if (p3Inference.IsAmbiguous) raw -= 9m;
        if (pack.MatchedBoxCount == 0) raw -= 10m;
        if (!expectedReadyUtc.HasValue || expectedReadyUtc > nowUtc) raw -= 5m;
        if (pack.MatchingMode is AICohortMatchingMode.Inferred or AICohortMatchingMode.Partial) raw = Math.Min(raw, 74m);
        if (pack.PackagingStatus.StartsWith("Partial", StringComparison.Ordinal)) raw = Math.Min(raw, 55m);
        if (pack.PackagingStatus is "PartialWeightsOnly" or "PartialLoadOnly" or "PartialNoPairedBoxes") raw = Math.Min(raw, 42m);
        if (pack.PackagingStatus == "PartialAmbiguous") raw = Math.Min(raw, 50m);
        if (p3Inference.IsContaminated) raw = Math.Min(raw, 40m);
        else if (p3Inference.IsAmbiguous || p3Inference.QualityScore < 60m) raw = Math.Min(raw, 55m);
        else if (p3Mode == AICohortMatchingMode.Inferred) raw = Math.Min(raw, 74m);
        else if (p3Mode == AICohortMatchingMode.NotAvailable) raw = Math.Min(raw, 45m);
        if (p1 < 20) raw = Math.Min(raw, 50m);
        if (!mature)
        {
            var maturityCap = classification == "early_signal_under_20m"
                ? 42m
                : p3Mode == AICohortMatchingMode.Strict ? 64m : p3Mode == AICohortMatchingMode.Linked ? 60m : p3Mode == AICohortMatchingMode.Inferred ? 52m : 45m;
            raw = Math.Min(raw, maturityCap);
        }
        if (flowComplete && mature && recent.Count(x => x.IsMatured && !x.IsPartial && x.TrustRate >= 55m) >= 2) raw += 3m;

        var rate = AICohortJson.Clamp(Math.Round(raw, 0), 0m, 95m);
        var componentJson = AICohortJson.Json(new
        {
            classification,
            dataScore = AICohortJson.Round2(dataScore),
            maturityScore,
            p3MatchScore,
            packagingScore,
            volumeScore,
            flowScore,
            stabilityScore,
            benchmarkScore,
            masterdataScore,
            completeness,
            dataQuality,
            processContext = JsonDocument.Parse(processContext.Json).RootElement,
            p3Inference = new { p3Inference.QualityScore, p3Inference.Status, p3Inference.ExpectedMin, p3Inference.ExpectedMax, p3Inference.ManualSortLossEstimate, p3Inference.ManualSortLossPct, p3Inference.Warnings },
            ratios = new { p2Ratio = AICohortJson.Round2(p2Ratio * 100m), visRatio = AICohortJson.Round2(visRatio * 100m), p3Ratio = AICohortJson.Round2(p3Ratio * 100m) },
            p3Matching = p3Mode.ToString(),
            packagingMatching = pack.MatchingMode.ToString(),
            packagingStatus = pack.PackagingStatus,
            expectedReadyUtc,
            caps = new { lowSampleCapApplied = p1 < 20, packagingInferenceCapApplied = pack.MatchingMode is AICohortMatchingMode.Inferred or AICohortMatchingMode.Partial, packagingPartialStatusCapApplied = pack.PackagingStatus.StartsWith("Partial", StringComparison.Ordinal), p3InferenceCapApplied = p3Mode is AICohortMatchingMode.Inferred or AICohortMatchingMode.NotAvailable },
            advisoryOnly = true
        });
        var explanation = BuildTrustExplanation(rate, completeness, classification, p2Ratio, visRatio, p3Ratio, p3Mode, pack, mature, flowComplete, HasCoreMasterdata(limits), dataQuality);
        return new(rate, classification, explanation, componentJson);
    }

    private static decimal StabilityScore(IReadOnlyCollection<AICohortFlowWindow> recent, int p3Count, int matchedBoxCount)
    {
        var trusted = recent.Where(x => x.IsMatured && !x.IsPartial && x.TrustRate >= 55m).ToList();
        if (trusted.Count < 2) return 1m;
        var sellable = trusted.Select(x => x.SellableProductsPerHour).Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var box = trusted.Select(x => x.AverageBoxWeightG).Where(x => x.HasValue).Select(x => x!.Value).ToList();
        if (sellable.Count < 2 || box.Count < 2) return 2m;
        var sellableCv = CoeffVarLocal(sellable);
        var boxCv = CoeffVarLocal(box);
        var hasDownstream = p3Count > 0 && matchedBoxCount > 0;
        return sellableCv <= 5m && boxCv <= 1.5m && hasDownstream ? 8m : sellableCv <= 10m && boxCv <= 3m ? 5m : 2m;
    }

    private static decimal CoeffVarLocal(IReadOnlyList<decimal> values)
    {
        if (values.Count < 2) return 0m;
        var mean = values.Average();
        if (mean == 0m) return 0m;
        var std = (decimal)Math.Sqrt(values.Sum(x => (double)((x - mean) * (x - mean))) / (values.Count - 1));
        return AICohortJson.Round2(Math.Abs(std / mean) * 100m);
    }

    private static bool HasCoreMasterdata(ProductProcessLimits? limits) => limits?.PackAverageWeightMinG.HasValue == true && limits.PackAverageWeightTargetG.HasValue && limits.PackAverageWeightMaxG.HasValue;

    private static string BuildTrustExplanation(decimal rate, decimal completeness, string classification, decimal p2Ratio, decimal visRatio, decimal p3Ratio, AICohortMatchingMode p3Mode, AIPackagingMatchResult pack, bool mature, bool flowComplete, bool hasMasterdata, CohortDataQuality dataQuality)
    {
        var p1p2visp3 = p2Ratio >= 0.95m && visRatio > 0m && p3Ratio > 0m ? "P1/P2 are strictly aligned; VIS/P3 downstream cohort evidence is available by time/count" : "P1/P2 or downstream VIS/P3 cohort evidence is partial";
        var packagingText = pack.MatchingMode == AICohortMatchingMode.Partial ? "packaging is partially available from P3 count and box weights, not product identity" : pack.MatchingMode == AICohortMatchingMode.Inferred ? "packaging is derived from P3 count and ProductsPerBox, not product identity" : pack.MatchingMode == AICohortMatchingMode.NotAvailable ? "packaging has not arrived or is not available" : "packaging matching is available";
        var maturityText = mature ? "the cohort is mature for review" : classification.StartsWith("early_signal", StringComparison.Ordinal) ? "early signal with low trust" : "the downstream flow is not fully matured";
        var masterdataText = hasMasterdata ? "packaging masterdata limits are available" : "packaging masterdata limits are missing or incomplete";
        var linkageText = "P1 to P2 is strict one-to-one; VIS is evaluated by the delayed 10-minute time/count cohort because products pass VIS quickly but can shuffle order; P3 is inferred by time/count after manual sorting because products can be removed before P3";
        var dataQualityText = dataQuality.Warnings.Length > 0 ? $" Data quality warnings: {string.Join("; ", dataQuality.Warnings)}" : string.Empty;
        return $"Trust {rate:0}%: {p1p2visp3}, {packagingText}; {linkageText}; completeness {completeness:0.##}%; {maturityText}; {masterdataText}.{dataQualityText}";
    }
    private static AICohortMatchingMode WeakestMatchingMode(AICohortMatchingMode first, AICohortMatchingMode second)
    {
        static int Rank(AICohortMatchingMode mode) => mode switch
        {
            AICohortMatchingMode.Strict => 1,
            AICohortMatchingMode.Linked => 2,
            AICohortMatchingMode.Inferred => 3,
            AICohortMatchingMode.Partial => 4,
            AICohortMatchingMode.NotAvailable => 5,
            _ => 5
        };
        return Rank(first) >= Rank(second) ? first : second;
    }

    // P3 product acceptance is dimensional, not estimated-weight based. Density can be wrong,
    // so AI rejects/out-of-spec at P3 must use masterdata length/width/height/volume limits.
    private static int CountP3Rejects(IEnumerable<MeasurementEvent> p3, ProductTolerance? t) => t == null ? 0 : p3.Count(x => IsP3DimensionOutOfSpec(x, t));
    private static bool IsP3DimensionOutOfSpec(MeasurementEvent x, ProductTolerance t) =>
        (t.WidthMinMm.HasValue && x.WidthMm < t.WidthMinMm.Value) ||
        (t.WidthMaxMm.HasValue && x.WidthMm > t.WidthMaxMm.Value) ||
        (t.LengthMinMm.HasValue && x.LengthMm < t.LengthMinMm.Value) ||
        (t.LengthMaxMm.HasValue && x.LengthMm > t.LengthMaxMm.Value) ||
        (t.HeightMinMm.HasValue && x.HeightMm < t.HeightMinMm.Value) ||
        (t.HeightMaxMm.HasValue && x.HeightMm > t.HeightMaxMm.Value) ||
        (t.VolumeMinMm3.HasValue && x.VolumeMm3 < t.VolumeMinMm3.Value) ||
        (t.VolumeMaxMm3.HasValue && x.VolumeMm3 > t.VolumeMaxMm3.Value);
    private static object P3DimensionCompliance(IReadOnlyCollection<MeasurementEvent> p3, ProductTolerance? t)
    {
        if (t == null) return new { available = false, reason = "P3 dimensional masterdata limits are missing; do not use estimated weight as a substitute." };
        var outOfSpec = p3.Count(x => IsP3DimensionOutOfSpec(x, t));
        return new
        {
            available = true,
            policy = "P3 compliance is based on masterdata dimensions/volume only. Estimated weight is not used because density can be wrong.",
            observedCount = p3.Count,
            outOfSpecCount = outOfSpec,
            outOfSpecPct = AICohortJson.Pct(outOfSpec, p3.Count),
            averageLengthMm = AICohortJson.Avg(p3.Select(x => x.LengthMm)),
            averageWidthMm = AICohortJson.Avg(p3.Select(x => x.WidthMm)),
            averageHeightMm = AICohortJson.Avg(p3.Select(x => x.HeightMm)),
            averageVolumeMm3 = AICohortJson.Avg(p3.Select(x => x.VolumeMm3)),
            limits = new { t.LengthMinMm, t.LengthMaxMm, t.WidthMinMm, t.WidthMaxMm, t.HeightMinMm, t.HeightMaxMm, t.VolumeMinMm3, t.VolumeMaxMm3 }
        };
    }
    private static void FillAverages(AICohortFlowWindow c, IReadOnlyCollection<MeasurementEvent> p1, IReadOnlyCollection<MeasurementEvent> p2, IReadOnlyCollection<MeasurementEvent> p3)
    {
        c.AverageP1LengthMm = AICohortJson.Avg(p1.Select(x => x.LengthMm)); c.AverageP1WidthMm = AICohortJson.Avg(p1.Select(x => x.WidthMm)); c.AverageP1HeightMm = AICohortJson.Avg(p1.Select(x => x.HeightMm)); c.AverageP1EstimatedWeightG = AICohortJson.Avg(p1.Select(x => x.EstimatedWeightG));
        c.AverageP2LengthMm = AICohortJson.Avg(p2.Select(x => x.LengthMm)); c.AverageP2WidthMm = AICohortJson.Avg(p2.Select(x => x.WidthMm)); c.AverageP2HeightMm = AICohortJson.Avg(p2.Select(x => x.HeightMm)); c.AverageP2EstimatedWeightG = AICohortJson.Avg(p2.Select(x => x.EstimatedWeightG));
        c.AverageP3LengthMm = AICohortJson.Avg(p3.Select(x => x.LengthMm)); c.AverageP3WidthMm = AICohortJson.Avg(p3.Select(x => x.WidthMm)); c.AverageP3HeightMm = AICohortJson.Avg(p3.Select(x => x.HeightMm)); c.AverageP3EstimatedWeightG = AICohortJson.Avg(p3.Select(x => x.EstimatedWeightG));
    }
    private static string Evidence(IReadOnlyCollection<MeasurementEvent> p1, IReadOnlyCollection<MeasurementEvent> p2, IReadOnlyCollection<VisualDefectEvent> vis, string visMatchingMode, decimal visCoveragePct, string downstreamIdentityModel, DateTime visStart, DateTime visEnd, IReadOnlyCollection<MeasurementEvent> p3, ProductTolerance? p3Tolerance, DateTime p3ExpectedStart, DateTime p3ExpectedEnd, DateTime p3Start, DateTime p3End, AICohortMatchingMode mode, P3InferenceQuality p3Inference, AIPackagingMatchResult pack, ProductProcessLimits? limits, AITrustResult trust, CohortDataQuality dataQuality, ProcessContextSummary processContext, object outputBreakdown) => AICohortJson.Json(new
    {
        p1 = new { count = p1.Count, pieceSeqStart = p1.Where(x => x.PieceSeqIndex > 0).Select(x => (int?)x.PieceSeqIndex).Min(), pieceSeqEnd = p1.Where(x => x.PieceSeqIndex > 0).Select(x => (int?)x.PieceSeqIndex).Max(), sequenceCoveragePct = AICohortJson.Pct(p1.Count(x => x.PieceSeqIndex > 0), p1.Count), averageWeightG = AICohortJson.Avg(p1.Select(x => x.EstimatedWeightG)) },
        dataQuality = DataQualityEvidence(dataQuality, p1.Count, p2.Count, CountDistinctVisProducts(vis), p3.Count, p3Inference, pack),
        processContext = JsonDocument.Parse(processContext.Json).RootElement,
        output = outputBreakdown,
        decisionDoctrine = new
        {
            goal = "Minimize total loss while never allowing underweight boxes.",
            baseUnit = "10-minute P1 cohort",
            priorityOrder = new[]
            {
                "1. Never allow underweight boxes.",
                "2. Keep P3 dimensions inside masterdata min/max limits.",
                "3. Keep P1/P2 dimensions uniform across row/lane/position.",
                "4. Reduce VIS-to-P3 manual sorting losses.",
                "5. Reduce packaging giveaway only after dimensional stability and underweight safety are acceptable."
            },
            rule = "Do not recommend lowering packaging target when dimensional variation, P3 non-compliance, high manual sort loss, elevated defects, or underweight risk is the dominant issue."
        },
        identitySemantics = new
        {
            model = downstreamIdentityModel,
            p1ToP2 = "strict one-to-one physical layout",
            vis = "time/count cohort after P2; all P1/P2 products are expected to pass VIS quickly but order can shuffle",
            p3 = "time/count cohort after VIS and manual sorting; products can be removed before P3",
            packaging = "count-based from P3 output using masterdata ProductsPerBox and chronological box weights",
            rule = "The system does not invent product identity after P2. VIS, P3, and packaging are interpreted as 10-minute cohort/count evidence."
        },
        stageMatching = new
        {
            p1ToP2 = "strict one-to-one by PieceSeqIndex/row/position while product layout is preserved",
            vis = "time/count cohort after P2; order may shuffle by seconds, but no products are expected to be lost before VIS",
            p3 = "time/count inferred after VIS/manual sorting because products can be removed before P3",
            packaging = "count-based from P3Count / ProductsPerBox; no bread-to-box identity exists"
        },
        p2 = new { count = p2.Count, matching = "strict exact P1 PieceSeqIndex set", deltaFromP1 = StageDelta(p1, p2) },
        vis = new
        {
            eventRows = vis.Count,
            productObservations = CountDistinctVisProducts(vis),
            defectProducts = CountDistinctDefectiveVisProducts(vis),
            defectEventRows = vis.Count(x => x.IsDefect),
            defectRatePct = AICohortJson.Pct(CountDistinctDefectiveVisProducts(vis), p1.Count),
            inspectedDefectRatePct = AICohortJson.Pct(CountDistinctDefectiveVisProducts(vis), CountDistinctVisProducts(vis)),
            inspectionCoveragePct = AICohortJson.Pct(CountDistinctVisProducts(vis), p1.Count),
            visStart,
            visEnd,
            matching = visMatchingMode,
            cohortCoveragePct = visCoveragePct,
            identityMode = "time_count_cohort",
            physicalIdentityAccepted = false,
            matchingPolicy = "VIS/VIES is evaluated as a delayed 10-minute time/count cohort after P2. Product order can shuffle by seconds, but all P1/P2 products are expected to pass VIS before manual sorting.",
            aggregationPolicy = "VIS/VIES defect rows are aggregated by distinct PieceSeqIndex when available so one product with multiple defect events counts as one defective product; this is an aggregation aid, not a one-to-one lineage claim.",
            pareto = vis.Where(x => x.IsDefect).GroupBy(x => x.DefectType).OrderByDescending(g => g.Count()).Select(g => new { defectType = g.Key, eventRows = g.Count(), affectedProducts = g.Select(x => x.PieceSeqIndex).Distinct().Count(), sharePct = AICohortJson.Pct(g.Select(x => x.PieceSeqIndex).Distinct().Count(), Math.Max(1, CountDistinctDefectiveVisProducts(vis))) })
        },
        p3 = new
        {
            count = p3.Count,
            dimensionalCompliance = P3DimensionCompliance(p3, p3Tolerance),
            mode = mode.ToString(),
            matching = "time-window inference after manual sorting; not one-to-one with P1/P2",
            expectedWindowStartUtc = p3ExpectedStart,
            expectedWindowEndUtc = p3ExpectedEnd,
            observedStartUtc = p3.Count > 0 ? p3Start : (DateTime?)null,
            observedEndUtc = p3.Count > 0 ? p3End : (DateTime?)null,
            inference = new
            {
                p3Inference.QualityScore,
                p3Inference.Status,
                p3Inference.WindowObservedCount,
                p3Inference.UpstreamReferenceCount,
                p3Inference.ExpectedMin,
                p3Inference.ExpectedMax,
                p3Inference.ManualSortLossEstimate,
                p3Inference.ManualSortLossPct,
                p3Inference.CountPlausibilityScore,
                p3Inference.OverlapRiskScore,
                p3Inference.LineStopRiskScore,
                p3Inference.DelayConfidenceScore,
                p3Inference.Warnings
            },
            manualSortingNote = "Products can be removed immediately after VIS, so P3Count is downstream observed output, not expected to equal P1/P2 count. P3 is evaluated by inference quality, not identity matching.",
            averageComparisonFromP2 = StageDelta(p2, p3)
        },
        throughput = new
        {
            outputBreakdown,
            observedP3Count = p3.Count,
            estimatedProductsPerHour = p3.Count > 0 && p3Start < p3End ? AICohortJson.Round2(p3.Count / (decimal)Math.Max(1.0, (p3End - p3Start).TotalMinutes) * 60m) : (decimal?)null,
            note = "Use the explicit output breakdown. Final sellable output is inferred downstream because manual sorting removes products before P3 and packaging has no bread identity."
        },
        packaging = new { pack.PackagingStatus, pack.Explanation, pack.MatchedProductCount, pack.MatchedBoxCount, pack.UnderweightRiskPct, pack.GiveawayKg, pack.NetPackagingLossValue, pack.KnownPackagingLossValue, pack.PackagingLossValueCompleteness },
        masterdata = new
        {
            limitsAvailable = limits != null,
            packAverageWeightMinG = limits?.PackAverageWeightMinG,
            packAverageWeightTargetG = limits?.PackAverageWeightTargetG,
            packAverageWeightMaxG = limits?.PackAverageWeightMaxG,
            productsPerHourTarget = limits?.ProductsPerHourTarget,
            p3DimensionalLimits = p3Tolerance == null ? null : new { p3Tolerance.LengthMinMm, p3Tolerance.LengthMaxMm, p3Tolerance.WidthMinMm, p3Tolerance.WidthMaxMm, p3Tolerance.HeightMinMm, p3Tolerance.HeightMaxMm, p3Tolerance.VolumeMinMm3, p3Tolerance.VolumeMaxMm3 }
        },
        trust = new { trust.Rate, trust.Classification, components = JsonDocument.Parse(trust.ComponentsJson).RootElement },
        limitations = EvidenceLimitations(mode, pack, limits),
        safetyBoundary = "Advisory-only; no production write path. Recommendations are text-only and require human approval."
    });

    private static object StageDelta(IReadOnlyCollection<MeasurementEvent> upstream, IReadOnlyCollection<MeasurementEvent> downstream)
    {
        var upWeight = AICohortJson.Avg(upstream.Select(x => x.EstimatedWeightG));
        var downWeight = AICohortJson.Avg(downstream.Select(x => x.EstimatedWeightG));
        var upVolume = AICohortJson.Avg(upstream.Select(x => x.VolumeMm3));
        var downVolume = AICohortJson.Avg(downstream.Select(x => x.VolumeMm3));
        return new
        {
            available = upstream.Count > 0 && downstream.Count > 0,
            countDelta = downstream.Count - upstream.Count,
            averageLengthMmDelta = Delta(AICohortJson.Avg(upstream.Select(x => x.LengthMm)), AICohortJson.Avg(downstream.Select(x => x.LengthMm))),
            averageWidthMmDelta = Delta(AICohortJson.Avg(upstream.Select(x => x.WidthMm)), AICohortJson.Avg(downstream.Select(x => x.WidthMm))),
            averageHeightMmDelta = Delta(AICohortJson.Avg(upstream.Select(x => x.HeightMm)), AICohortJson.Avg(downstream.Select(x => x.HeightMm))),
            averageVolumeMm3Delta = Delta(upVolume, downVolume),
            averageEstimatedWeightGDelta = Delta(upWeight, downWeight)
        };
    }

    private static object Delta(decimal? before, decimal? after)
    {
        return new
        {
            before,
            after,
            delta = before.HasValue && after.HasValue ? AICohortJson.Round3(after.Value - before.Value) : (decimal?)null,
            deltaPct = before.HasValue && after.HasValue && before.Value != 0m ? AICohortJson.Round2((after.Value - before.Value) / Math.Abs(before.Value) * 100m) : (decimal?)null
        };
    }

    private static string[] EvidenceLimitations(AICohortMatchingMode mode, AIPackagingMatchResult pack, ProductProcessLimits? limits)
    {
        var limitations = new List<string>();
        if (mode == AICohortMatchingMode.Inferred) limitations.Add("P3 is evaluated as the downstream count in the VIS-to-P3 cohort window because manual sorting can remove products before P3.");
        if (mode == AICohortMatchingMode.NotAvailable) limitations.Add("P3 is not available for this cohort.");
        limitations.Add("Only P1 to P2 is strict one-to-one. VIS is evaluated as the same 10-minute cohort by count/time; P3 is the downstream count after manual sorting; packaging is derived from P3Count / ProductsPerBox.");
        if (pack.MatchingMode is AICohortMatchingMode.Inferred or AICohortMatchingMode.Partial or AICohortMatchingMode.NotAvailable) limitations.Add("Packaging is derived from P3Count / ProductsPerBox; there is no bread-to-box identity.");
        if (limits?.PackAverageWeightMinG.HasValue != true || limits.PackAverageWeightTargetG.HasValue != true) limitations.Add("Packaging masterdata min/target is missing, so value/risk interpretation is limited.");
        if (limitations.Count == 0) limitations.Add("No known linkage limitation beyond normal sensor and masterdata quality limits.");
        return limitations.ToArray();
    }


    private sealed record DecisionPriorityResult(string Code, string Summary, string Json);

    private static DecisionPriorityResult DecisionPriority(AICohortFlowWindow c, ProductProcessLimits? limits, string rowBalanceJson, string evidenceJson, string packagingJson, string processContextJson)
    {
        var priorities = new List<object>();
        void Add(string code, int rank, string severity, string title, string evidence, bool blocksPackagingOptimization, string action)
        {
            priorities.Add(new { code, rank, severity, title, evidence, blocksPackagingOptimization, action });
        }

        var underweight = c.UnderweightBoxCount > 0 || (c.UnderweightRiskPct ?? 0m) > 0m;
        var p3OutOfSpec = (c.P3RejectRatePct ?? 0m) > 0m;
        var rowImbalance = RowLaneBlocksPackagingOptimization(rowBalanceJson);
        var manualSortLossHigh = (c.ManualSortLossPct ?? 0m) >= 5m;
        var visDefectsHigh = (c.VisDefectRatePct ?? 0m) >= 3m;
        var giveawayHigh = (c.GiveawayKg ?? 0m) > 0m && c.AverageBoxWeightG.HasValue && limits?.PackAverageWeightTargetG.HasValue == true && c.AverageBoxWeightG.Value > limits.PackAverageWeightTargetG.Value;

        if (underweight)
            Add("UNDERWEIGHT_RISK", 1, "critical", "Stop giveaway optimization: underweight boxes exist or are predicted.", $"Underweight boxes: {c.UnderweightBoxCount}; risk: {c.UnderweightRiskPct:0.##}%", true, "Do not lower packaging target. Stabilize dimensions/weights and protect minimum box weight first.");
        if (p3OutOfSpec)
            Add("P3_DIMENSIONAL_NONCOMPLIANCE", 2, "high", "P3 dimensions are outside masterdata limits.", $"P3 out-of-spec rate: {c.P3RejectRatePct:0.##}%", true, "Correct product dimensions to masterdata min/max before packaging target optimization.");
        if (ProcessContextLikelyInfluencing(processContextJson, c))
            Add("PROCESS_TELEMETRY_OUT_OF_RANGE", 3, "high", "Process/environment telemetry is out of range and coincides with production loss.", ProcessContextEvidence(processContextJson), true, "Check proofer, oven, ambient, humidity, dough temperature, and line speed before changing packaging target.");
        if (rowImbalance)
            Add("ROW_LANE_DIMENSION_IMBALANCE", 4, "high", "P1/P2 dimensions are not uniform across row/lane/position.", "Row/lane balance JSON indicates lateral/middle-side drift or correction required.", true, "Correct row/lane dimensional uniformity before reducing packaging giveaway.");
        if (manualSortLossHigh)
            Add("MANUAL_SORT_LOSS_HIGH", 5, "high", "High product loss between VIS and P3.", $"Manual sort loss: {c.ManualSortLossEstimate ?? 0} products ({c.ManualSortLossPct:0.##}%).", true, "Investigate VIS defects/manual sorting causes; packaging cannot recover products removed before P3.");
        if (visDefectsHigh)
            Add("VIS_DEFECT_RATE_HIGH", 6, "medium", "VIS/VIES defect rate is elevated.", $"VIS defect rate: {c.VisDefectRatePct:0.##}%.", true, "Reduce defect causes before aggressive throughput or packaging target changes.");
        if (giveawayHigh)
            Add("PACKAGING_GIVEAWAY", 7, "medium", "Packaging giveaway is above target after upstream checks.", $"Giveaway: {c.GiveawayKg:0.###} kg; average box: {c.AverageBoxWeightG:0.##} g.", false, "Review cautious packaging target optimization only if higher-priority dimensional/sorting/underweight issues are clear.");
        if (priorities.Count == 0)
            Add("STABLE_MONITOR", 9, "info", "No dominant loss driver detected in this cohort.", "No underweight, P3 dimensional, process telemetry, row/lane, manual sort, VIS defect, or giveaway priority exceeded configured thresholds.", false, "Continue monitoring and compare against stable cohorts.");

        var dominant = priorities.OrderBy(x => (int)x.GetType().GetProperty("rank")!.GetValue(x)!).First();
        var code = (string)dominant.GetType().GetProperty("code")!.GetValue(dominant)!;
        var title = (string)dominant.GetType().GetProperty("title")!.GetValue(dominant)!;
        var blocks = priorities.Any(x => (bool)x.GetType().GetProperty("blocksPackagingOptimization")!.GetValue(x)! && (int)x.GetType().GetProperty("rank")!.GetValue(x)! <= 5);
        var json = AICohortJson.Json(new
        {
            dominantProblem = new { code, title, blocksPackagingTargetReduction = blocks },
            operatingGoal = "Minimize total production loss while never allowing underweight boxes.",
            interpretation = "P1/P2 dimensional uniformity, VIS defects, VIS-to-P3 loss, P3 dimensional compliance, and packaging giveaway are evaluated together for the same 10-minute cohort.",
            priorityOrder = new[]
            {
                "Underweight risk / legal minimum protection",
                "P3 dimensional compliance to masterdata",
                "Process/environment telemetry only when out-of-range and coinciding with actual loss",
                "P1/P2 row-lane dimensional uniformity",
                "VIS-to-P3 manual sorting loss",
                "VIS/VIES defect rate",
                "Packaging giveaway / overweight"
            },
            priorities,
            packagingOptimizationAllowed = !blocks,
            advisoryOnly = true,
            processContext = string.IsNullOrWhiteSpace(processContextJson) ? (JsonElement?)null : JsonDocument.Parse(processContextJson).RootElement,
            rule = "If an upstream dimensional, process, sorting, quality, or underweight issue is dominant, do not recommend lowering packaging target; identify the upstream root cause first."
        });
        return new DecisionPriorityResult(code, title, json);
    }

    private static bool ProcessContextLikelyInfluencing(string? processContextJson, AICohortFlowWindow c)
    {
        if (string.IsNullOrWhiteSpace(processContextJson)) return false;
        var actualLossOrVariation = (c.P3RejectRatePct ?? 0m) > 0m
            || (c.ManualSortLossPct ?? 0m) >= 5m
            || (c.VisDefectRatePct ?? 0m) >= 3m
            || (c.GiveawayKg ?? 0m) > 0m
            || c.UnderweightBoxCount > 0;
        if (!actualLossOrVariation) return false;
        try
        {
            using var doc = JsonDocument.Parse(processContextJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("stageInfluence", out var stages) && stages.ValueKind == JsonValueKind.Array)
            {
                foreach (var stage in stages.EnumerateArray())
                    if (stage.TryGetProperty("likelyInfluencing", out var li) && li.ValueKind is JsonValueKind.True) return true;
            }
            if (root.TryGetProperty("hasSevereOutOfRange", out var severe) && severe.ValueKind is JsonValueKind.True) return true;
            if (root.TryGetProperty("outOfRangeMetricCount", out var count) && count.TryGetInt32(out var n) && n >= 2) return true;
        }
        catch (JsonException) { return false; }
        return false;
    }

    private static string ProcessContextEvidence(string? processContextJson)
    {
        if (string.IsNullOrWhiteSpace(processContextJson)) return "Process/environment telemetry is unavailable or not parseable.";
        try
        {
            using var doc = JsonDocument.Parse(processContextJson);
            var root = doc.RootElement;
            var count = root.TryGetProperty("outOfRangeMetricCount", out var c) && c.TryGetInt32(out var n) ? n : 0;
            var severe = root.TryGetProperty("hasSevereOutOfRange", out var s) && s.ValueKind is JsonValueKind.True;
            if (root.TryGetProperty("stageInfluence", out var stages) && stages.ValueKind == JsonValueKind.Array)
            {
                var active = stages.EnumerateArray()
                    .Where(x => x.TryGetProperty("likelyInfluencing", out var li) && li.ValueKind is JsonValueKind.True)
                    .Select(x => x.TryGetProperty("stage", out var st) ? st.GetString() : null)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToArray();
                if (active.Length > 0) return $"Process telemetry is stage-aligned with observed loss at: {string.Join(", ", active)}.";
            }
            if (root.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array && warnings.GetArrayLength() > 0)
                return $"{count} process/environment metric(s) out of range; severe={severe}. {warnings[0].GetString()}";
            return $"{count} process/environment metric(s) out of range; severe={severe}.";
        }
        catch (JsonException)
        {
            return "Process/environment telemetry indicates out-of-range context, but details could not be parsed.";
        }
    }

    private static bool RowLaneBlocksPackagingOptimization(string? rowBalanceJson)
    {
        if (string.IsNullOrWhiteSpace(rowBalanceJson)) return false;
        try
        {
            using var doc = JsonDocument.Parse(rowBalanceJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("dimensionUniformity", out var dim))
            {
                if (dim.TryGetProperty("requiresLateralCorrection", out var requires) && requires.ValueKind is JsonValueKind.True) return true;
                if (dim.TryGetProperty("maxPositionVolumeDeviationPct", out var dev) && dev.TryGetDecimal(out var value) && Math.Abs(value) >= 1.5m) return true;
            }
            var pattern = root.TryGetProperty("dominantPattern", out var p) ? p.GetString() ?? string.Empty : string.Empty;
            return pattern.Contains("smaller", StringComparison.OrdinalIgnoreCase) || pattern.Contains("drift", StringComparison.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return rowBalanceJson.Contains("requiresLateralCorrection", StringComparison.OrdinalIgnoreCase)
                || rowBalanceJson.Contains("left_side_smaller", StringComparison.OrdinalIgnoreCase)
                || rowBalanceJson.Contains("right_side_smaller", StringComparison.OrdinalIgnoreCase)
                || rowBalanceJson.Contains("left_to_right_drift", StringComparison.OrdinalIgnoreCase);
        }
    }

    private static bool DecisionBlocksPackagingOptimization(AICohortFlowWindow c)
    {
        if (!string.IsNullOrWhiteSpace(c.DominantProblemCode))
            return c.DominantProblemCode is "UNDERWEIGHT_RISK" or "P3_DIMENSIONAL_NONCOMPLIANCE" or "PROCESS_TELEMETRY_OUT_OF_RANGE" or "ROW_LANE_DIMENSION_IMBALANCE" or "MANUAL_SORT_LOSS_HIGH" or "VIS_DEFECT_RATE_HIGH";
        if (!string.IsNullOrWhiteSpace(c.DecisionPriorityJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(c.DecisionPriorityJson);
                if (doc.RootElement.TryGetProperty("packagingOptimizationAllowed", out var allowed) && allowed.ValueKind is JsonValueKind.False) return true;
            }
            catch (JsonException) { }
        }
        return (c.UnderweightBoxCount > 0 || (c.UnderweightRiskPct ?? 0m) > 0m || (c.P3RejectRatePct ?? 0m) > 0m || (c.ManualSortLossPct ?? 0m) >= 5m || (c.VisDefectRatePct ?? 0m) >= 3m);
    }

    private static object MaturityState(AICohortFlowWindow c, DateTime nowUtc)
    {
        var downstreamReady = c.ExpectedDownstreamReadyAtUtc.HasValue && c.ExpectedDownstreamReadyAtUtc.Value <= nowUtc;
        var staleIncomplete = c.IsPartial && c.ExpectedDownstreamReadyAtUtc.HasValue && c.ExpectedDownstreamReadyAtUtc.Value <= nowUtc;
        var bucketAgeMinutes = Math.Max(0, Math.Round((nowUtc - c.BucketStartUtc).TotalMinutes, 1));
        var label = c.IsMatured && !c.IsPartial
            ? "mature"
            : staleIncomplete
                ? "stale_incomplete"
                : c.IsPartial
                    ? "partial_waiting_downstream"
                    : bucketAgeMinutes < 20
                        ? "early_signal"
                        : "not_mature";
        return new
        {
            label,
            bucketAgeMinutes,
            isMatured = c.IsMatured,
            isPartial = c.IsPartial,
            expectedDownstreamReadyAtUtc = c.ExpectedDownstreamReadyAtUtc,
            downstreamReady,
            staleIncomplete,
            explanation = label switch
            {
                "mature" => "Server evidence says the cohort is mature and not partial.",
                "stale_incomplete" => "The cohort is old enough for downstream data, but it remains incomplete or ambiguous.",
                "partial_waiting_downstream" => "The cohort is partial and is still waiting for downstream evidence.",
                "early_signal" => "Early signal only; downstream evidence is not mature.",
                _ => "The cohort is not mature enough for fine-tuning advice."
            }
        };
    }

    private static (bool IsStable, int SampleCount) SignalStability(AICohortFlowWindow c)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(c.BenchmarkComparisonJson) ? "{}" : c.BenchmarkComparisonJson);
            if (doc.RootElement.TryGetProperty("signalStability", out var stability))
            {
                var isStable = stability.TryGetProperty("isStable", out var stableProp) && stableProp.ValueKind == JsonValueKind.True;
                var sampleCount = stability.TryGetProperty("sampleCount", out var countProp) && countProp.ValueKind == JsonValueKind.Number ? countProp.GetInt32() : 0;
                return (isStable, sampleCount);
            }
        }
        catch (JsonException) { }
        return (false, 0);
    }

    private static string PredictionSnapshot(AICohortFlowWindow c, AITrustResult trust, AIPackagingMatchResult pack, AICohortMatchingMode p3Mode, P3InferenceQuality p3Inference) => AICohortJson.Json(new
    {
        status = "available_after_fine_tune_review",
        maturity = trust.Classification,
        trustRate = trust.Rate,
        p3MatchingMode = p3Mode.ToString(),
        p3CountWindowQualityScore = p3Inference.QualityScore,
        p3CountWindowStatus = p3Inference.Status,
        packagingStatus = pack.PackagingStatus,
        expectedDownstreamReadyAtUtc = c.ExpectedDownstreamReadyAtUtc,
        lowTrustPrediction = trust.Rate < 60m || p3Inference.BlocksAdvice,
        message = trust.Rate < 60m || p3Inference.BlocksAdvice ? "Low-trust prediction because P3/packaging evidence is inferred, weak, ambiguous, or not fully mature." : "Prediction is available for cautious fine-tuning with a later verification window.",
        advisoryOnly = true
    });

    private static string Alerts(AICohortFlowWindow c, ProductProcessLimits? l, string rowBalanceJson, string benchmarkJson)
    {
        var a = new List<object>();
        if (c.TrustRate < 50m) a.Add(new { code = "LOW_TRUST", severity = "watch", message = c.TrustExplanation });
        if (string.Equals(c.DataQualityStatus, "warnings_or_partial", StringComparison.OrdinalIgnoreCase)) a.Add(new { code = "DATA_QUALITY_WARNING", severity = "watch", message = "Data quality warnings or partial cohort evidence were detected; treat recommendations conservatively." });
        if (string.Equals(c.NoAdviceReasonCode, "cohort_evidence_incomplete_or_low_trust", StringComparison.OrdinalIgnoreCase) && c.P3Count <= 0) a.Add(new { code = "P3_NOT_AVAILABLE", severity = "watch", message = "P3 evidence is missing/unavailable for this cohort; no P3 identity is inferred." });
        if (c.EvidenceJson.Contains("\"P3_WINDOW_CONTAMINATED_OR_OVERLAPPING\"", StringComparison.Ordinal))
            a.Add(new { code = "P3_WINDOW_CONTAMINATION", severity = "warning", message = "Observed P3 count exceeds the upstream cohort; downstream output is not reliable. Check overlap and the configured delay." });
        if (string.Equals(c.DominantProblemCode, "MANUAL_SORT_LOSS_HIGH", StringComparison.OrdinalIgnoreCase)) a.Add(new { code = "P3_LOW_OUTPUT_OR_MANUAL_SORT_LOSS_HIGH", severity = "watch", message = "P3 observed output is below VIS/VIES count after manual sorting; investigate manual sorting loss before packaging optimization." });
        if ((c.UnderweightRiskPct ?? 0m) > 0m) a.Add(new { code = "UNDERWEIGHT_RISK", severity = "critical", message = $"{c.UnderweightRiskPct:0.##}% boxes under minimum." });
        if (l?.PackAverageWeightMaxG is decimal maxBoxWeight && c.AverageBoxWeightG.HasValue && c.AverageBoxWeightG.Value > maxBoxWeight) a.Add(new { code = "BOX_AVG_OVER_MAX", severity = "warning", message = "Average box weight is above masterdata max." });
        if (l?.PackAverageWeightTargetG is decimal targetBoxWeight && c.AverageBoxWeightG.HasValue && c.AverageBoxWeightG.Value > targetBoxWeight) a.Add(new { code = "BOX_AVG_OVER_TARGET", severity = "watch", message = "Average box weight is above masterdata target; check giveaway before recommending any decrease." });
        if ((c.P3RejectRatePct ?? 0m) > 0m) a.Add(new { code = "P3_DIMENSIONS_OUT_OF_MASTERDATA", severity = "warning", message = $"{c.P3RejectRatePct:0.##}% of observed P3 products are outside masterdata dimensional limits. Correct dimensions before packaging weight optimization." });
        if ((c.GiveawayKg ?? 0m) > 0m) a.Add(new { code = "GIVEAWAY", severity = "watch", message = $"Estimated giveaway {c.GiveawayKg:0.###} kg." });
        if ((c.VisDefectRatePct ?? 0m) >= 3m) a.Add(new { code = "VIS_DEFECT_RATE", severity = "warning", message = "VIS/VIES defect rate elevated." });
        if (l?.ProductsPerHourTarget is decimal targetPph && c.ProductsPerHour.HasValue && c.ProductsPerHour.Value < targetPph) a.Add(new { code = "PRODUCTIVITY_LOW", severity = "watch", message = "Products/hour below target." });
        if (RowLaneBlocksPackagingOptimization(rowBalanceJson)) a.Add(new { code = "ROW_LANE_DIMENSION_IMBALANCE", severity = "warning", message = "P1/P2 dimensions vary by row/lane. Correct lateral/middle-side differences before optimizing packaging weight, otherwise mixed product sizes can cause giveaway or underweight boxes." });
        if (string.Equals(c.BenchmarkGateStatus, "signal_unstable_or_benchmark_not_ready", StringComparison.OrdinalIgnoreCase)) a.Add(new { code = "UNSTABLE_SIGNAL", severity = "watch", message = "Benchmark stability is weak; do not make aggressive adjustments from one cohort." });
        if (c.IsPartial) a.Add(new { code = "PARTIAL_COHORT", severity = "info", message = "Some downstream data is partial or inferred." });
        return AICohortJson.Json(a);
    }

}

public sealed record AIFineTunePackagingPrediction(decimal? ProductsPerHour, decimal? ViesDefectRatePct, decimal AverageBoxWeightG, decimal? UnderweightRiskPct, decimal GiveawayKg, decimal? NetPackagingLossValue, string PredictionTrust, string? Warning);

public sealed class AIFineTunePredictionService
{
    private readonly IConfiguration _configuration;
    public AIFineTunePredictionService(IConfiguration configuration) => _configuration = configuration;
    public decimal MaxAdjustmentStepPct => _configuration.GetValue<decimal?>("Advisor:FineTune:MaxAdjustmentStepPct") ?? 0.60m;
    public decimal MaxLineSpeedChangePct => _configuration.GetValue<decimal?>("Advisor:FineTune:MaxLineSpeedChangePct") ?? 1.00m;
    public decimal MaxTemperatureChangeC => _configuration.GetValue<decimal?>("Advisor:FineTune:MaxTemperatureChangeC") ?? 1.00m;
    public decimal MaxProofingTimeChangeMinutes => _configuration.GetValue<decimal?>("Advisor:FineTune:MaxProofingTimeChangeMinutes") ?? 2.00m;
    public decimal MaxWeightStepG => _configuration.GetValue<decimal?>("Advisor:FineTune:MaxWeightTargetChangeG") ?? 3m;
    public int MinMinutesBetweenSimilarAdvice => _configuration.GetValue<int?>("Advisor:FineTune:MinMinutesBetweenSimilarAdvice") ?? 20;
    public decimal HysteresisDeadbandPct => _configuration.GetValue<decimal?>("Advisor:FineTune:HysteresisDeadbandPct") ?? 0.20m;
    public decimal PackagingSafetyMarginG => _configuration.GetValue<decimal?>("Advisor:FineTune:PackagingSafetyMarginG") ?? 2m;
    public decimal MaxUnderweightRiskPctAllowed => _configuration.GetValue<decimal?>("Advisor:FineTune:MaxUnderweightRiskPctAllowed") ?? 1m;
    public decimal MinimumTrustRateForAdvice => _configuration.GetValue<decimal?>("Advisor:FineTune:MinimumTrustRateForAdvice") ?? 65m;
    public decimal MinimumPackagingQualityScoreForAdvice => _configuration.GetValue<decimal?>("Advisor:FineTune:MinimumPackagingQualityScoreForAdvice") ?? 90m;
    public decimal MinimumP3InferenceQualityScoreForAdvice => _configuration.GetValue<decimal?>("Advisor:FineTune:MinimumP3InferenceQualityScoreForAdvice") ?? 85m;
    public decimal MinimumVisCohortCoveragePctForAdvice => _configuration.GetValue<decimal?>("Advisor:FineTune:MinimumVisCohortCoveragePctForAdvice") ?? 80m;
    public string P3InferredAdvicePolicy => _configuration.GetValue<string>("Advisor:FineTune:P3InferredAdvicePolicy") ?? "ReviewOnlyWhenP3Inferred";
    public bool AllowsConservativeAdviceWithInferredP3 => !string.Equals(P3InferredAdvicePolicy, "ReviewOnlyWhenP3Inferred", StringComparison.OrdinalIgnoreCase);
    public int MinimumStableCohortsForAdvice => _configuration.GetValue<int?>("Advisor:FineTune:MinimumStableCohortsForAdvice") ?? 3;
    public AIFineTunePackagingPrediction PredictPackagingTargetChange(AICohortFlowWindow c, ProductProcessLimits limits, decimal suggestedTarget)
    {
        var currentTarget = limits.PackAverageWeightTargetG ?? c.AverageBoxWeightG ?? suggestedTarget;
        var delta = suggestedTarget - currentTarget;
        var currentGiveaway = c.GiveawayKg ?? 0m;
        var expectedGiveaway = Math.Max(0m, currentGiveaway + delta * Math.Max(1, c.PackagingMatchedBoxCount) / 1000m);
        var expectedRisk = c.UnderweightRiskPct.HasValue ? Math.Min(100m, Math.Max(0m, c.UnderweightRiskPct.Value + (delta < 0 ? Math.Abs(delta) * 0.05m : -delta * 0.03m))) : (decimal?)null;
        return new AIFineTunePackagingPrediction(c.ProductsPerHour, c.VisDefectRatePct, suggestedTarget, expectedRisk, AICohortJson.Round3(expectedGiveaway), c.NetPackagingLossValue, c.TrustRate < 60m ? "low" : "medium", c.TrustRate < 60m ? "Low-trust prediction because packaging has not fully arrived or matching is weak." : null);
    }
}

public sealed class AIFineTuneRecommendationService
{
    private readonly AppDbContext _db;
    private readonly AIFineTunePredictionService _prediction;
    public AIFineTuneRecommendationService(AppDbContext db, AIFineTunePredictionService prediction) { _db = db; _prediction = prediction; }

    public async Task<object> ReviewAsync(AIFineTuneReviewRequest req, CancellationToken ct)
    {
        var c = await ResolveCohortAsync(req, ct);
        if (c == null) return new { status = "no_cohort", adviceAvailable = false, reason = "Run Review last 10 minutes first." };
        var nowUtc = req.NowUtc ?? DateTime.UtcNow;
        var refreshRecommended = c.IsPartial || !c.IsMatured || (c.ExpectedDownstreamReadyAtUtc.HasValue && c.ExpectedDownstreamReadyAtUtc.Value <= nowUtc);
        var selectedById = req.CohortFlowWindowId.HasValue;
        return new
        {
            status = "review_ready",
            advisoryOnly = true,
            cohort = c,
            selectedCohortFlowWindowId = c.Id,
            evidenceSelectionMode = selectedById ? "explicit_cohort_id" : "run_resolution_fallback",
            canCreateAdvice = IsEligibleForAdvice(c).Eligible,
            fineTunePolicy = FineTunePolicy(),
            maturity = c.IsMatured ? "mature" : "early_or_partial",
            maturityState = MaturityState(c, nowUtc),
            noAdviceReasons = NoAdviceReasons(c),
            refreshPerformed = false,
            refreshRecommended,
            refreshEndpoint = "POST /ai-advisor/cohorts/refresh-mature",
            evidenceBoundary = "Fine-tune review reads the selected stored AI cohort evidence and does not silently refresh or modify production. Prefer passing cohortFlowWindowId so advice cannot resolve to a different cohort."
        };
    }

    public async Task<object> CreateAdviceAsync(AIFineTuneReviewRequest req, CancellationToken ct)
    {
        var c = await ResolveCohortAsync(req, ct);
        if (c == null) return new { status = "no_cohort", adviceAvailable = false, reason = "Run Review last 10 minutes first." };
        var selectedById = req.CohortFlowWindowId.HasValue;
        var duplicateCutoff = DateTime.UtcNow.AddMinutes(-Math.Max(1, _prediction.MinMinutesBetweenSimilarAdvice));
        var existingRecent = await _db.AIFineTuneRecommendations.AsNoTracking()
            .Where(x => x.CohortFlowWindowId == c.Id && x.RecommendationCreatedAtUtc >= duplicateCutoff)
            .OrderByDescending(x => x.RecommendationCreatedAtUtc)
            .FirstOrDefaultAsync(ct);
        if (existingRecent != null)
        {
            return new
            {
                status = "advice_already_exists_for_current_cohort",
                advisoryOnly = true,
                recommendation = existingRecent,
                selectedCohortFlowWindowId = c.Id,
                evidenceSelectionMode = selectedById ? "explicit_cohort_id" : "run_resolution_fallback",
                fineTunePolicy = FineTunePolicy(),
                maturityState = MaturityState(c, req.NowUtc ?? DateTime.UtcNow),
                refreshPerformed = false,
                duplicateSuppressed = true,
                message = "A recent fine-tuning recommendation already exists for this cohort. This suppresses double-click/concurrent duplicate advice records."
            };
        }

        var product = await _db.Products.AsNoTracking().Include(x => x.ProcessLimits).FirstAsync(x => x.Id == c.ProductId, ct);
        var rec = product.ProcessLimits == null ? NoAdvice(c, "masterdata_missing", "Masterdata process/packaging limits are missing.") : await BuildAsync(c, product.ProcessLimits, ct);
        _db.AIFineTuneRecommendations.Add(rec);
        await _db.SaveChangesAsync(ct);
        return new
        {
            status = rec.AdviceAvailable ? "advice_created" : "no_advice",
            advisoryOnly = true,
            recommendation = rec,
            selectedCohortFlowWindowId = c.Id,
            evidenceSelectionMode = selectedById ? "explicit_cohort_id" : "run_resolution_fallback",
            fineTunePolicy = FineTunePolicy(),
            maturityState = MaturityState(c, req.NowUtc ?? DateTime.UtcNow),
            refreshPerformed = false,
            evidenceBoundary = "Advice creation uses the selected stored AI cohort evidence only and never modifies machines, recipes, or production settings."
        };
    }

    private object FineTunePolicy() => new
    {
        p3Policy = _prediction.P3InferredAdvicePolicy,
        conservativeAdviceAllowed = _prediction.AllowsConservativeAdviceWithInferredP3,
        minimumTrustRateForAdvice = _prediction.MinimumTrustRateForAdvice,
        minimumVisCohortCoveragePctForAdvice = _prediction.MinimumVisCohortCoveragePctForAdvice,
        minimumP3InferenceQualityScoreForAdvice = _prediction.MinimumP3InferenceQualityScoreForAdvice,
        minimumPackagingQualityScoreForAdvice = _prediction.MinimumPackagingQualityScoreForAdvice,
        minimumStableCohortsForAdvice = _prediction.MinimumStableCohortsForAdvice,
        rule = _prediction.AllowsConservativeAdviceWithInferredP3
            ? "Conservative advice has been explicitly enabled. It is still allowed only when P1/P2 are strict, VIS time-count cohort coverage is strong, P3 count-window quality and packaging quality are high, the signal is stable, and human approval is required."
            : "Default safety policy is review-only: AI can review the 10-minute cohort, but fine-tuning advice is disabled unless inferred downstream advice is explicitly enabled and approved."
    };

    private static bool HasDataQualityWarning(string? evidenceJson, string? alertJson)
    {
        if (!string.IsNullOrWhiteSpace(alertJson) && alertJson.Contains("DATA_QUALITY_WARNING", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.IsNullOrWhiteSpace(evidenceJson)) return false;
        try
        {
            using var doc = JsonDocument.Parse(evidenceJson);
            if (!doc.RootElement.TryGetProperty("dataQuality", out var dq)) return false;
            if (dq.TryGetProperty("severeFlags", out var severe) && severe.ValueKind == JsonValueKind.Array && severe.GetArrayLength() > 0) return true;
            if (dq.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array && warnings.GetArrayLength() > 0) return true;
            return false;
        }
        catch (JsonException)
        {
            return true;
        }
    }

    private static bool HasWeakPackagingEvidence(string? packagingMatchJson)
    {
        if (string.IsNullOrWhiteSpace(packagingMatchJson)) return false;
        try
        {
            using var doc = JsonDocument.Parse(packagingMatchJson);
            var root = doc.RootElement;
            var status = root.TryGetProperty("status", out var statusEl) ? statusEl.GetString() ?? string.Empty : string.Empty;
            if (status.Contains("Partial", StringComparison.OrdinalIgnoreCase) || status.Contains("Ambiguous", StringComparison.OrdinalIgnoreCase) || status.Contains("Only", StringComparison.OrdinalIgnoreCase)) return true;
            if (root.TryGetProperty("packagingQualityScore", out var scoreEl) && scoreEl.TryGetDecimal(out var score) && score < 90m) return true;
            return false;
        }
        catch (JsonException)
        {
            return true;
        }
    }

    public async Task<object> GetHistoryAsync(AICohortHistoryRequest req, CancellationToken ct)
    {
        var q = _db.AIFineTuneRecommendations.AsNoTracking().AsQueryable();
        if (req.RunId.HasValue) q = q.Where(x => x.RunId == req.RunId.Value); if (req.ProductId.HasValue) q = q.Where(x => x.ProductId == req.ProductId.Value);
        return await q.OrderByDescending(x => x.RecommendationCreatedAtUtc).Take(Math.Min(250, Math.Max(1, req.MaxResults))).ToListAsync(ct);
    }

    public async Task<object> GetNoAdviceAnalyticsAsync(AICohortHistoryRequest req, CancellationToken ct)
    {
        var q = _db.AIFineTuneRecommendations.AsNoTracking().Where(x => !x.AdviceAvailable).AsQueryable();
        if (req.RunId.HasValue) q = q.Where(x => x.RunId == req.RunId.Value);
        if (req.ProductId.HasValue) q = q.Where(x => x.ProductId == req.ProductId.Value);
        var max = Math.Min(500, Math.Max(1, req.MaxResults));
        var rows = await q.OrderByDescending(x => x.RecommendationCreatedAtUtc).Take(max).ToListAsync(ct);
        var byReason = rows
            .GroupBy(x => string.IsNullOrWhiteSpace(x.NoAdviceReason) ? "unknown" : x.NoAdviceReason!)
            .OrderByDescending(g => g.Count())
            .Select(g => new { reason = g.Key, count = g.Count(), latestAtUtc = g.Max(x => x.RecommendationCreatedAtUtc) })
            .ToList();
        return new
        {
            status = "ok",
            advisoryOnly = true,
            sampleSize = rows.Count,
            byReason,
            latest = rows.Take(20).Select(x => new { x.Id, x.CohortFlowWindowId, x.RunId, x.ProductId, x.NoAdviceReason, x.ProbableCause, x.TrustRate, x.RecommendationCreatedAtUtc }),
            operatorMessage = rows.Count == 0
                ? "No no-advice records are available in the selected sample."
                : "No-advice analytics explains why AI Advisor stayed silent. Repeated reasons usually indicate data quality, downstream matching, stability, or masterdata readiness work rather than a need for aggressive tuning.",
            pilotUse = "Track this during shadow-mode pilot. If the same reason dominates for multiple hours, investigate the data source or process evidence before asking for advice."
        };
    }

    private async Task<AICohortFlowWindow?> ResolveCohortAsync(AIFineTuneReviewRequest req, CancellationToken ct)
    {
        if (req.CohortFlowWindowId.HasValue) return await _db.AICohortFlowWindows.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.CohortFlowWindowId.Value, ct);
        var q = _db.AICohortFlowWindows.AsNoTracking().AsQueryable();
        if (req.RunId.HasValue) q = q.Where(x => x.RunId == req.RunId.Value);
        var nowUtc = req.NowUtc ?? DateTime.UtcNow;
        // Step 3 hardening: do not take the latest 250 first and then filter in memory.
        // That can hide the best mature cohort when many partial/early windows exist.
        var matureCandidates = await q
            .Where(x => x.IsMatured && !x.IsPartial && x.TrustRate >= 55m)
            .OrderByDescending(x => x.BucketEndUtc)
            .Take(1000)
            .ToListAsync(ct);
        var mature = matureCandidates
            .OrderByDescending(x => MaturityTier(x, nowUtc))
            .ThenByDescending(x => x.BucketEndUtc)
            .FirstOrDefault();
        if (mature != null) return mature;
        return await q.OrderByDescending(x => x.BucketEndUtc).FirstOrDefaultAsync(ct);
    }

    private static object MaturityState(AICohortFlowWindow c, DateTime nowUtc)
    {
        var downstreamReady = c.ExpectedDownstreamReadyAtUtc.HasValue && c.ExpectedDownstreamReadyAtUtc.Value <= nowUtc;
        var staleIncomplete = c.IsPartial && c.ExpectedDownstreamReadyAtUtc.HasValue && c.ExpectedDownstreamReadyAtUtc.Value <= nowUtc;
        var bucketAgeMinutes = Math.Max(0, Math.Round((nowUtc - c.BucketStartUtc).TotalMinutes, 1));
        var label = c.IsMatured && !c.IsPartial
            ? "mature"
            : staleIncomplete
                ? "stale_incomplete"
                : c.IsPartial
                    ? "partial_waiting_downstream"
                    : bucketAgeMinutes < 20
                        ? "early_signal"
                        : "not_mature";
        return new
        {
            label,
            bucketAgeMinutes,
            isMatured = c.IsMatured,
            isPartial = c.IsPartial,
            expectedDownstreamReadyAtUtc = c.ExpectedDownstreamReadyAtUtc,
            downstreamReady,
            staleIncomplete,
            explanation = label switch
            {
                "mature" => "Server evidence says the cohort is mature and not partial.",
                "stale_incomplete" => "The cohort is old enough for downstream data, but it remains incomplete or ambiguous.",
                "partial_waiting_downstream" => "The cohort is partial and is still waiting for downstream evidence.",
                "early_signal" => "Early signal only; downstream evidence is not mature.",
                _ => "The cohort is not mature enough for fine-tuning advice."
            }
        };
    }

    private static int MaturityTier(AICohortFlowWindow c, DateTime nowUtc)
    {
        if (!c.IsMatured || c.IsPartial) return 0;
        var minutes = Math.Max(0, (nowUtc - c.BucketStartUtc).TotalMinutes);
        if (minutes >= 80) return 80;
        if (minutes >= 60) return 60;
        if (minutes >= 40) return 40;
        if (minutes >= 20) return 20;
        return 0;
    }

    private static bool DecisionBlocksPackagingOptimization(AICohortFlowWindow c)
    {
        if (!string.IsNullOrWhiteSpace(c.DominantProblemCode))
            return c.DominantProblemCode is "UNDERWEIGHT_RISK" or "P3_DIMENSIONAL_NONCOMPLIANCE" or "PROCESS_TELEMETRY_OUT_OF_RANGE" or "ROW_LANE_DIMENSION_IMBALANCE" or "MANUAL_SORT_LOSS_HIGH" or "VIS_DEFECT_RATE_HIGH";
        if (!string.IsNullOrWhiteSpace(c.DecisionPriorityJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(c.DecisionPriorityJson);
                if (doc.RootElement.TryGetProperty("packagingOptimizationAllowed", out var allowed) && allowed.ValueKind is JsonValueKind.False) return true;
            }
            catch (JsonException) { }
        }
        return (c.UnderweightBoxCount > 0 || (c.UnderweightRiskPct ?? 0m) > 0m || (c.P3RejectRatePct ?? 0m) > 0m || (c.ManualSortLossPct ?? 0m) >= 5m || (c.VisDefectRatePct ?? 0m) >= 3m);
    }

    private async Task<AIFineTuneRecommendation> BuildAsync(AICohortFlowWindow c, ProductProcessLimits limits, CancellationToken ct)
    {
        var limitations = NoAdviceReasons(c).ToList();
        var gate = IsEligibleForAdvice(c);
        if (!gate.Eligible)
            return NoAdvice(c, gate.Code, gate.Reason, limitations);
        if ((c.UnderweightRiskPct ?? 0m) > _prediction.MaxUnderweightRiskPctAllowed)
            return NoAdvice(c, "underweight_risk_too_high", "AI does not recommend lowering the weight target because current underweight risk exceeds the safe threshold.", limitations);
        if (DecisionBlocksPackagingOptimization(c))
            return NoAdvice(c, "dominant_evidence_gate_blocks_numeric_action", $"Numeric action is blocked because the dominant observed issue is {c.DominantProblemCode ?? "a dimensional/sorting/quality evidence gate"}. If P3 or packaging has not arrived yet, treat it as pending downstream evidence, not loss.", limitations);
        if (limits.PackAverageWeightTargetG.HasValue && limits.PackAverageWeightMinG.HasValue && c.AverageBoxWeightG.HasValue && c.AverageBoxWeightG.Value > limits.PackAverageWeightTargetG.Value)
        {
            var current = limits.PackAverageWeightTargetG.Value;
            var observedDeviationPct = current == 0m ? 0m : Math.Abs((c.AverageBoxWeightG.Value - current) / current) * 100m;
            if (observedDeviationPct < _prediction.HysteresisDeadbandPct)
                return NoAdvice(c, "hysteresis_deadband", "The deviation from target is inside the hysteresis deadband; no adjustment is recommended from a single cohort.", limitations);
            var inCooldown = await _db.AIFineTuneRecommendations.AsNoTracking().AnyAsync(x => x.ProductId == c.ProductId && x.SuggestedParameter == "PackAverageWeightTargetG" && x.RecommendationCreatedAtUtc >= DateTime.UtcNow.AddMinutes(-_prediction.MinMinutesBetweenSimilarAdvice), ct);
            if (inCooldown)
                return NoAdvice(c, "cooldown_active", "A similar recommendation already exists recently; wait for the verification window before creating another one.", limitations);
            var pctStep = Math.Max(0.1m, current * _prediction.MaxAdjustmentStepPct / 100m);
            var step = Math.Min(_prediction.MaxWeightStepG, pctStep);
            var suggested = Math.Max(limits.PackAverageWeightMinG.Value + _prediction.PackagingSafetyMarginG, current - step);
            if (suggested >= current) return NoAdvice(c, "underweight_safety_margin", "Weight target cannot be lowered without crossing the safety margin.", limitations);
            var outside = suggested < limits.PackAverageWeightMinG.Value || (limits.PackAverageWeightMaxG.HasValue && suggested > limits.PackAverageWeightMaxG.Value);
            var expected = _prediction.PredictPackagingTargetChange(c, limits, suggested);
            if (expected.UnderweightRiskPct.HasValue && expected.UnderweightRiskPct.Value > _prediction.MaxUnderweightRiskPctAllowed)
                return NoAdvice(c, "predicted_underweight_risk_too_high", "Fine-tuning advice is blocked because the predicted underweight risk after the suggested target reduction would exceed the configured safe threshold.", limitations);
            return Advice(c, "Box average weight is above target while underweight risk remains within the safe threshold.", "Matched packaging boxes show giveaway against PackAverageWeightTargetG.", "PackAverageWeightTargetG", current, suggested, limits.PackAverageWeightMinG, limits.PackAverageWeightMaxG, expected, outside, outside ? "The proposal is outside the configured masterdata limit. It requires specialist/QA/Production Manager approval. Do not apply automatically." : null, limitations);
        }
        if ((c.VisDefectRatePct ?? 0m) >= 3m) return NoAdvice(c, "vies_defects_elevated", "VIES defect rate is elevated; avoid aggressive changes until defects stabilize.", limitations);
        return NoAdvice(c, "deviation_not_actionable", "No fine-tuning advice was generated: data may be partial, matching weak, signal unstable, or deviation not material.", limitations);
    }

    private (bool Eligible, string Code, string Reason) IsEligibleForAdvice(AICohortFlowWindow c)
    {
        if (c.P1Count < 5)
            return (false, "low_trust", "Data volume is too low for fine-tuning advice.");
        if (!c.IsMatured)
            return (false, "cohort_not_mature", "Fine-tuning advice is blocked because the cohort is not mature yet; review is allowed, but advice must wait for downstream evidence.");
        if (c.IsPartial)
            return (false, "cohort_partial", "Fine-tuning advice is blocked because the cohort is partial or has unresolved downstream evidence.");
        if (!_prediction.AllowsConservativeAdviceWithInferredP3)
            return (false, "p3_inferred_review_only_policy", "Fine-tuning advice is disabled because P3 is inferred-only on this line under the configured safety policy. Review remains available.");
        if (c.TrustRate < _prediction.MinimumTrustRateForAdvice)
            return (false, "trust_below_advice_threshold", $"Fine-tuning advice requires TrustRate >= {_prediction.MinimumTrustRateForAdvice:0.#}% after all evidence gates.");
        var visGate = VisSequenceGate(c);
        if (!visGate.Ok)
            return (false, "vis_cohort_evidence_too_weak", $"Fine-tuning advice requires sufficient VIS/VIES time-count cohort coverage before manual sorting. {visGate.Reason}");
        var p3Quality = P3InferenceQualityScore(c);
        if (!p3Quality.HasValue || p3Quality.Value < _prediction.MinimumP3InferenceQualityScoreForAdvice || P3InferenceBlocksAdvice(c))
            return (false, "p3_inference_quality_too_low", $"Fine-tuning advice requires P3 inference quality score >= {_prediction.MinimumP3InferenceQualityScoreForAdvice:0.#} and no contamination/overlap risk.");
        if (c.PackagingMatchedBoxCount <= 0 || c.MatchingMode is AICohortMatchingMode.Partial or AICohortMatchingMode.NotAvailable)
            return (false, "packaging_match_weak", "Fine-tuning advice is blocked because packaging evidence is partial, ambiguous, weights-only, load-only, or not yet available.");
        var packagingQuality = PackagingQualityScore(c);
        if (!packagingQuality.HasValue || packagingQuality.Value < _prediction.MinimumPackagingQualityScoreForAdvice)
            return (false, "packaging_quality_too_low", $"Fine-tuning advice requires packaging quality score >= {_prediction.MinimumPackagingQualityScoreForAdvice:0.#}. Current packaging evidence is not strong enough.");
        var stability = SignalStability(c);
        if (!stability.IsStable || stability.SampleCount < _prediction.MinimumStableCohortsForAdvice)
            return (false, "signal_unstable_or_benchmark_not_ready", $"Fine-tuning advice requires a stable signal across at least {_prediction.MinimumStableCohortsForAdvice} mature trusted cohorts.");
        if (HasSevereDataQualityWarning(c))
            return (false, "data_quality_risk", "Fine-tuning advice is blocked because severe data-quality warnings exist for the cohort.");
        return (true, "ok", "eligible");
    }

    private (bool Ok, string Reason) VisSequenceGate(AICohortFlowWindow c)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(c.EvidenceJson) ? "{}" : c.EvidenceJson);
            if (doc.RootElement.TryGetProperty("vis", out var vis))
            {
                var matching = vis.TryGetProperty("matching", out var m) ? m.GetString() : null;
                var coverage = vis.TryGetProperty("cohortCoveragePct", out var cov) && cov.ValueKind == JsonValueKind.Number && cov.TryGetDecimal(out var value) ? value : (decimal?)null;
                if (string.Equals(matching, "time_count_cohort_fast_flow", StringComparison.OrdinalIgnoreCase) && coverage.HasValue && coverage.Value >= _prediction.MinimumVisCohortCoveragePctForAdvice)
                    return (true, "VIS/VIES time-count cohort coverage is strong enough for conservative advice.");
                return (false, $"VIS matching mode is '{matching ?? "unknown"}' and cohort coverage is {(coverage.HasValue ? coverage.Value.ToString("0.#") + "%" : "unknown")}. Review is allowed, but advice is blocked.");
            }
        }
        catch (JsonException) { }
        return (false, "VIS evidence is missing or unreadable.");
    }

    private static decimal? PackagingQualityScore(AICohortFlowWindow c)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(c.PackagingMatchJson) ? "{}" : c.PackagingMatchJson);
            if (doc.RootElement.TryGetProperty("packagingQualityScore", out var score) && score.ValueKind == JsonValueKind.Number && score.TryGetDecimal(out var value)) return value;
        }
        catch (JsonException) { }
        return null;
    }

    private static decimal? P3InferenceQualityScore(AICohortFlowWindow c)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(c.EvidenceJson) ? "{}" : c.EvidenceJson);
            if (doc.RootElement.TryGetProperty("p3", out var p3) && p3.TryGetProperty("inference", out var inference) && inference.TryGetProperty("qualityScore", out var score) && score.ValueKind == JsonValueKind.Number && score.TryGetDecimal(out var value)) return value;
            if (doc.RootElement.TryGetProperty("dataQuality", out var dataQuality) && dataQuality.TryGetProperty("p3CountWindowQualityScore", out var dqScore) && dqScore.ValueKind == JsonValueKind.Number && dqScore.TryGetDecimal(out var dqValue)) return dqValue;
        }
        catch (JsonException) { }
        return null;
    }

    private static bool P3InferenceBlocksAdvice(AICohortFlowWindow c)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(c.EvidenceJson) ? "{}" : c.EvidenceJson);
            if (doc.RootElement.TryGetProperty("p3", out var p3) && p3.TryGetProperty("inference", out var inference))
            {
                var status = inference.TryGetProperty("status", out var s) ? s.GetString() : null;
                if (string.Equals(status, "P3_WINDOW_CONTAMINATED_OR_OVERLAPPING", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(status, "P3_NOT_ARRIVED_OR_NO_DATA", StringComparison.OrdinalIgnoreCase)) return true;
                if (inference.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array && warnings.GetArrayLength() > 0)
                {
                    foreach (var warning in warnings.EnumerateArray())
                    {
                        var text = warning.GetString() ?? string.Empty;
                        if (text.Contains("contaminated", StringComparison.OrdinalIgnoreCase) || text.Contains("overlap", StringComparison.OrdinalIgnoreCase)) return true;
                    }
                }
            }
        }
        catch (JsonException) { }
        return false;
    }

    private static (bool IsStable, int SampleCount) SignalStability(AICohortFlowWindow c)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(c.BenchmarkComparisonJson) ? "{}" : c.BenchmarkComparisonJson);
            if (doc.RootElement.TryGetProperty("signalStability", out var stability))
            {
                var isStable = stability.TryGetProperty("isStable", out var stableProp) && stableProp.ValueKind == JsonValueKind.True;
                var sampleCount = stability.TryGetProperty("sampleCount", out var countProp) && countProp.ValueKind == JsonValueKind.Number ? countProp.GetInt32() : 0;
                return (isStable, sampleCount);
            }
        }
        catch (JsonException) { }
        return (false, 0);
    }

    private static bool HasSevereDataQualityWarning(AICohortFlowWindow c)
    {
        if (string.IsNullOrWhiteSpace(c.EvidenceJson)) return false;
        var evidence = c.EvidenceJson;
        return evidence.Contains("PieceSeqIndex gap", StringComparison.OrdinalIgnoreCase)
            || evidence.Contains("Duplicate P1 PieceSeqIndex", StringComparison.OrdinalIgnoreCase)
            || evidence.Contains("Out-of-order", StringComparison.OrdinalIgnoreCase)
            || evidence.Contains("sequence coverage", StringComparison.OrdinalIgnoreCase);
    }

    private AIFineTuneRecommendation Advice(AICohortFlowWindow c, string problem, string cause, string parameter, decimal? current, decimal? suggested, decimal? min, decimal? max, object expected, bool outside, string? overrideReason, IReadOnlyCollection<string> limitations) => new()
    {
        CohortFlowWindowId = c.Id, RunId = c.RunId, ProductId = c.ProductId, Problem = problem, ProbableCause = cause, SuggestedParameter = parameter, CurrentValue = current, SuggestedValue = suggested, MasterdataMin = min, MasterdataMax = max, IsOutsideMasterdataLimit = outside, MasterdataLimitBreached = outside, OverrideReason = overrideReason, OverrideApprovalRequired = outside, ExpectedRiskIfApplied = c.UnderweightRiskPct, ExpectedRiskIfNotApplied = c.NetPackagingLossValue, ApprovalRequired = true, AdvisoryOnly = true, AdviceAvailable = true, TrustRate = c.TrustRate, VerificationWindowMinutes = c.IsMatured ? 40 : 60, TrustExplanation = c.TrustExplanation, CurrentJson = AICohortJson.Json(new { c.ProductsPerHour, c.ProducedProductsPerHour, c.P2ConfirmedProductsPerHour, c.VisInspectedProductsPerHour, c.PreManualSortSellableProductsPerHour, c.ManualSortLossEstimate, c.ManualSortLossPct, c.InferredP3OutputPerHour, c.InferredPackagedSellableProductsPerHour, viesDefectRatePct = c.VisDefectRatePct, c.AverageBoxWeightG, c.UnderweightRiskPct, c.GiveawayKg, c.KnownPackagingLossValue, c.NetPackagingLossValue, c.PackagingLossValueCompleteness }), SuggestionJson = AICohortJson.Json(new { parameter, currentValue = current, suggestedValue = suggested, masterdataMin = min, masterdataMax = max, isOutsideMasterdataLimit = outside, approvalRequired = true, advisoryOnly = true }), ExpectedAfterAdjustmentJson = AICohortJson.Json(expected), DeltaJson = AICohortJson.Json(new { value = current.HasValue && suggested.HasValue ? AICohortJson.Round2(suggested.Value - current.Value) : (decimal?)null }), LimitationsJson = AICohortJson.Json(limitations), EvidenceJson = AICohortJson.Json(new { c.Id, c.BucketStartUtc, c.BucketEndUtc, fineTuneConfig = new { maxAdjustmentStepPct = _prediction.MaxAdjustmentStepPct, maxWeightTargetChangeG = _prediction.MaxWeightStepG, hysteresisDeadbandPct = _prediction.HysteresisDeadbandPct, minMinutesBetweenSimilarAdvice = _prediction.MinMinutesBetweenSimilarAdvice, maxLineSpeedChangePct = _prediction.MaxLineSpeedChangePct, maxTemperatureChangeC = _prediction.MaxTemperatureChangeC, maxProofingTimeChangeMinutes = _prediction.MaxProofingTimeChangeMinutes }, safetyBoundary = "Advisory only; no automatic production changes." }), DecisionPolicyStatus = "advisory_only", DataQualityStatus = c.DataQualityStatus, RecommendationVersion = "fine-tune.v2", Source = "ai-fine-tune"
    };
    private AIFineTuneRecommendation NoAdvice(AICohortFlowWindow c, string code, string reason, IReadOnlyCollection<string>? limitations = null) => new() { CohortFlowWindowId = c.Id, RunId = c.RunId, ProductId = c.ProductId, Problem = "No fine-tuning advice generated", ProbableCause = reason, AdviceAvailable = false, NoAdviceReason = code, TrustRate = c.TrustRate, VerificationWindowMinutes = c.IsMatured ? 40 : 60, TrustExplanation = c.TrustExplanation, LimitationsJson = AICohortJson.Json(limitations ?? NoAdviceReasons(c)), EvidenceJson = AICohortJson.Json(new { c.Id, c.BucketStartUtc, c.BucketEndUtc, reason, advisoryOnly = true }), DecisionPolicyStatus = "no_advice_advisory_only", DataQualityStatus = c.DataQualityStatus, RecommendationVersion = "fine-tune.v2", Source = "ai-fine-tune" };
    private IReadOnlyCollection<string> NoAdviceReasons(AICohortFlowWindow c)
    {
        var r = new List<string>();
        if (!_prediction.AllowsConservativeAdviceWithInferredP3)
            r.Add("fine-tuning advice is disabled by policy because P3 is inferred-only on this line");
        if (c.TrustRate < _prediction.MinimumTrustRateForAdvice)
            r.Add($"trust is below the fine-tuning advice threshold ({_prediction.MinimumTrustRateForAdvice:0.#}%)");
        var visGate = VisSequenceGate(c);
        if (!visGate.Ok)
            r.Add("VIS time-count cohort coverage is too weak for conservative advice");
        var p3Quality = P3InferenceQualityScore(c);
        if (!p3Quality.HasValue || p3Quality.Value < _prediction.MinimumP3InferenceQualityScoreForAdvice || P3InferenceBlocksAdvice(c))
            r.Add("P3 count/window plausibility is too low, contaminated, or ambiguous");
        if (!c.IsMatured) r.Add("cohort is not mature yet");
        if ((c.UnderweightRiskPct ?? 0m) > _prediction.MaxUnderweightRiskPctAllowed) r.Add("underweight risk is too high");
        if (c.MatchingMode == AICohortMatchingMode.Partial || c.MatchingMode == AICohortMatchingMode.NotAvailable || c.PackagingMatchedBoxCount <= 0) r.Add("packaging match is partial, ambiguous, or unavailable");
        else if (c.MatchingMode != AICohortMatchingMode.Strict) r.Add("downstream matching is inferred and must be reviewed manually");
        if (c.IsPartial) r.Add("data is partial");
        if (string.Equals(c.BenchmarkGateStatus, "signal_unstable_or_benchmark_not_ready", StringComparison.OrdinalIgnoreCase)) r.Add("signal is unstable or benchmark sample is not ready");
        if (r.Count == 0) r.Add("deviation is not material or signal is not actionable");
        return r;
    }
}
