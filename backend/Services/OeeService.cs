using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Industrial OEE computation:
/// - Availability: based on encoder stop/run time (per segment)
/// - Performance: ideal units (running time / ideal cycle time) vs actual measured units
/// - Quality: good units vs total units (includes pre-line scrap from discarded mixes)
/// 
/// Notes:
/// - Counts are computed up to countsEndUtc (includes WIP drain), while planned time is capped at plannedEndUtc
///   (production end marker) to avoid penalizing the drain time.
/// - Segment mapping (best-effort):
///   seg1 -> P1 counts + P1 tolerances; includes pre-line mix scrap
///   seg2 -> P2 counts + P2 tolerances
///   seg3 -> VIS defects vs expected (P2 counts)
///   seg4 -> P3 counts + P3 tolerances
/// - Bucket modes are intentionally explicit:
///   legacy is the default and preserves current reports; strict is opt-in diagnostics.
/// </summary>
public class OeeService
{
    public static readonly string[] DiscardedDoughWasteTypes = { "MIX_SCRAP", "DISCARDED_DOUGH_BATCH", "BATCH_DISCARDED" };

    private readonly AppDbContext _db;
    public OeeService(AppDbContext db) { _db = db; }

    public record Waterfall(decimal AvailabilityLossMin, decimal PerformanceLossUnits, decimal QualityLossUnits);
    public record SegmentCounts(decimal ActualUnits, decimal IdealUnits, decimal GoodUnits, decimal DefectUnits, decimal OotUnits, decimal PrelineScrapUnits);
    public record SegmentMoney(decimal SpeedLossValue, decimal SpeedLossCost, decimal PrelineScrapValue, decimal DowntimeLossCost, decimal QualityLossCost, decimal ChangeoverLossCost, decimal TotalLossCost);
    public record LossMoneyTotals(decimal SpeedLossValue, decimal SpeedLossCost, decimal DowntimeLossCost, decimal QualityLossCost, decimal PrelineScrapValue, decimal ChangeoverLossCost, decimal TotalLossCost);
    public record SegmentOee(int SegmentId, decimal Availability, decimal Performance, decimal Quality, decimal Oee, Waterfall Waterfall, SegmentCounts Counts, SegmentMoney Monetization);
    public record ProcessLoss(decimal AvgWeightP1_g, decimal AvgWeightP3_g, decimal Delta_g);
    public record ManualSortLoss(decimal VisCount, decimal P3Count, decimal LossUnits, decimal LossPct, decimal ValueLoss);
    public record PackagingLoss(decimal ProductsPerBox, decimal ExpectedFullBoxCount, decimal UnderweightBoxCount, decimal UnderweightFullBoxLossUnits, decimal UnderweightFullBoxLossValue, decimal GiveawayKg, decimal GiveawayValue);
    public record Extras(decimal GiveawayKg, decimal PrelineScrapUnits, decimal PrelineScrapValue, ProcessLoss ProcessLoss, LossMoneyTotals LossMoney, ManualSortLoss ManualSortLoss, PackagingLoss PackagingLoss);
    public record WindowInfo(DateTime FromUtc, DateTime PlannedEndUtc, DateTime CountsEndUtc);
    public record OeeWindowResult(bool Running, Guid RunId, WindowInfo Window, decimal TotalOee, List<SegmentOee> Segments, Extras Extras);
    public enum BucketMode
    {
        // Current behaviour. Each OEE bucket keeps the final run/drain count end.
        // This is retained as the default to avoid changing existing reports.
        Legacy,

        // New opt-in behaviour. Each OEE bucket caps its count window to the bucket end
        // so that early buckets cannot include later production from the same run.
        Strict
    }
    public record BucketCalculationInfo(string Mode, DateTime AvailabilityFromUtc, DateTime AvailabilityToUtc, DateTime CountFromUtc, DateTime CountToUtc, string Notes);
    public record BucketResult(DateTime BucketStartUtc, DateTime BucketEndUtc, List<SegmentOee> Segments, BucketCalculationInfo? Calculation);
    public record OeeRunResult(bool Ok, Guid RunId, Guid ProductId, object Times, OeeWindowResult Totals, int BucketMinutes, string BucketMode, List<BucketResult> Buckets);

