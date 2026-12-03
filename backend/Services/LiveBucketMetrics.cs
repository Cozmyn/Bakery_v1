using Bakery.Api.Models;

namespace Bakery.Api.Services;

public sealed record LiveBucketBoxWeight(DateTime TsUtc, decimal WeightG);

public sealed record LiveBucketPackagingMetrics(
    string PackagingStatus,
    int? ProductsPerBox,
    decimal? MinimumRequiredBoxWeightG,
    int? ExpectedFullBoxCount,
    int? RemainingLooseProducts,
    int? PackagedProductEquivalent,
    int SelectedBoxCount,
    int? MissingBoxWeights,
    decimal? AverageBoxWeightG,
    decimal? MinimumBoxWeightG,
    decimal? MaximumBoxWeightG,
    decimal? BoxWeightStdDevG,
    int? UnderweightBoxCount,
    decimal? UnderweightBoxPct,
    decimal? AverageOverMinimumG,
    decimal? TotalOverMinimumKg,
    decimal? GiveawayKg,
    decimal? GiveawayValue,
    bool MetricsFinal,
    string Explanation);

public sealed record LiveBucketProductionCounts(
    DateTime BucketStartUtc,
    DateTime BucketEndUtc,
    Guid ProductId,
    Guid RunId,
    int P1Count,
    int P2Count,
    int VISCount,
    int P3Count,
    int ManualSortLossCount,
    decimal? ManualSortLossPct);

public sealed record LiveBucketPiecesPerHour(
    decimal P1PiecesPerHour,
    decimal P2PiecesPerHour,
    decimal VISPiecesPerHour,
    decimal P3PiecesPerHour,
    decimal PackagedPiecesPerHour,
    decimal? TargetPiecesPerHour,
    decimal? P1DeltaVsTarget,
    decimal? P2DeltaVsTarget,
    decimal? VISDeltaVsTarget,
    decimal? P3DeltaVsTarget,
    decimal? PackagedDeltaVsTarget);

public sealed record LiveBucketMetricSeriesStats(decimal? Average, decimal? Min, decimal? Max, decimal? Target, decimal? DeltaVsTarget);

public sealed record LiveBucketPiecesPerHourSummary(
    LiveBucketMetricSeriesStats P1,
    LiveBucketMetricSeriesStats P2,
    LiveBucketMetricSeriesStats VIS,
    LiveBucketMetricSeriesStats P3,
    LiveBucketMetricSeriesStats Packaged);

public sealed record LiveBucketReportSummary(
    int BucketCount,
    int BucketMinutes,
    LiveBucketPiecesPerHourSummary PiecesPerHour,
    decimal? TotalManualSortLossCount,
    decimal? AverageManualSortLossPct,
    decimal? TotalOverMinimumKg,
    int? TotalUnderweightBoxCount,
    int PartialPackagingBucketCount);

public sealed record LiveBucketProcessContext(
    decimal? ProoferTemperatureC,
    decimal? ProoferTimeMinutes,
    decimal? OvenZone1TemperatureC,
    decimal? OvenZone2TemperatureC,
    decimal? OvenZone3TemperatureC,
    decimal? OvenZone4TemperatureC,
    decimal? CoolerTemperatureC,
    decimal? FreezerTemperatureC,
    decimal? AmbientTemperatureC,
    decimal? AmbientHumidityPct,
    decimal? LineSpeedMps,
    decimal? EncoderSpeedMps);

public sealed record LiveBucket20Dto(
    Guid Id,
    Guid RunId,
    Guid ProductId,
    DateTime BucketStartUtc,
    DateTime BucketEndUtc,
    int Positions,
    int P1StartPieceSeq,
    int P1EndPieceSeq,
    int P1PieceCount,
    int P2PieceCount,
    bool IsFinal,
    object? P1,
    object? P2,
    object? VIS,
    object? P3,
    LiveBucketProductionCounts Counts,
    LiveBucketPiecesPerHour PiecesPerHour,
    LiveBucketPackagingMetrics Packaging,
    LiveBucketProcessContext ProcessContext);

public sealed record LiveBucket20Report(IReadOnlyList<LiveBucket20Dto> Buckets, LiveBucketReportSummary Summary);

public static class LiveBucketMetrics
{
    public static decimal NormalizePiecesPerHour(int count, decimal bucketMinutes)
    {
        if (bucketMinutes <= 0m) return 0m;
        return Round2(count / bucketMinutes * 60m);
    }

