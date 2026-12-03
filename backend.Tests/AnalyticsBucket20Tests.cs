using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Bakery.Api.Tests;

public class AnalyticsBucket20Tests
{
    private static AppDbContext NewDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"bucket20-{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task EnsureBuckets20_UsesP1TimeBucket_AndMapsP2VisByPieceSeqRange()
    {
        await using var db = NewDb();
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var start = new DateTime(2026, 5, 12, 8, 0, 0, DateTimeKind.Utc);

        db.Products.Add(new Product
        {
            Id = productId,
            Code = "TEST",
            Name = "Test Product",
            VisToP3Minutes = 5
        });

        db.Runs.Add(new Run
        {
            Id = runId,
            ProductId = productId,
            StartUtc = start,
            EndUtc = start.AddMinutes(60),
            ProductionEndUtc = start.AddMinutes(50),
            Status = RunStatus.Closed
        });

        // Bucket 08:00-08:20 should be driven by P1 pieces 1 and 2.
        db.MeasurementEvents.AddRange(
            Measurement(runId, PointCode.P1, start.AddMinutes(1), piece: 1, row: 1, pos: 1, weight: 100),
            Measurement(runId, PointCode.P1, start.AddMinutes(2), piece: 2, row: 1, pos: 2, weight: 101),
            Measurement(runId, PointCode.P1, start.AddMinutes(21), piece: 3, row: 2, pos: 1, weight: 102),

            // P2 timestamps can arrive later, but the bucket must follow the same P1 piece range.
            Measurement(runId, PointCode.P2, start.AddMinutes(25), piece: 1, row: 1, pos: 1, weight: 99),
            Measurement(runId, PointCode.P2, start.AddMinutes(26), piece: 2, row: 1, pos: 2, weight: 100),
            Measurement(runId, PointCode.P2, start.AddMinutes(27), piece: 3, row: 2, pos: 1, weight: 102),

            // P3 is intentionally time-windowed from VIS + product VisToP3Minutes.
            Measurement(runId, PointCode.P3, start.AddMinutes(12), piece: 1, row: null, pos: null, weight: 98),
            Measurement(runId, PointCode.P3, start.AddMinutes(13), piece: 2, row: null, pos: null, weight: 99)
        );

        db.VisualDefectEvents.AddRange(
            Vis(runId, start.AddMinutes(7), piece: 1, isDefect: false, type: "OK"),
            Vis(runId, start.AddMinutes(8), piece: 2, isDefect: true, type: "BURN"),
            Vis(runId, start.AddMinutes(29), piece: 3, isDefect: true, type: "SHAPE")
        );

        await db.SaveChangesAsync();

        var service = new AnalyticsBucketService(db);
        var buckets = await service.EnsureBuckets20(runId, bucketMinutes: 20);
        var first = buckets.Single(x => x.BucketStartUtc == start);

        Assert.Equal(start, first.BucketStartUtc);
        Assert.Equal(start.AddMinutes(20), first.BucketEndUtc);
        Assert.Equal(1, first.P1StartPieceSeq);
        Assert.Equal(2, first.P1EndPieceSeq);
        Assert.Equal(2, first.P1PieceCount);
        Assert.Equal(2, first.P2PieceCount);

        using var visDoc = JsonDocument.Parse(first.VisParetoJson);
        Assert.Equal(1, visDoc.RootElement.GetProperty("totalDefects").GetInt32());
        Assert.Equal("BURN", visDoc.RootElement.GetProperty("pareto")[0].GetProperty("defectType").GetString());

        using var p3Doc = JsonDocument.Parse(first.P3Json);
        Assert.Equal(2, p3Doc.RootElement.GetProperty("sourceCount").GetInt32());
        Assert.Equal(start.AddMinutes(12), p3Doc.RootElement.GetProperty("p3WindowStartUtc").GetDateTime());
        Assert.Equal(start.AddMinutes(13), p3Doc.RootElement.GetProperty("p3WindowEndUtc").GetDateTime());
    }

    [Fact]
    public async Task GetLastBuckets20_ReadsPersistedBuckets_WithoutRequestPathRecompute()
    {
        await using var db = NewDb();
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var start = new DateTime(2026, 5, 12, 8, 0, 0, DateTimeKind.Utc);

        db.Products.Add(new Product { Id = productId, Code = "READ", Name = "Read Only Buckets", VisToP3Minutes = 5 });
        db.Runs.Add(new Run
        {
            Id = runId,
            ProductId = productId,
            StartUtc = start,
            Status = RunStatus.Running
        });
        db.MeasurementEvents.AddRange(
            Measurement(runId, PointCode.P1, start.AddMinutes(1), piece: 1, row: 1, pos: 1, weight: 100),
            Measurement(runId, PointCode.P1, start.AddMinutes(2), piece: 2, row: 1, pos: 2, weight: 101));
        await db.SaveChangesAsync();

        var service = new AnalyticsBucketService(db);

        var beforeWorker = await service.GetLastBuckets20(runId);
        Assert.Empty(beforeWorker.Buckets);
        Assert.Empty(db.AnalyticsBuckets20);

        await service.EnsureBuckets20(runId);

        var afterWorker = await service.GetLastBuckets20(runId);
        Assert.Single(afterWorker.Buckets);
        Assert.Single(db.AnalyticsBuckets20);
    }

    private static MeasurementEvent Measurement(Guid runId, PointCode point, DateTime ts, int piece, int? row, int? pos, decimal weight) => new()
    {
        RunId = runId,
        Point = point,
        TsUtc = ts,
        PieceSeqIndex = piece,
        RowIndex = row,
        PosInRow = pos,
        WidthMm = 10,
        LengthMm = 20,
        HeightMm = 5,
        VolumeMm3 = 1000,
        EstimatedWeightG = weight
    };