    private static Extras EmptyExtras() => new(
        GiveawayKg: 0m,
        PrelineScrapUnits: 0m,
        PrelineScrapValue: 0m,
        ProcessLoss: new ProcessLoss(0m, 0m, 0m),
        LossMoney: new LossMoneyTotals(0m, 0m, 0m, 0m, 0m, 0m, 0m),
        ManualSortLoss: new ManualSortLoss(0m, 0m, 0m, 0m, 0m),
        PackagingLoss: new PackagingLoss(0m, 0m, 0m, 0m, 0m, 0m, 0m));

    public async Task<OeeRunResult> ComputeRun(Guid runId, int bucketMinutes, string bucketMode = "legacy")
    {
        var run = await _db.Runs.AsNoTracking().Include(r => r.Product).FirstOrDefaultAsync(x => x.Id == runId);
        var mode = ParseBucketMode(bucketMode);

        if (run is null) return new OeeRunResult(false, Guid.Empty, Guid.Empty, new { }, new OeeWindowResult(false, Guid.Empty, new WindowInfo(DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow), 0m, new(), EmptyExtras()), bucketMinutes, BucketModeName(mode), new());

        var now = DateTime.UtcNow;
        var plannedEnd = run.ProductionEndUtc ?? (run.EndUtc ?? now);
        var countsEnd = run.EndUtc ?? now;

        var totals = await ComputeWindow(runId, run.StartUtc, plannedEnd, countsEnd);
        var buckets = await ComputeBuckets(run, bucketMinutes, plannedEnd, countsEnd, mode);

        var times = new
        {
            startUtc = run.StartUtc,
            productionEndUtc = run.ProductionEndUtc,
            endUtc = run.EndUtc,
            plannedEndUtc = plannedEnd,
            countsEndUtc = countsEnd
        };

        return new OeeRunResult(true, run.Id, run.ProductId, times, totals, bucketMinutes, BucketModeName(mode), buckets);
    }

    public async Task<OeeWindowResult> ComputeWindow(Guid runId, DateTime fromUtc, DateTime plannedEndUtc, DateTime countsEndUtc)
    {
        var run = await _db.Runs.AsNoTracking().Include(r => r.Product).FirstOrDefaultAsync(x => x.Id == runId);
        if (run is null)
            return new OeeWindowResult(false, Guid.Empty, new WindowInfo(fromUtc, plannedEndUtc, countsEndUtc), 0m, new(), EmptyExtras());

        var product = run.Product;
        var idealCt = Math.Max(0.1m, (decimal)(product?.IdealCycleTimeSec ?? 2));
        var valuePerUnit = product?.ValuePerUnit ?? product?.CostPerUnit ?? 0m;
        var costPerHour = product?.CostPerHour ?? 0m;

        // Tolerances
        var tolerances = await _db.ProductTolerances.AsNoTracking()
            .Where(x => x.ProductId == run.ProductId)
            .ToDictionaryAsync(x => x.Point);

        var processLimits = await _db.ProductProcessLimits.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ProductId == run.ProductId);

        // Segment config for travel-time alignment (P2 -> VIS)
        var segments = await _db.ProductSegments.AsNoTracking()
            .Where(x => x.ProductId == run.ProductId)
            .ToDictionaryAsync(x => x.SegmentId);