    public static LiveBucketPiecesPerHour CalculatePiecesPerHour(int p1Count, int p2Count, int visCount, int p3Count, int packagedProductEquivalent, decimal bucketMinutes, decimal? targetPiecesPerHour)
    {
        var p1 = NormalizePiecesPerHour(p1Count, bucketMinutes);
        var p2 = NormalizePiecesPerHour(p2Count, bucketMinutes);
        var vis = NormalizePiecesPerHour(visCount, bucketMinutes);
        var p3 = NormalizePiecesPerHour(p3Count, bucketMinutes);
        var packaged = NormalizePiecesPerHour(packagedProductEquivalent, bucketMinutes);
        return new LiveBucketPiecesPerHour(
            p1,
            p2,
            vis,
            p3,
            packaged,
            targetPiecesPerHour,
            Delta(p1, targetPiecesPerHour),
            Delta(p2, targetPiecesPerHour),
            Delta(vis, targetPiecesPerHour),
            Delta(p3, targetPiecesPerHour),
            Delta(packaged, targetPiecesPerHour));
    }

    public static LiveBucketPackagingMetrics CalculatePackaging(
        int? p3Count,
        decimal? productsPerBoxMasterdata,
        decimal? minimumRequiredBoxWeightG,
        IReadOnlyList<LiveBucketBoxWeight> selectedBoxWeights,
        decimal? valuePerUnit = null,
        decimal? nominalUnitWeightG = null)
    {
        var selected = selectedBoxWeights?.Where(x => x.WeightG > 0m).ToList() ?? new List<LiveBucketBoxWeight>();
        var selectedBoxCount = selected.Count;

        if (!p3Count.HasValue || p3Count.Value <= 0)
        {
            return new LiveBucketPackagingMetrics(
                "NoP3Count", null, minimumRequiredBoxWeightG, 0, 0, 0, selectedBoxCount, 0,
                null, null, null, null, null, null, null, null, null, null, false,
                "No products have reached P3 for this P1-anchored live bucket, so packaging cannot be derived.");
        }

        if (!productsPerBoxMasterdata.HasValue || productsPerBoxMasterdata.Value <= 0m)
        {
            return new LiveBucketPackagingMetrics(
                "MissingProductsPerBox", null, minimumRequiredBoxWeightG, null, null, null, selectedBoxCount, null,
                null, null, null, null, null, null, null, null, null, null, false,
                "Masterdata ProductsPerBox is missing; packaging is not invented from time windows or P1 counts.");
        }

        var productsPerBox = Math.Max(1, (int)Math.Floor(productsPerBoxMasterdata.Value));
        var expectedFullBoxCount = Math.Max(0, p3Count.Value / productsPerBox);
        var remainingLooseProducts = Math.Max(0, p3Count.Value % productsPerBox);
        var packagedProductEquivalent = expectedFullBoxCount * productsPerBox;
        var expectedSelected = selected.Take(expectedFullBoxCount).ToList();
        selectedBoxCount = expectedSelected.Count;
        var missingBoxWeights = Math.Max(0, expectedFullBoxCount - selectedBoxCount);

        decimal? avg = expectedSelected.Count > 0 ? Round2(expectedSelected.Average(x => x.WeightG)) : null;
        decimal? minActual = expectedSelected.Count > 0 ? Round2(expectedSelected.Min(x => x.WeightG)) : null;
        decimal? maxActual = expectedSelected.Count > 0 ? Round2(expectedSelected.Max(x => x.WeightG)) : null;
        decimal? stdDev = expectedSelected.Count > 0 ? Round2(StdDev(expectedSelected.Select(x => x.WeightG))) : null;

        if (expectedFullBoxCount > 0 && !minimumRequiredBoxWeightG.HasValue)
        {
            return new LiveBucketPackagingMetrics(
                "MissingMinimumBoxWeight", productsPerBox, null, expectedFullBoxCount, remainingLooseProducts, packagedProductEquivalent,
                selectedBoxCount, missingBoxWeights, avg, minActual, maxActual, stdDev, null, null, null, null, null, null, false,
                "Minimum required box weight is missing from masterdata; over-minimum, underweight and giveaway values are not calculated.");
        }

        if (expectedFullBoxCount > 0 && selectedBoxCount == 0)
        {
            return new LiveBucketPackagingMetrics(
                "NoBoxWeightsAvailable", productsPerBox, minimumRequiredBoxWeightG, expectedFullBoxCount, remainingLooseProducts, packagedProductEquivalent,
                0, missingBoxWeights, null, null, null, null, null, null, null, null, null, null, false,
                "P3 count defines expected full boxes, but no box weights are available for those expected boxes.");
        }

        var minRequired = minimumRequiredBoxWeightG;
        int? underweightBoxCount = null;
        decimal? underweightBoxPct = null;
        decimal? averageOverMinimumG = null;
        decimal? totalOverMinimumKg = null;
        decimal? giveawayKg = null;
        decimal? giveawayValue = null;

        if (minRequired.HasValue)
        {
            underweightBoxCount = expectedSelected.Count(x => x.WeightG < minRequired.Value);
            underweightBoxPct = selectedBoxCount > 0 ? Round2(underweightBoxCount.Value / (decimal)selectedBoxCount * 100m) : null;
            averageOverMinimumG = avg.HasValue ? Round2(avg.Value - minRequired.Value) : null;
            totalOverMinimumKg = expectedSelected.Count > 0 ? Round3(expectedSelected.Sum(x => Math.Max(0m, x.WeightG - minRequired.Value)) / 1000m) : null;
            giveawayKg = totalOverMinimumKg;
            if (giveawayKg.HasValue && valuePerUnit.HasValue && nominalUnitWeightG.HasValue && nominalUnitWeightG.Value > 0m)
                giveawayValue = Round2(giveawayKg.Value * 1000m / nominalUnitWeightG.Value * valuePerUnit.Value);
        }

        var status = missingBoxWeights > 0
            ? "PartialMissingWeights"
            : "Complete";

        return new LiveBucketPackagingMetrics(
            status,
            productsPerBox,
            minRequired,
            expectedFullBoxCount,
            remainingLooseProducts,
            packagedProductEquivalent,
            selectedBoxCount,
            missingBoxWeights,
            avg,
            minActual,
            maxActual,
            stdDev,
            underweightBoxCount,
            underweightBoxPct,
            averageOverMinimumG,
            totalOverMinimumKg,
            giveawayKg,
            giveawayValue,
            status == "Complete",
            status == "Complete"
                ? "Packaging is derived from P3Count / ProductsPerBox and has the expected number of box weights."
                : "Packaging is derived from P3Count / ProductsPerBox, but fewer box weights are available than expected.");
    }