    private static VisualDefectEvent Vis(Guid runId, DateTime ts, int piece, bool isDefect, string type) => new()
    {
        RunId = runId,
        TsUtc = ts,
        PieceSeqIndex = piece,
        IsDefect = isDefect,
        DefectType = type
    };
}

public class LiveBucketMetricsTests
{
    [Fact]
    public void PiecesPerHour_NormalizesTwentyMinuteBucket()
    {
        var pph = LiveBucketMetrics.CalculatePiecesPerHour(
            p1Count: 1000,
            p2Count: 0,
            visCount: 0,
            p3Count: 0,
            packagedProductEquivalent: 0,
            bucketMinutes: 20m,
            targetPiecesPerHour: null);

        Assert.Equal(3000m, pph.P1PiecesPerHour);
    }

    [Fact]
    public void Packaging_UsesP3CountAndProductsPerBox_ForExpectedBoxes()
    {
        var exact = LiveBucketMetrics.CalculatePackaging(
            p3Count: 350,
            productsPerBoxMasterdata: 5m,
            minimumRequiredBoxWeightG: 500m,
            selectedBoxWeights: Enumerable.Range(0, 70).Select(i => new LiveBucketBoxWeight(DateTime.UtcNow.AddSeconds(i), 510m)).ToList());

        Assert.Equal(70, exact.ExpectedFullBoxCount);
        Assert.Equal(0, exact.RemainingLooseProducts);
        Assert.Equal(350, exact.PackagedProductEquivalent);
        Assert.Equal("Complete", exact.PackagingStatus);

        var loose = LiveBucketMetrics.CalculatePackaging(
            p3Count: 353,
            productsPerBoxMasterdata: 5m,
            minimumRequiredBoxWeightG: 500m,
            selectedBoxWeights: Enumerable.Range(0, 70).Select(i => new LiveBucketBoxWeight(DateTime.UtcNow.AddSeconds(i), 510m)).ToList());

        Assert.Equal(70, loose.ExpectedFullBoxCount);
        Assert.Equal(3, loose.RemainingLooseProducts);
        Assert.Equal(350, loose.PackagedProductEquivalent);
    }

    [Fact]
    public void Packaging_CalculatesWeightsOverMinimumAndUnderweightRisk()
    {
        var metrics = LiveBucketMetrics.CalculatePackaging(
            p3Count: 15,
            productsPerBoxMasterdata: 5m,
            minimumRequiredBoxWeightG: 500m,
            selectedBoxWeights: new[]
            {
                new LiveBucketBoxWeight(DateTime.UtcNow.AddSeconds(1), 510m),
                new LiveBucketBoxWeight(DateTime.UtcNow.AddSeconds(2), 500m),
                new LiveBucketBoxWeight(DateTime.UtcNow.AddSeconds(3), 490m),
            });

        Assert.Equal(3, metrics.ExpectedFullBoxCount);
        Assert.Equal(3, metrics.SelectedBoxCount);
        Assert.Equal(500m, metrics.AverageBoxWeightG);
        Assert.Equal(0m, metrics.AverageOverMinimumG);
        Assert.Equal(0.010m, metrics.TotalOverMinimumKg);
        Assert.Equal(0.010m, metrics.GiveawayKg);
        Assert.Equal(1, metrics.UnderweightBoxCount);
        Assert.Equal(33.33m, metrics.UnderweightBoxPct);
    }

    [Fact]
    public void Packaging_ReportsPartialMissingWeights_WhenExpectedBoxesHaveMissingWeights()
    {
        var metrics = LiveBucketMetrics.CalculatePackaging(
            p3Count: 20,
            productsPerBoxMasterdata: 5m,
            minimumRequiredBoxWeightG: 500m,
            selectedBoxWeights: new[]
            {
                new LiveBucketBoxWeight(DateTime.UtcNow.AddSeconds(1), 510m),
                new LiveBucketBoxWeight(DateTime.UtcNow.AddSeconds(2), 512m),
            });

        Assert.Equal(4, metrics.ExpectedFullBoxCount);
        Assert.Equal(2, metrics.SelectedBoxCount);
        Assert.Equal(2, metrics.MissingBoxWeights);
        Assert.Equal("PartialMissingWeights", metrics.PackagingStatus);
        Assert.False(metrics.MetricsFinal);
    }

    [Fact]
    public void Packaging_ReportsMissingMasterdata_StatusesWithoutInventingValues()
    {
        var missingPpb = LiveBucketMetrics.CalculatePackaging(
            p3Count: 20,
            productsPerBoxMasterdata: null,
            minimumRequiredBoxWeightG: 500m,
            selectedBoxWeights: Array.Empty<LiveBucketBoxWeight>());

        Assert.Equal("MissingProductsPerBox", missingPpb.PackagingStatus);
        Assert.Null(missingPpb.ExpectedFullBoxCount);
        Assert.Null(missingPpb.PackagedProductEquivalent);

        var missingMinimum = LiveBucketMetrics.CalculatePackaging(
            p3Count: 20,
            productsPerBoxMasterdata: 5m,
            minimumRequiredBoxWeightG: null,
            selectedBoxWeights: new[] { new LiveBucketBoxWeight(DateTime.UtcNow, 510m) });

        Assert.Equal("MissingMinimumBoxWeight", missingMinimum.PackagingStatus);
        Assert.Null(missingMinimum.AverageOverMinimumG);
        Assert.Null(missingMinimum.TotalOverMinimumKg);
        Assert.Null(missingMinimum.UnderweightBoxCount);
    }
}
