using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Bakery.Api.Tests;

public class AILiveDeviationMonitorServiceTests
{
    [Fact]
    public async Task DetectLatestAsync_CreatesDeviationWhenLiveMetricExceedsBenchmarkBand()
    {
        await using var db = TestDbFactory.NewDb("deviation-create");
        var ids = SeedLiveWindowWithBenchmark(db, defectRateActual: 8m, benchmarkMedian: 2m, benchmarkP75: 3m);
        await db.SaveChangesAsync();

        var service = NewService(db);
        var result = await service.DetectLatestAsync(new AILiveDeviationMonitorService.DetectRequest(null, ids.WindowId, CreateWindowIfMissing: false), CancellationToken.None);

        Assert.True(result.MetricsEvaluated > 0);
        Assert.Equal(1, result.DeviationsCreated);
        var item = result.Deviations.Single(x => x.MetricCode == "DEFECT_RATE_PCT");
        Assert.Equal("created", item.Status);
        Assert.Equal("HIGH", item.Direction);
        Assert.NotNull(item.DeviationEventId);
        var persisted = await db.AIDeviationEvents.SingleAsync(x => x.Id == item.DeviationEventId);
        Assert.Equal("DEFECT_RATE_PCT", persisted.MetricCode);
        Assert.Contains("detectionThresholds", persisted.EvidenceJson);
    }