    public static LiveBucketReportSummary BuildSummary(IReadOnlyList<LiveBucket20Dto> buckets, int bucketMinutes, decimal? targetPiecesPerHour)
    {
        static LiveBucketMetricSeriesStats Stats(IEnumerable<decimal> values, decimal? target)
        {
            var xs = values.ToList();
            if (xs.Count == 0) return new LiveBucketMetricSeriesStats(null, null, null, target, null);
            var avg = Round2(xs.Average());
            return new LiveBucketMetricSeriesStats(avg, Round2(xs.Min()), Round2(xs.Max()), target, Delta(avg, target));
        }

        var pieces = new LiveBucketPiecesPerHourSummary(
            Stats(buckets.Select(x => x.PiecesPerHour.P1PiecesPerHour), targetPiecesPerHour),
            Stats(buckets.Select(x => x.PiecesPerHour.P2PiecesPerHour), targetPiecesPerHour),
            Stats(buckets.Select(x => x.PiecesPerHour.VISPiecesPerHour), targetPiecesPerHour),
            Stats(buckets.Select(x => x.PiecesPerHour.P3PiecesPerHour), targetPiecesPerHour),
            Stats(buckets.Select(x => x.PiecesPerHour.PackagedPiecesPerHour), targetPiecesPerHour));

        return new LiveBucketReportSummary(
            buckets.Count,
            bucketMinutes,
            pieces,
            buckets.Count > 0 ? buckets.Sum(x => (decimal)x.Counts.ManualSortLossCount) : null,
            AvgNullable(buckets.Select(x => x.Counts.ManualSortLossPct)),
            buckets.Count > 0 ? Round3(buckets.Sum(x => x.Packaging.TotalOverMinimumKg ?? 0m)) : null,
            buckets.Count > 0 ? buckets.Sum(x => x.Packaging.UnderweightBoxCount ?? 0) : null,
            buckets.Count(x => !x.Packaging.MetricsFinal));
    }

    private static decimal? Delta(decimal value, decimal? target) => target.HasValue ? Round2(value - target.Value) : null;
    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
    private static decimal Round3(decimal value) => Math.Round(value, 3, MidpointRounding.AwayFromZero);

    private static decimal StdDev(IEnumerable<decimal> values)
    {
        var xs = values.ToList();
        if (xs.Count == 0) return 0m;
        var avg = xs.Average();
        var variance = xs.Sum(x => (x - avg) * (x - avg)) / xs.Count;
        return (decimal)Math.Sqrt((double)variance);
    }

    private static decimal? AvgNullable(IEnumerable<decimal?> values)
    {
        var xs = values.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        return xs.Count == 0 ? null : Round2(xs.Average());
    }
}
