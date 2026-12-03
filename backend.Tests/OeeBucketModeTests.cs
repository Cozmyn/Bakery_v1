using Bakery.Api.Models;
using Bakery.Api.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class OeeBucketModeTests
{
    [Theory]
    [InlineData(null, "legacy")]
    [InlineData("", "legacy")]
    [InlineData("legacy", "legacy")]
    [InlineData("strict", "strict")]
    [InlineData("strict-window", "strict")]
    [InlineData("unknown", "legacy")]
    public void ParseBucketMode_DefaultsSafely(string? input, string expected)
    {
        var mode = OeeService.ParseBucketMode(input);
        Assert.Equal(expected, OeeService.BucketModeName(mode));
    }

    [Fact]
    public async Task ComputeWindow_TreatsDiscardedDoughBatchAsProductsPerBatchVirtualLostBreads()
    {
        await using var db = TestDbFactory.NewDb("oee-discarded-dough-products-per-batch");
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var batchId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddMinutes(-30);
        var end = DateTime.UtcNow;

        db.Products.Add(new Product
        {
            Id = productId,
            Code = "OEE-DISCARD",
            Name = "OEE Discarded Dough Bread",
            IdealCycleTimeSec = 2,
            ValuePerUnit = 2m,
            Source = "test"
        });
        db.Runs.Add(new Run
        {
            Id = runId,
            ProductId = productId,
            StartUtc = start,
            ProductionEndUtc = end,
            EndUtc = end,
            Status = RunStatus.Closed,
            Source = "test"
        });
        db.Batches.Add(new Batch
        {
            Id = batchId,
            RunId = runId,
            BatchNumber = 1,
            Status = BatchStatus.Closed,
            Disposition = BatchDisposition.Discarded,
            Source = "test"
        });
        db.BatchWasteEvents.Add(new BatchWasteEvent
        {
            RunId = runId,
            BatchId = batchId,
            TsUtc = start.AddMinutes(5),
            WasteType = "DISCARDED_DOUGH_BATCH",
            AmountKg = 25m,
            EquivalentUnits = 120m,
            ValueLoss = 240m,
            Source = "test"
        });
        await db.SaveChangesAsync();

        var result = await new OeeService(db).ComputeWindow(runId, start, end, end);

        Assert.True(result.Running);
        Assert.Equal(120m, result.Extras.PrelineScrapUnits);
        Assert.Equal(240m, result.Extras.PrelineScrapValue);
        Assert.Equal(120m, result.Segments.Single(x => x.SegmentId == 1).Counts.PrelineScrapUnits);
        Assert.Contains("DISCARDED_DOUGH_BATCH", OeeService.DiscardedDoughWasteTypes);
    }
}