        var encSpeeds23 = await _db.EncoderEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.TsUtc >= fromUtc && x.TsUtc <= plannedEndUtc && (x.SegmentId == 2 || x.SegmentId == 3))
            .Select(x => new { x.SegmentId, x.SpeedMps, x.IsStopped })
            .ToListAsync();

        decimal AvgSpeed(int segId)
        {
            var vals = encSpeeds23.Where(e => e.SegmentId == segId && e.SpeedMps > 0.05m && !e.IsStopped).Select(e => e.SpeedMps).ToList();
            if (vals.Count > 0) return vals.Average();
            if (segments.TryGetValue(segId, out var seg) && seg.TargetSpeedMps > 0.05m) return seg.TargetSpeedMps;
            return 0.6m;
        }

        int TravelSecP2ToVis()
        {
            var t = 0m;
            if (segments.TryGetValue(2, out var s2)) t += s2.LengthM / AvgSpeed(2);
            if (segments.TryGetValue(3, out var s3)) t += s3.LengthM / AvgSpeed(3);
            return (int)Math.Round(t);
        }

        var travelP2VisSec = TravelSecP2ToVis();

        // Pre-line scrap from discarded mixes
        var prelineScrapUnits = await _db.BatchWasteEvents.AsNoTracking()
            .Where(x => x.RunId == runId && DiscardedDoughWasteTypes.Contains(x.WasteType) && x.TsUtc >= fromUtc && x.TsUtc <= countsEndUtc)
            .SumAsync(x => (decimal?)x.EquivalentUnits) ?? 0m;
        var prelineScrapValue = await _db.BatchWasteEvents.AsNoTracking()
            .Where(x => x.RunId == runId && DiscardedDoughWasteTypes.Contains(x.WasteType) && x.TsUtc >= fromUtc && x.TsUtc <= countsEndUtc)
            .SumAsync(x => (decimal?)x.ValueLoss) ?? 0m;

        // Production-loss signals used by OEE quality and reporting.
        var visWindowFrom = fromUtc.AddSeconds(travelP2VisSec);
        var visWindowTo = countsEndUtc.AddSeconds(travelP2VisSec);
        var visObservedCount = await _db.VisualDefectEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.TsUtc >= visWindowFrom && x.TsUtc <= visWindowTo)
            .CountAsync();
        var p2CountForVisFallback = await CountUnits(runId, PointCode.P2, fromUtc, countsEndUtc);
        var visCohortCount = Math.Max((decimal)visObservedCount, p2CountForVisFallback);
        var p3CountForWindow = await CountUnits(runId, PointCode.P3, fromUtc, countsEndUtc);
        var manualSortLossUnits = Math.Max(0m, visCohortCount - p3CountForWindow);
        var manualSortLossPct = visCohortCount <= 0 ? 0m : Math.Round((manualSortLossUnits / visCohortCount) * 100m, 2);
        var manualSortLossValue = Math.Round(manualSortLossUnits * valuePerUnit, 2);

        var productsPerBox = Math.Max(1m, processLimits?.PackProductsPerBoxTarget ?? 1m);
        var minBoxWeightG = processLimits?.PackAverageWeightMinG;
        var boxWeights = await _db.PackagingWeightEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.TsUtc >= fromUtc && x.TsUtc <= countsEndUtc)
            .OrderBy(x => x.TsUtc)
            .Select(x => x.WeightG)
            .ToListAsync();
        var expectedFullBoxCount = productsPerBox <= 0 ? 0m : Math.Floor(p3CountForWindow / productsPerBox);
        var selectedBoxWeights = boxWeights.Take((int)Math.Min(boxWeights.Count, expectedFullBoxCount)).ToList();
        var underweightBoxCount = minBoxWeightG.HasValue ? selectedBoxWeights.Count(w => w < minBoxWeightG.Value) : 0;
        var underweightFullBoxLossUnits = underweightBoxCount * productsPerBox;
        var underweightFullBoxLossValue = Math.Round(underweightFullBoxLossUnits * valuePerUnit, 2);
        var packagingGiveawayG = minBoxWeightG.HasValue
            ? selectedBoxWeights.Sum(w => w > minBoxWeightG.Value ? (w - minBoxWeightG.Value) : 0m)
            : 0m;
        var packagingGiveawayKg = Math.Round(packagingGiveawayG / 1000m, 3);
        var packagingGiveawayValue = Math.Round(packagingGiveawayKg * ((product?.CostPerUnit ?? product?.ValuePerUnit ?? 0m) * (1000m / Math.Max(product?.NominalUnitWeightG_P3 ?? 1m, 1m))), 2);

        // Segment computations
        var segs = new List<SegmentOee>();
        decimal totalOeeAvg = 0m;

        for (int segId = 1; segId <= 4; segId++)
        {
            var avail = await Availability(runId, segId, fromUtc, plannedEndUtc);
            var runningSec = avail.runningSec;
            var stopSec = avail.stopSec;

            var idealUnits = runningSec <= 0 ? 0m : (runningSec / idealCt);

            // Mapping counts
            var map = SegmentMap(segId);
            var actualUnits = await CountUnits(runId, map.pointForCount, fromUtc, countsEndUtc);

            var perf = idealUnits <= 0 ? 1m : Clamp01(actualUnits / idealUnits);
            var perfLossUnits = Math.Max(0m, idealUnits - actualUnits);
            var speedLossValue = Math.Round(perfLossUnits * valuePerUnit, 2);
            var speedLossCost = costPerHour > 0 ? Math.Round(((perfLossUnits * idealCt) / 3600m) * costPerHour, 2) : 0m;
            var downtimeLossCost = costPerHour > 0 ? Math.Round((stopSec / 3600m) * costPerHour, 2) : 0m;

            // Quality
            decimal goodUnits = 0m;
            decimal totalUnitsForQuality = 0m;
            decimal qualityLossUnits = 0m;
            decimal defectCount = 0;
            decimal ootCount = 0;

            if (segId == 3)
            {
                // VIS counts (OK + defects) aligned by travel time (seg2+seg3). If OK events are missing, fallback to expected from P2.
                var dFrom = fromUtc.AddSeconds(travelP2VisSec);
                var dTo = countsEndUtc.AddSeconds(travelP2VisSec);

                var visCounts = await _db.VisualDefectEvents.AsNoTracking()
                    .Where(x => x.RunId == runId && x.TsUtc >= dFrom && x.TsUtc <= dTo)
                    .GroupBy(_ => 1)
                    .Select(g => new { Total = g.Count(), Defects = g.Sum(x => x.IsDefect ? 1 : 0) })
                    .FirstOrDefaultAsync();

                var visTotal = visCounts?.Total ?? 0;
                defectCount = visCounts?.Defects ?? 0;
                if (visTotal > 0 && defectCount > visTotal) visTotal = (int)defectCount;

                totalUnitsForQuality = visTotal > 0 ? visTotal : actualUnits;
                goodUnits = Math.Max(0m, totalUnitsForQuality - defectCount);
                qualityLossUnits = Math.Max(0m, defectCount);
            }

            else
            {
                if (!tolerances.TryGetValue(map.pointForQuality, out var tol))
                {
                    tol = null;
                }

                // Good = within tolerance
                goodUnits = await CountGood(runId, map.pointForQuality, tol, fromUtc, countsEndUtc);
                ootCount = Math.Max(0m, actualUnits - goodUnits);

                if (segId == 4)
                {
                    // Segment 4 represents downstream accepted products. Include manual sorting loss (VIS -> P3)
                    // and underweight full-box losses as quality losses. This keeps OEE aligned with the real line model.
                    totalUnitsForQuality = actualUnits + manualSortLossUnits;
                    var packagingUnderweightUnits = Math.Min(actualUnits, underweightFullBoxLossUnits);
                    goodUnits = Math.Max(0m, goodUnits - packagingUnderweightUnits);
                    qualityLossUnits = Math.Max(0m, totalUnitsForQuality - goodUnits);
                }

                // Include pre-line scrap in seg1
                if (segId == 1)
                {
                    totalUnitsForQuality = actualUnits + prelineScrapUnits;
                    qualityLossUnits = (actualUnits - goodUnits) + prelineScrapUnits;
                }
                else if (segId != 4)
                {
                    totalUnitsForQuality = actualUnits;
                    qualityLossUnits = actualUnits - goodUnits;
                }
            }

            var quality = totalUnitsForQuality <= 0 ? 1m : Clamp01(goodUnits / totalUnitsForQuality);
            var availability = (runningSec + stopSec) <= 0 ? 1m : Clamp01(runningSec / (runningSec + stopSec));
            var oee = Math.Round(availability * perf * quality, 4);
            totalOeeAvg += oee;

            var qualityLossCost = Math.Round(Math.Max(0m, qualityLossUnits) * valuePerUnit, 2);
            var segmentScrapValue = segId == 1 ? Math.Round(prelineScrapValue, 2) : 0m;
            var changeoverLossCost = 0m; // Changeover windows are reported separately; keep zero unless a window is explicitly tagged as changeover.
            var totalLossCost = Math.Round(speedLossValue + downtimeLossCost + qualityLossCost + segmentScrapValue + changeoverLossCost, 2);

            var wf = new Waterfall(Math.Round(stopSec / 60m, 2), Math.Round(perfLossUnits, 2), Math.Round(qualityLossUnits, 2));
            var counts = new SegmentCounts(Math.Round(actualUnits, 2), Math.Round(idealUnits, 2), Math.Round(goodUnits, 2), Math.Round(defectCount, 2), Math.Round(ootCount, 2), segId == 1 ? Math.Round(prelineScrapUnits, 2) : 0m);
            var money = new SegmentMoney(speedLossValue, speedLossCost, segmentScrapValue, downtimeLossCost, qualityLossCost, changeoverLossCost, totalLossCost);
            segs.Add(new SegmentOee(segId, Math.Round(availability, 4), Math.Round(perf, 4), Math.Round(quality, 4), oee, wf, counts, money));
        }

        totalOeeAvg = Math.Round(totalOeeAvg / 4m, 4);

        // Packaging giveaway is measured on actual box weights above the configured minimum box weight.
        // It is not estimated from P3 product weight because density can be inaccurate.
        var giveawayG = packagingGiveawayG;

        // Process loss (separate KPI): avg weight P1 vs avg weight P3 (estimated)
        var p1Avg = await AvgWeight(runId, PointCode.P1, fromUtc, countsEndUtc);
        var p3Avg = await AvgWeight(runId, PointCode.P3, fromUtc, countsEndUtc);

        var lossMoney = new LossMoneyTotals(
            SpeedLossValue: Math.Round(segs.Sum(s => s.Monetization.SpeedLossValue), 2),
            SpeedLossCost: Math.Round(segs.Sum(s => s.Monetization.SpeedLossCost), 2),
            DowntimeLossCost: Math.Round(segs.Sum(s => s.Monetization.DowntimeLossCost), 2),
            QualityLossCost: Math.Round(segs.Sum(s => s.Monetization.QualityLossCost), 2),
            PrelineScrapValue: Math.Round(segs.Sum(s => s.Monetization.PrelineScrapValue), 2),
            ChangeoverLossCost: Math.Round(segs.Sum(s => s.Monetization.ChangeoverLossCost), 2),
            TotalLossCost: Math.Round(segs.Sum(s => s.Monetization.TotalLossCost) + packagingGiveawayValue + underweightFullBoxLossValue, 2)
        );

        var extras = new Extras(
            GiveawayKg: packagingGiveawayKg,
            PrelineScrapUnits: Math.Round(prelineScrapUnits, 2),
            PrelineScrapValue: Math.Round(prelineScrapValue, 2),
            ProcessLoss: new ProcessLoss(Math.Round(p1Avg, 2), Math.Round(p3Avg, 2), Math.Round(p1Avg - p3Avg, 2)),
            LossMoney: lossMoney,
            ManualSortLoss: new ManualSortLoss(Math.Round(visCohortCount, 2), Math.Round(p3CountForWindow, 2), Math.Round(manualSortLossUnits, 2), manualSortLossPct, manualSortLossValue),
            PackagingLoss: new PackagingLoss(Math.Round(productsPerBox, 2), Math.Round(expectedFullBoxCount, 2), underweightBoxCount, Math.Round(underweightFullBoxLossUnits, 2), underweightFullBoxLossValue, packagingGiveawayKg, packagingGiveawayValue)
        );

        return new OeeWindowResult(true, runId, new WindowInfo(fromUtc, plannedEndUtc, countsEndUtc), totalOeeAvg, segs, extras);
    }

    public static BucketMode ParseBucketMode(string? bucketMode)
    {
        if (string.IsNullOrWhiteSpace(bucketMode)) return BucketMode.Legacy;

        return bucketMode.Trim().ToLowerInvariant() switch
        {
            "legacy" => BucketMode.Legacy,
            "strict" => BucketMode.Strict,
            "strictwindow" => BucketMode.Strict,
            "strict-window" => BucketMode.Strict,
            _ => BucketMode.Legacy
        };
    }

    public static string BucketModeName(BucketMode mode) => mode switch
    {
        BucketMode.Strict => "strict",
        _ => "legacy"
    };

    private static DateTime ResolveBucketCountsEnd(DateTime bucketEndUtc, DateTime runCountsEndUtc, BucketMode mode)
    {
        if (mode == BucketMode.Strict && bucketEndUtc < runCountsEndUtc)
            return bucketEndUtc;

        return runCountsEndUtc;
    }

    private async Task<List<BucketResult>> ComputeBuckets(Run run, int bucketMinutes, DateTime plannedEndUtc, DateTime countsEndUtc, BucketMode mode)
    {
        var from = run.StartUtc;
        var to = plannedEndUtc;
        if (to < from) to = from;

        var buckets = new List<BucketResult>();
        for (var t = TimeHelpers.FloorToBucket(from, bucketMinutes); t < to.AddSeconds(1); t = t.AddMinutes(bucketMinutes))
        {
            var bStart = t;
            var bEnd = t.AddMinutes(bucketMinutes);
            if (bEnd > to) bEnd = to;

            var bucketCountsEnd = ResolveBucketCountsEnd(bEnd, countsEndUtc, mode);
            var w = await ComputeWindow(run.Id, bStart, bEnd, bucketCountsEnd);
            var calculation = new BucketCalculationInfo(
                Mode: BucketModeName(mode),
                AvailabilityFromUtc: bStart,
                AvailabilityToUtc: bEnd,
                CountFromUtc: bStart,
                CountToUtc: bucketCountsEnd,
                Notes: mode == BucketMode.Legacy
                    ? "Legacy OEE bucket mode: count window intentionally extends to the run/drain countsEndUtc. Existing reports keep this mode by default."
                    : "Strict OEE bucket mode: count window is capped to this bucket end, so early buckets do not include future pieces from the same run."
            );

            buckets.Add(new BucketResult(bStart, bEnd, w.Segments, calculation));
        }

        return buckets;
    }

    private static (PointCode pointForCount, PointCode pointForQuality) SegmentMap(int segId)
    {
        return segId switch
        {
            1 => (PointCode.P1, PointCode.P1),
            2 => (PointCode.P2, PointCode.P2),
            3 => (PointCode.P2, PointCode.P2),
            4 => (PointCode.P3, PointCode.P3),
            _ => (PointCode.P3, PointCode.P3)
        };
    }

    private async Task<(decimal runningSec, decimal stopSec)> Availability(Guid runId, int segmentId, DateTime fromUtc, DateTime toUtc)
    {
        if (toUtc <= fromUtc) return (0m, 0m);

        var enc = await _db.EncoderEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.SegmentId == segmentId && x.TsUtc >= fromUtc && x.TsUtc <= toUtc)
            .OrderBy(x => x.TsUtc)
            .Select(x => new { x.TsUtc, x.SpeedMps, x.IsStopped })
            .ToListAsync();

        // If no encoder data, assume running
        if (enc.Count == 0)
        {
            var sec = (decimal)(toUtc - fromUtc).TotalSeconds;
            return (sec, 0m);
        }

        var lastTs = fromUtc;
        var lastRunning = true;
        decimal runSec = 0m;
        decimal stopSec = 0m;
        foreach (var e in enc)
        {
            var dt = (decimal)(e.TsUtc - lastTs).TotalSeconds;
            if (dt > 0)
            {
                if (lastRunning) runSec += dt; else stopSec += dt;
            }
            lastRunning = (e.SpeedMps > 0.05m) && !e.IsStopped;
            lastTs = e.TsUtc;
        }

        var tail = (decimal)(toUtc - lastTs).TotalSeconds;
        if (tail > 0)
        {
            if (lastRunning) runSec += tail; else stopSec += tail;
        }

        return (runSec, stopSec);
    }

    private async Task<decimal> CountUnits(Guid runId, PointCode point, DateTime fromUtc, DateTime toUtc)
    {
        return await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.Point == point && x.TsUtc >= fromUtc && x.TsUtc <= toUtc)
            .CountAsync();
    }

    private async Task<decimal> CountGood(Guid runId, PointCode point, ProductTolerance? tol, DateTime fromUtc, DateTime toUtc)
    {
        if (tol is null)
            return await CountUnits(runId, point, fromUtc, toUtc);

        // Guard against partially configured tolerances (should not happen for runnable products)
        var wMin = tol.WidthMinMm ?? decimal.MinValue;
        var wMax = tol.WidthMaxMm ?? decimal.MaxValue;
        var lMin = tol.LengthMinMm ?? decimal.MinValue;
        var lMax = tol.LengthMaxMm ?? decimal.MaxValue;
        var hMin = tol.HeightMinMm ?? decimal.MinValue;
        var hMax = tol.HeightMaxMm ?? decimal.MaxValue;
        var vMin = tol.VolumeMinMm3 ?? decimal.MinValue;
        var vMax = tol.VolumeMaxMm3 ?? decimal.MaxValue;
        var wtMin = tol.WeightMinG ?? decimal.MinValue;
        var wtMax = tol.WeightMaxG ?? decimal.MaxValue;

        return await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.Point == point && x.TsUtc >= fromUtc && x.TsUtc <= toUtc)
            .Where(x =>
                x.WidthMm >= wMin && x.WidthMm <= wMax &&
                x.LengthMm >= lMin && x.LengthMm <= lMax &&
                x.HeightMm >= hMin && x.HeightMm <= hMax &&
                x.VolumeMm3 >= vMin && x.VolumeMm3 <= vMax &&
                x.EstimatedWeightG >= wtMin && x.EstimatedWeightG <= wtMax)
            .CountAsync();
    }

    private async Task<decimal> AvgWeight(Guid runId, PointCode point, DateTime fromUtc, DateTime toUtc)
    {
        var weights = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.Point == point && x.TsUtc >= fromUtc && x.TsUtc <= toUtc)
            .Select(x => (decimal?)x.EstimatedWeightG)
            .ToListAsync();
        if (weights.Count == 0) return 0m;
        return weights.Where(x => x.HasValue).Average() ?? 0m;
    }

    private static decimal Clamp01(decimal x) => x < 0m ? 0m : (x > 1m ? 1m : x);
}
