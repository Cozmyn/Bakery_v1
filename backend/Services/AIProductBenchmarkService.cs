using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Computes trusted historical product benchmarks from AI_RunFeatureSnapshots.
/// Step 4 remains deterministic: it creates medians, percentiles, sample counts,
/// data-quality scores, and confidence levels. It does not create deviations,
/// recommendations, or LLM output.
/// </summary>
public class AIProductBenchmarkService
{
    private const string SourceName = "ai-advisor-step4";
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AIProductBenchmarkService> _logger;

    public AIProductBenchmarkService(
        AppDbContext db,
        IConfiguration configuration,
        ILogger<AIProductBenchmarkService> logger)
    {
        _db = db;
        _configuration = configuration;
        _logger = logger;
    }

    public record RecalculateRequest(
        Guid? ProductId,
        DateTime? FromUtc,
        DateTime? ToUtc,
        bool Force = false,
        int MaxProducts = 250);

    public record ProductBenchmarkResult(
        Guid ProductId,
        string? ProductCode,
        string? ProductName,
        int SnapshotCount,
        int ContextCount,
        int BenchmarkCount,
        int ExpiredBenchmarkCount,
        decimal AverageDataQualityScore,
        AIConfidenceLevel OverallConfidenceLevel,
        string Status,
        string? Message);

    public record RecalculateResult(
        int ProductsRequested,
        int ProductsProcessed,
        int BenchmarksCreated,
        int BenchmarksExpired,
        int ProductsSkipped,
        DateTime GeneratedAtUtc,
        List<ProductBenchmarkResult> Products);

    public record BenchmarkQualityGatePolicy(
        decimal MinSnapshotDataCompleteness,
        int MinSampleCountForBenchmark,
        int MinSampleCountForMediumConfidence,
        int MinSampleCountForHighConfidence,
        decimal MinDataQualityForMediumConfidence,
        decimal MinDataQualityForHighConfidence,
        AIConfidenceLevel MinConfidenceForActionableRecommendation,
        string LowConfidenceActionRule);

    public record BenchmarkMetricDefinition(
        string Code,
        string Label,
        Func<AIRunFeatureSnapshot, decimal?> Selector,
        bool LowerIsBetter = false,
        bool NeutralTarget = false);

    private sealed record BenchmarkContext(
        Guid ProductId,
        Guid? RecipeId,
        string? RecipeVersion,
        string? LineId,
        string? ShiftCode,
        string Level);

    private sealed record SnapshotValue(
        Guid RunId,
        DateTime RunStartUtc,
        decimal Value,
        decimal DataCompletenessScore);