    [Fact]
    public async Task DetectLatestAsync_SuppressesDuplicateOpenDeviationInsideCooldown()
    {
        await using var db = TestDbFactory.NewDb("deviation-cooldown");
        var ids = SeedLiveWindowWithBenchmark(db, defectRateActual: 8m, benchmarkMedian: 2m, benchmarkP75: 3m);
        var dedupeKey = $"{ids.RunId:N}:{ids.ProductId:N}:DEFECT_RATE_PCT:HIGH";
        db.AIDeviationEvents.Add(new AIDeviationEvent
        {
            Id = Guid.NewGuid(),
            RunId = ids.RunId,
            ProductId = ids.ProductId,
            LiveWindowFeatureId = ids.WindowId,
            ProductBenchmarkId = ids.BenchmarkId,
            MetricCode = "DEFECT_RATE_PCT",
            ActualValue = 7m,
            ExpectedValue = 2m,
            DeviationPercent = 250m,
            Direction = "HIGH",
            Severity = AISeverity.Warning,
            Status = AIDeviationStatus.Open,
            ConfidenceScore = 0.9m,
            DetectionReason = "existing open deviation",
            EvidenceJson = "{}",
            DedupeKey = dedupeKey,
            DetectedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var service = NewService(db);
        var result = await service.DetectLatestAsync(new AILiveDeviationMonitorService.DetectRequest(null, ids.WindowId, CreateWindowIfMissing: false), CancellationToken.None);

        Assert.Equal(0, result.DeviationsCreated);
        Assert.Equal(1, result.DeviationsSuppressed);
        Assert.Contains(result.Deviations, x => x.MetricCode == "DEFECT_RATE_PCT" && x.Status == "suppressed_cooldown");
    }

    [Fact]
    public async Task DetectLatestAsync_CreatesWidthAndHeightDeviationsFromEngineeringLimits()
    {
        await using var db = TestDbFactory.NewDb("deviation-width-height");
        var product = new Product { Id = Guid.NewGuid(), Code = "DIM", Name = "Dimensional Bun" };
        var run = new Run { Id = Guid.NewGuid(), ProductId = product.Id, StartUtc = DateTime.UtcNow.AddHours(-1), Status = RunStatus.Running, LineId = "LINE-1" };
        var window = new AILiveWindowFeature
        {
            Id = Guid.NewGuid(),
            RunId = run.Id,
            ProductId = product.Id,
            WindowStartUtc = DateTime.UtcNow.AddMinutes(-20),
            WindowEndUtc = DateTime.UtcNow,
            AverageP2Width = 72m,
            AverageP3Height = 18m,
            DataCompletenessScore = 1.0m,
            LineId = "LINE-1"
        };
        db.Products.Add(product);
        db.Runs.Add(run);
        db.AILiveWindowFeatures.Add(window);
        db.ProductTolerances.Add(new ProductTolerance { ProductId = product.Id, Point = PointCode.P2, WidthMinMm = 50m, WidthMaxMm = 60m });
        db.ProductTolerances.Add(new ProductTolerance { ProductId = product.Id, Point = PointCode.P3, HeightMinMm = 22m, HeightMaxMm = 30m, LengthMinMm = 90m, LengthMaxMm = 110m, WidthMinMm = 40m, WidthMaxMm = 50m });
        await db.SaveChangesAsync();

        var result = await NewService(db).DetectLatestAsync(new AILiveDeviationMonitorService.DetectRequest(null, window.Id, CreateWindowIfMissing: false), CancellationToken.None);

        Assert.Equal(2, result.DeviationsCreated);
        Assert.Contains(result.Deviations, x => x.MetricCode == "P2_WIDTH" && x.Status == "created" && x.Direction == "HIGH");
        Assert.Contains(result.Deviations, x => x.MetricCode == "P3_HEIGHT" && x.Status == "created" && x.Direction == "LOW");
        Assert.Equal(2, await db.AIDeviationEvents.CountAsync());
        Assert.All(db.AIDeviationEvents, d => Assert.Equal("advisory_only", d.DecisionPolicyStatus));
    }

    private static AILiveDeviationMonitorService NewService(Bakery.Api.Data.AppDbContext db)
    {
        var config = TestDbFactory.Config(
            ("Advisor:DeviationDetection:DefaultSoftDeviationPercent", "5"),
            ("Advisor:DeviationDetection:DefaultHardDeviationPercent", "10"),
            ("Advisor:DeviationDetection:DefaultMinDataCompleteness", "0.40"),
            ("Advisor:DeviationDetection:DefaultCooldownMinutes", "30"));
        var oee = new OeeService(db);
        var live = new AILiveFeatureWindowService(db, oee, config, NullLogger<AILiveFeatureWindowService>.Instance);
        return new AILiveDeviationMonitorService(db, live, config, NullLogger<AILiveDeviationMonitorService>.Instance);
    }

    private static (Guid ProductId, Guid RunId, Guid WindowId, Guid BenchmarkId) SeedLiveWindowWithBenchmark(Bakery.Api.Data.AppDbContext db, decimal defectRateActual, decimal benchmarkMedian, decimal benchmarkP75)
    {
        var product = new Product { Id = Guid.NewGuid(), Code = "TST", Name = "Test Bun" };
        var run = new Run { Id = Guid.NewGuid(), ProductId = product.Id, StartUtc = DateTime.UtcNow.AddHours(-1), Status = RunStatus.Running };
        var window = new AILiveWindowFeature
        {
            Id = Guid.NewGuid(),
            RunId = run.Id,
            ProductId = product.Id,
            WindowStartUtc = DateTime.UtcNow.AddMinutes(-20),
            WindowEndUtc = DateTime.UtcNow,
            DefectRatePct = defectRateActual,
            DataCompletenessScore = 1.0m,
            LineId = "LINE-1"
        };
        var benchmark = new AIProductBenchmark
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            MetricCode = "DEFECT_RATE_PCT",
            SegmentId = 0,
            SampleCount = 30,
            Mean = benchmarkMedian,
            Median = benchmarkMedian,
            P25 = 1m,
            P75 = benchmarkP75,
            P90 = benchmarkP75 + 1m,
            DataQualityScore = 0.95m,
            ConfidenceLevel = AIConfidenceLevel.High,
            ValidFromUtc = DateTime.UtcNow.AddDays(-30),
            ComputedAtUtc = DateTime.UtcNow
        };
        db.Products.Add(product);
        db.Runs.Add(run);
        db.AILiveWindowFeatures.Add(window);
        db.AIProductBenchmarks.Add(benchmark);
        return (product.Id, run.Id, window.Id, benchmark.Id);
    }
}