    private static readonly IReadOnlyList<BenchmarkMetricDefinition> MetricDefinitions = new List<BenchmarkMetricDefinition>
    {
        new("OEE_TOTAL", "OEE total", x => x.OeeTotal),
        new("OEE_AVAILABILITY", "OEE availability", x => x.OeeAvailability),
        new("OEE_PERFORMANCE", "OEE performance", x => x.OeePerformance),
        new("OEE_QUALITY", "OEE quality", x => x.OeeQuality),
        new("ACTUAL_PRODUCTS_PER_HOUR", "Actual products per hour", x => x.ActualProductsPerHour),
        new("DEFECT_RATE_PCT", "Vision defect rate percent", x => x.DefectRatePct, LowerIsBetter: true),
        new("REJECT_RATE_PCT", "Reject rate percent", x => x.RejectRatePct, LowerIsBetter: true),
        new("DOWNTIME_MINUTES", "Downtime minutes", x => x.DowntimeMinutes, LowerIsBetter: true),
        new("DOWNTIME_EVENTS_COUNT", "Downtime event count", x => x.DowntimeEventsCount),
        new("UNPLANNED_DOWNTIME_MINUTES", "Unplanned downtime minutes", x => x.UnplannedDowntimeMinutes, LowerIsBetter: true),
        new("AVERAGE_LINE_SPEED", "Average line speed", x => x.AverageLineSpeed),
        new("AVERAGE_ENCODER_SPEED", "Average encoder speed", x => x.AverageEncoderSpeed),
        new("SPEED_STABILITY_SCORE", "Speed stability score", x => x.SpeedStabilityScore, LowerIsBetter: true),
        new("P1_LENGTH", "P1 length", x => x.AverageP1Length, NeutralTarget: true),
        new("P1_WIDTH", "P1 width", x => x.AverageP1Width, NeutralTarget: true),
        new("P1_HEIGHT", "P1 height", x => x.AverageP1Height, NeutralTarget: true),
        new("P2_LENGTH", "P2 length", x => x.AverageP2Length, NeutralTarget: true),
        new("P2_WIDTH", "P2 width", x => x.AverageP2Width, NeutralTarget: true),
        new("P2_HEIGHT", "P2 height", x => x.AverageP2Height, NeutralTarget: true),
        new("P3_LENGTH", "P3 length", x => x.AverageP3Length, NeutralTarget: true),
        new("P3_WIDTH", "P3 width", x => x.AverageP3Width, NeutralTarget: true),
        new("P3_HEIGHT", "P3 height", x => x.AverageP3Height, NeutralTarget: true),
        new("ESTIMATED_WEIGHT_G", "Estimated product weight", x => x.AverageEstimatedWeightG, NeutralTarget: true),
        new("BOX_WEIGHT_G", "Box weight", x => x.AverageBoxWeightG, NeutralTarget: true),
        new("PACKAGING_REJECT_RATE", "Packaging reject rate", x => x.PackagingRejectRate, LowerIsBetter: true),
        new("PROOFER_TEMPERATURE", "Proofer temperature", x => x.AverageProoferTemperature, NeutralTarget: true),
        new("PROOFER_TIME", "Proofer actual time", x => x.AverageProoferTime, NeutralTarget: true),
        new("OVEN_ZONE_1_TEMP", "Oven zone 1 temperature", x => x.AverageOvenZone1Temperature, NeutralTarget: true),
        new("OVEN_ZONE_2_TEMP", "Oven zone 2 temperature", x => x.AverageOvenZone2Temperature, NeutralTarget: true),
        new("OVEN_ZONE_3_TEMP", "Oven zone 3 temperature", x => x.AverageOvenZone3Temperature, NeutralTarget: true),
        new("OVEN_ZONE_4_TEMP", "Oven zone 4 temperature", x => x.AverageOvenZone4Temperature, NeutralTarget: true),
        new("COOLER_TEMPERATURE", "Cooler temperature", x => x.AverageCoolerTemperature, NeutralTarget: true),
        new("FREEZER_TEMPERATURE", "Freezer temperature", x => x.AverageFreezerTemperature, NeutralTarget: true),
        new("AMBIENT_TEMPERATURE", "Ambient temperature", x => x.AverageAmbientTemperature, NeutralTarget: true),
        new("AMBIENT_HUMIDITY", "Ambient humidity", x => x.AverageAmbientHumidity, NeutralTarget: true),
        new("DOUGH_TEMPERATURE", "Dough temperature", x => x.AverageDoughTemperature, NeutralTarget: true),
        new("WATER_TEMPERATURE", "Water temperature", x => x.AverageWaterTemperature, NeutralTarget: true)
    };

    public async Task<RecalculateResult> RecalculateAsync(RecalculateRequest request, CancellationToken ct)
    {
        var gatePolicy = GetQualityGatePolicy();
        var minDataCompleteness = gatePolicy.MinSnapshotDataCompleteness;
        var maxProducts = Math.Clamp(request.MaxProducts <= 0 ? 250 : request.MaxProducts, 1, 2000);

        var productIdsQuery = _db.AIRunFeatureSnapshots.AsNoTracking()
            .Where(x => x.DataCompletenessScore >= minDataCompleteness);

        if (request.ProductId is not null)
            productIdsQuery = productIdsQuery.Where(x => x.ProductId == request.ProductId.Value);
        if (request.FromUtc is not null)
            productIdsQuery = productIdsQuery.Where(x => x.RunStartUtc >= request.FromUtc.Value);
        if (request.ToUtc is not null)
            productIdsQuery = productIdsQuery.Where(x => x.RunStartUtc <= request.ToUtc.Value);

        var productIds = await productIdsQuery
            .Select(x => x.ProductId)
            .Distinct()
            .Take(maxProducts)
            .ToListAsync(ct);

        var results = new List<ProductBenchmarkResult>();
        var createdTotal = 0;
        var expiredTotal = 0;
        var skipped = 0;

        foreach (var productId in productIds)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var result = await RecalculateProductAsync(productId, request, gatePolicy, ct);
                createdTotal += result.BenchmarkCount;
                expiredTotal += result.ExpiredBenchmarkCount;
                if (result.Status.StartsWith("skipped", StringComparison.OrdinalIgnoreCase))
                    skipped++;
                results.Add(result);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to calculate AI product benchmarks for product {ProductId}", productId);
                skipped++;
                results.Add(new ProductBenchmarkResult(
                    productId,
                    ProductCode: null,
                    ProductName: null,
                    SnapshotCount: 0,
                    ContextCount: 0,
                    BenchmarkCount: 0,
                    ExpiredBenchmarkCount: 0,
                    AverageDataQualityScore: 0m,
                    OverallConfidenceLevel: AIConfidenceLevel.Low,
                    Status: "error",
                    Message: ex.Message));
            }
        }

        return new RecalculateResult(
            ProductsRequested: productIds.Count,
            ProductsProcessed: results.Count(x => x.Status == "benchmarks_created"),
            BenchmarksCreated: createdTotal,
            BenchmarksExpired: expiredTotal,
            ProductsSkipped: skipped,
            GeneratedAtUtc: DateTime.UtcNow,
            Products: results);
    }

    public async Task<object> GetSummaryAsync(CancellationToken ct)
    {
        var total = await _db.AIProductBenchmarks.AsNoTracking().CountAsync(ct);
        var current = await _db.AIProductBenchmarks.AsNoTracking().CountAsync(x => x.ValidToUtc == null, ct);
        var productsWithCurrentBenchmarks = await _db.AIProductBenchmarks.AsNoTracking()
            .Where(x => x.ValidToUtc == null)
            .Select(x => x.ProductId)
            .Distinct()
            .CountAsync(ct);

        var metricCount = await _db.AIProductBenchmarks.AsNoTracking()
            .Where(x => x.ValidToUtc == null)
            .Select(x => x.MetricCode)
            .Distinct()
            .CountAsync(ct);

        var gatePolicy = GetQualityGatePolicy();
        var actionableBenchmarksQuery = _db.AIProductBenchmarks.AsNoTracking()
            .Where(x => x.ValidToUtc == null
                && x.SampleCount >= gatePolicy.MinSampleCountForMediumConfidence
                && x.DataQualityScore >= gatePolicy.MinDataQualityForMediumConfidence);

        actionableBenchmarksQuery = gatePolicy.MinConfidenceForActionableRecommendation switch
        {
            AIConfidenceLevel.High => actionableBenchmarksQuery.Where(x => x.ConfidenceLevel == AIConfidenceLevel.High),
            AIConfidenceLevel.Medium => actionableBenchmarksQuery.Where(x => x.ConfidenceLevel == AIConfidenceLevel.Medium || x.ConfidenceLevel == AIConfidenceLevel.High),
            _ => actionableBenchmarksQuery
        };

        var actionableCurrentBenchmarks = await actionableBenchmarksQuery.CountAsync(ct);
        var lowConfidenceCurrentBenchmarks = await _db.AIProductBenchmarks.AsNoTracking()
            .Where(x => x.ValidToUtc == null && x.ConfidenceLevel == AIConfidenceLevel.Low)
            .CountAsync(ct);

        var byConfidenceRaw = await _db.AIProductBenchmarks.AsNoTracking()
            .Where(x => x.ValidToUtc == null)
            .GroupBy(x => x.ConfidenceLevel)
            .Select(g => new { key = g.Key, count = g.Count() })
            .ToListAsync(ct);

        var byConfidence = byConfidenceRaw
            .Select(x => new { confidenceLevel = x.key.ToString(), x.count })
            .OrderBy(x => x.confidenceLevel)
            .ToList();

        var products = await _db.AIProductBenchmarks.AsNoTracking()
            .Where(x => x.ValidToUtc == null)
            .GroupBy(x => x.ProductId)
            .Select(g => new
            {
                productId = g.Key,
                benchmarkCount = g.Count(),
                metricCount = g.Select(x => x.MetricCode).Distinct().Count(),
                minSampleCount = g.Min(x => x.SampleCount),
                maxSampleCount = g.Max(x => x.SampleCount),
                averageSampleCount = g.Average(x => x.SampleCount),
                averageDataQualityScore = g.Average(x => x.DataQualityScore),
                highConfidenceCount = g.Count(x => x.ConfidenceLevel == AIConfidenceLevel.High),
                mediumConfidenceCount = g.Count(x => x.ConfidenceLevel == AIConfidenceLevel.Medium),
                lowConfidenceCount = g.Count(x => x.ConfidenceLevel == AIConfidenceLevel.Low),
                actionableBenchmarkCount = g.Count(x => x.ConfidenceLevel != AIConfidenceLevel.Low
                    && x.SampleCount >= gatePolicy.MinSampleCountForMediumConfidence
                    && x.DataQualityScore >= gatePolicy.MinDataQualityForMediumConfidence),
                lastComputedAtUtc = g.Max(x => x.ComputedAtUtc)
            })
            .OrderByDescending(x => x.benchmarkCount)
            .Take(25)
            .ToListAsync(ct);

        var snapshotsWithoutBenchmarks = await _db.AIRunFeatureSnapshots.AsNoTracking()
            .Select(x => x.ProductId)
            .Distinct()
            .Where(id => !_db.AIProductBenchmarks.Any(b => b.ProductId == id && b.ValidToUtc == null))
            .CountAsync(ct);

        return new
        {
            totalBenchmarks = total,
            currentBenchmarks = current,
            expiredBenchmarks = Math.Max(0, total - current),
            productsWithCurrentBenchmarks,
            productsWithSnapshotsButNoBenchmarks = snapshotsWithoutBenchmarks,
            metricCount,
            actionableCurrentBenchmarks,
            lowConfidenceCurrentBenchmarks,
            qualityGatePolicy = new
            {
                gatePolicy.MinSnapshotDataCompleteness,
                gatePolicy.MinSampleCountForBenchmark,
                gatePolicy.MinSampleCountForMediumConfidence,
                gatePolicy.MinSampleCountForHighConfidence,
                gatePolicy.MinDataQualityForMediumConfidence,
                gatePolicy.MinDataQualityForHighConfidence,
                minConfidenceForActionableRecommendation = gatePolicy.MinConfidenceForActionableRecommendation.ToString(),
                gatePolicy.LowConfidenceActionRule
            },
            byConfidence,
            products,
            availableMetricCodes = MetricDefinitions.Select(x => new { code = x.Code, label = x.Label }).ToList(),
            generatedAtUtc = DateTime.UtcNow
        };
    }

    public async Task<object> GetCurrentBenchmarksAsync(Guid? productId, string? metricCode, int maxResults, CancellationToken ct)
    {
        var take = Math.Clamp(maxResults <= 0 ? 250 : maxResults, 1, 1000);
        var gatePolicy = GetQualityGatePolicy();
        var query = _db.AIProductBenchmarks.AsNoTracking()
            .Include(x => x.Product)
            .Where(x => x.ValidToUtc == null);

        if (productId is not null)
            query = query.Where(x => x.ProductId == productId.Value);
        if (!string.IsNullOrWhiteSpace(metricCode))
            query = query.Where(x => x.MetricCode == metricCode);

        var rawRows = await query
            .OrderBy(x => x.Product!.Code)
            .ThenBy(x => x.MetricCode)
            .ThenBy(x => x.RecipeVersion)
            .ThenBy(x => x.LineId)
            .ThenBy(x => x.ShiftCode)
            .Take(take)
            .Select(x => new
            {
                x.Id,
                x.ProductId,
                productCode = x.Product != null ? x.Product.Code : null,
                productName = x.Product != null ? x.Product.Name : null,
                x.RecipeId,
                x.RecipeVersion,
                x.LineId,
                x.ShiftCode,
                x.MetricCode,
                x.SampleCount,
                x.Mean,
                x.Median,
                x.P10,
                x.P25,
                x.P75,
                x.P90,
                x.StdDev,
                x.BestRunMedian,
                x.DataQualityScore,
                x.ConfidenceLevel,
                x.ValidFromUtc,
                x.ComputedAtUtc
            })
            .ToListAsync(ct);

        var rows = rawRows.Select(x => new
        {
            x.Id,
            x.ProductId,
            x.productCode,
            x.productName,
            x.RecipeId,
            x.RecipeVersion,
            x.LineId,
            x.ShiftCode,
            x.MetricCode,
            x.SampleCount,
            x.Mean,
            x.Median,
            x.P10,
            x.P25,
            x.P75,
            x.P90,
            x.StdDev,
            x.BestRunMedian,
            x.DataQualityScore,
            confidenceLevel = x.ConfidenceLevel.ToString(),
            isActionableBaseline = IsActionableBenchmark(x.SampleCount, x.DataQualityScore, x.ConfidenceLevel, gatePolicy),
            x.ValidFromUtc,
            x.ComputedAtUtc
        }).ToList();

        return new
        {
            count = rows.Count,
            qualityGatePolicy = new
            {
                gatePolicy.MinSnapshotDataCompleteness,
                gatePolicy.MinSampleCountForBenchmark,
                gatePolicy.MinSampleCountForMediumConfidence,
                gatePolicy.MinSampleCountForHighConfidence,
                gatePolicy.MinDataQualityForMediumConfidence,
                gatePolicy.MinDataQualityForHighConfidence,
                minConfidenceForActionableRecommendation = gatePolicy.MinConfidenceForActionableRecommendation.ToString(),
                gatePolicy.LowConfidenceActionRule
            },
            benchmarks = rows,
            generatedAtUtc = DateTime.UtcNow
        };
    }

    private async Task<ProductBenchmarkResult> RecalculateProductAsync(Guid productId, RecalculateRequest request, BenchmarkQualityGatePolicy gatePolicy, CancellationToken ct)
    {
        var minDataCompleteness = gatePolicy.MinSnapshotDataCompleteness;
        var product = await _db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == productId, ct);

        var query = _db.AIRunFeatureSnapshots.AsNoTracking()
            .Where(x => x.ProductId == productId && x.DataCompletenessScore >= minDataCompleteness);
        if (request.FromUtc is not null)
            query = query.Where(x => x.RunStartUtc >= request.FromUtc.Value);
        if (request.ToUtc is not null)
            query = query.Where(x => x.RunStartUtc <= request.ToUtc.Value);

        var snapshots = await query.OrderBy(x => x.RunStartUtc).ToListAsync(ct);
        if (snapshots.Count == 0)
        {
            return new ProductBenchmarkResult(
                productId,
                product?.Code,
                product?.Name,
                SnapshotCount: 0,
                ContextCount: 0,
                BenchmarkCount: 0,
                ExpiredBenchmarkCount: 0,
                AverageDataQualityScore: 0m,
                OverallConfidenceLevel: AIConfidenceLevel.Low,
                Status: "skipped_no_usable_snapshots",
                Message: $"No snapshots above data completeness threshold {minDataCompleteness:0.00}.");
        }

        var contexts = BuildContexts(productId, snapshots).ToList();
        var now = DateTime.UtcNow;
        var created = 0;
        var expired = 0;
        var createdConfidenceScores = new List<AIConfidenceLevel>();

        foreach (var context in contexts)
        {
            var contextSnapshots = FilterByContext(snapshots, context).ToList();
            if (contextSnapshots.Count == 0) continue;

            foreach (var metric in MetricDefinitions)
            {
                var values = contextSnapshots
                    .Select(x => new { Snapshot = x, Value = metric.Selector(x) })
                    .Where(x => x.Value.HasValue && HasUsableMetricValue(metric, x.Value.Value))
                    .Select(x => new SnapshotValue(x.Snapshot.RunId, x.Snapshot.RunStartUtc, x.Value!.Value, x.Snapshot.DataCompletenessScore))
                    .ToList();

                if (values.Count < gatePolicy.MinSampleCountForBenchmark) continue;

                expired += await ExpireCurrentBenchmarksAsync(context, metric.Code, now, ct);
                var benchmark = BuildBenchmark(context, metric, values, now, gatePolicy);
                _db.AIProductBenchmarks.Add(benchmark);
                created++;
                createdConfidenceScores.Add(benchmark.ConfidenceLevel);
            }
        }

        await _db.SaveChangesAsync(ct);

        var confidence = createdConfidenceScores.Count == 0
            ? AIConfidenceLevel.Low
            : createdConfidenceScores.OrderByDescending(x => (int)x).First();

        return new ProductBenchmarkResult(
            productId,
            product?.Code,
            product?.Name,
            snapshots.Count,
            contexts.Count,
            created,
            expired,
            Math.Round(snapshots.Average(x => x.DataCompletenessScore), 4),
            confidence,
            created > 0 ? "benchmarks_created" : "skipped_no_metric_values",
            created > 0 ? null : "Snapshots exist, but no supported benchmark metric had values.");
    }

    private async Task<int> ExpireCurrentBenchmarksAsync(BenchmarkContext context, string metricCode, DateTime now, CancellationToken ct)
    {
        var current = await _db.AIProductBenchmarks
            .Where(x => x.ProductId == context.ProductId
                && x.RecipeId == context.RecipeId
                && x.LineId == context.LineId
                && x.ShiftCode == context.ShiftCode
                && x.MetricCode == metricCode
                && x.SegmentId == 0
                && x.ValidToUtc == null)
            .ToListAsync(ct);

        foreach (var existing in current)
        {
            existing.ValidToUtc = now;
            existing.UpdatedAtUtc = now;
            existing.UpdatedBy = SourceName;
            existing.DataStamp = Guid.NewGuid().ToString("N");
        }

        return current.Count;
    }

    private static AIProductBenchmark BuildBenchmark(BenchmarkContext context, BenchmarkMetricDefinition metric, List<SnapshotValue> points, DateTime now, BenchmarkQualityGatePolicy gatePolicy)
    {
        var values = points.Select(x => x.Value).OrderBy(x => x).ToList();
        var sampleCount = values.Count;
        var mean = values.Average();
        var stdDev = StdDev(values, mean);
        var dataQuality = points.Average(x => x.DataCompletenessScore);

        return new AIProductBenchmark
        {
            Id = Guid.NewGuid(),
            ProductId = context.ProductId,
            RecipeId = context.RecipeId,
            RecipeVersion = context.RecipeVersion,
            LineId = context.LineId,
            ShiftCode = context.ShiftCode,
            MetricCode = metric.Code,
            SegmentId = 0,
            SampleCount = sampleCount,
            Mean = Round(mean),
            Median = Round(Percentile(values, 0.50m)),
            P10 = Round(Percentile(values, 0.10m)),
            P25 = Round(Percentile(values, 0.25m)),
            P75 = Round(Percentile(values, 0.75m)),
            P90 = Round(Percentile(values, 0.90m)),
            StdDev = Round(stdDev),
            BestRunMedian = Round(CalculateBestRunMedian(values, metric)),
            DataQualityScore = Round(dataQuality),
            ConfidenceLevel = DetermineConfidence(sampleCount, dataQuality, gatePolicy),
            ValidFromUtc = now,
            ValidToUtc = null,
            ComputedAtUtc = now,
            CreatedAtUtc = now,
            CreatedBy = SourceName,
            Source = SourceName,
            DataStamp = Guid.NewGuid().ToString("N")
        };
    }

    private static IEnumerable<BenchmarkContext> BuildContexts(Guid productId, IReadOnlyList<AIRunFeatureSnapshot> snapshots)
    {
        yield return new BenchmarkContext(productId, null, null, null, null, "PRODUCT");

        foreach (var line in snapshots.Select(x => x.LineId).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct())
            yield return new BenchmarkContext(productId, null, null, line, null, "PRODUCT_LINE");

        foreach (var group in snapshots
            .Where(x => x.RecipeId != null || !string.IsNullOrWhiteSpace(x.RecipeVersion) || !string.IsNullOrWhiteSpace(x.LineId))
            .GroupBy(x => new { x.RecipeId, x.RecipeVersion, x.LineId }))
        {
            yield return new BenchmarkContext(productId, group.Key.RecipeId, group.Key.RecipeVersion, group.Key.LineId, null, "PRODUCT_RECIPE_LINE");
        }

        foreach (var group in snapshots
            .Where(x => !string.IsNullOrWhiteSpace(x.ShiftCode))
            .GroupBy(x => new { x.RecipeId, x.RecipeVersion, x.LineId, x.ShiftCode }))
        {
            yield return new BenchmarkContext(productId, group.Key.RecipeId, group.Key.RecipeVersion, group.Key.LineId, group.Key.ShiftCode, "PRODUCT_RECIPE_LINE_SHIFT");
        }
    }

    private static IEnumerable<AIRunFeatureSnapshot> FilterByContext(IEnumerable<AIRunFeatureSnapshot> snapshots, BenchmarkContext context)
    {
        return snapshots.Where(x => x.ProductId == context.ProductId
            && (context.RecipeId == null || x.RecipeId == context.RecipeId)
            && (context.RecipeVersion == null || x.RecipeVersion == context.RecipeVersion)
            && (context.LineId == null || x.LineId == context.LineId)
            && (context.ShiftCode == null || x.ShiftCode == context.ShiftCode));
    }

    private static bool HasUsableMetricValue(BenchmarkMetricDefinition metric, decimal value)
    {
        if (metric.Code.Contains("RATE", StringComparison.OrdinalIgnoreCase) && value < 0m) return false;
        if (metric.Code.Contains("OEE", StringComparison.OrdinalIgnoreCase) && (value < 0m || value > 1.5m)) return false;
        if (metric.Code.Contains("TEMPERATURE", StringComparison.OrdinalIgnoreCase) && (value < -50m || value > 400m)) return false;
        if (metric.Code.Contains("SPEED", StringComparison.OrdinalIgnoreCase) && value < 0m) return false;
        return true;
    }

    private static decimal CalculateBestRunMedian(IReadOnlyList<decimal> ascendingValues, BenchmarkMetricDefinition metric)
    {
        if (ascendingValues.Count == 0) return 0m;
        if (metric.NeutralTarget) return Percentile(ascendingValues, 0.50m);

        var take = Math.Max(1, (int)Math.Ceiling(ascendingValues.Count * 0.20m));
        var best = metric.LowerIsBetter
            ? ascendingValues.Take(take).ToList()
            : ascendingValues.Reverse().Take(take).OrderBy(x => x).ToList();
        return Percentile(best, 0.50m);
    }

    public BenchmarkQualityGatePolicy GetQualityGatePolicy()
    {
        var minSnapshotCompleteness = Math.Clamp(_configuration.GetValue<decimal?>("Advisor:MinDataCompletenessForBenchmark") ?? 0.60m, 0m, 1m);
        var minSamples = Math.Clamp(_configuration.GetValue<int?>("Advisor:MinBenchmarkSampleCount") ?? 6, 2, 1000);
        var minMediumSamples = Math.Max(minSamples, Math.Clamp(_configuration.GetValue<int?>("Advisor:MinRunsForBaseline") ?? 30, 2, 5000));
        var minHighSamples = Math.Max(minMediumSamples, Math.Clamp(_configuration.GetValue<int?>("Advisor:MinBenchmarkRunsForHighConfidence") ?? 50, minMediumSamples, 5000));
        var minMediumQuality = Math.Clamp(_configuration.GetValue<decimal?>("Advisor:MinBenchmarkDataQualityForMediumConfidence") ?? 0.60m, 0m, 1m);
        var minHighQuality = Math.Clamp(_configuration.GetValue<decimal?>("Advisor:MinBenchmarkDataQualityForHighConfidence") ?? 0.75m, minMediumQuality, 1m);

        var configuredMinActionable = _configuration.GetValue<string>("Advisor:MinBenchmarkConfidenceForActionableRecommendation");
        if (!Enum.TryParse<AIConfidenceLevel>(configuredMinActionable, ignoreCase: true, out var minActionable))
            minActionable = AIConfidenceLevel.Medium;

        return new BenchmarkQualityGatePolicy(
            MinSnapshotDataCompleteness: minSnapshotCompleteness,
            MinSampleCountForBenchmark: minSamples,
            MinSampleCountForMediumConfidence: minMediumSamples,
            MinSampleCountForHighConfidence: minHighSamples,
            MinDataQualityForMediumConfidence: minMediumQuality,
            MinDataQualityForHighConfidence: minHighQuality,
            MinConfidenceForActionableRecommendation: minActionable,
            LowConfidenceActionRule: "Low-confidence benchmark rows may support inspection context only; they must not create actionable operational recommendations.");
    }

    private static bool IsActionableBenchmark(int sampleCount, decimal dataQuality, AIConfidenceLevel confidenceLevel, BenchmarkQualityGatePolicy gatePolicy)
    {
        if (sampleCount < gatePolicy.MinSampleCountForMediumConfidence) return false;
        if (dataQuality < gatePolicy.MinDataQualityForMediumConfidence) return false;

        return gatePolicy.MinConfidenceForActionableRecommendation switch
        {
            AIConfidenceLevel.High => confidenceLevel == AIConfidenceLevel.High,
            AIConfidenceLevel.Medium => confidenceLevel is AIConfidenceLevel.Medium or AIConfidenceLevel.High,
            _ => true
        };
    }

    private static AIConfidenceLevel DetermineConfidence(int sampleCount, decimal dataQuality, BenchmarkQualityGatePolicy gatePolicy)
    {
        if (sampleCount >= gatePolicy.MinSampleCountForHighConfidence && dataQuality >= gatePolicy.MinDataQualityForHighConfidence)
            return AIConfidenceLevel.High;
        if (sampleCount >= gatePolicy.MinSampleCountForMediumConfidence && dataQuality >= gatePolicy.MinDataQualityForMediumConfidence)
            return AIConfidenceLevel.Medium;
        return AIConfidenceLevel.Low;
    }

    private static decimal Percentile(IReadOnlyList<decimal> ascendingValues, decimal percentile)
    {
        if (ascendingValues.Count == 0) return 0m;
        if (ascendingValues.Count == 1) return ascendingValues[0];

        var position = (ascendingValues.Count - 1) * percentile;
        var lowerIndex = (int)Math.Floor(position);
        var upperIndex = (int)Math.Ceiling(position);
        if (lowerIndex == upperIndex) return ascendingValues[lowerIndex];

        var lower = ascendingValues[lowerIndex];
        var upper = ascendingValues[upperIndex];
        var fraction = position - lowerIndex;
        return lower + (upper - lower) * fraction;
    }

    private static decimal StdDev(IReadOnlyList<decimal> values, decimal mean)
    {
        if (values.Count <= 1) return 0m;
        var variance = values.Sum(x => (x - mean) * (x - mean)) / values.Count;
        return (decimal)Math.Sqrt((double)variance);
    }

    private static decimal Round(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
