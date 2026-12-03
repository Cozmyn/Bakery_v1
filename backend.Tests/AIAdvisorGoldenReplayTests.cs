using System.Text.Json;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class AIAdvisorGoldenReplayTests
{
    private static readonly string FixturePath = Path.Combine(AppContext.BaseDirectory, "TestData", "ai_advisor_golden_cases.json");

    [Fact]
    public void GoldenCaseCatalog_CoversAcceptedLineModelAndSafetyRegressions()
    {
        Assert.True(File.Exists(FixturePath), $"Missing golden replay fixture: {FixturePath}");
        using var doc = JsonDocument.Parse(File.ReadAllText(FixturePath));
        var cases = doc.RootElement.GetProperty("cases").EnumerateArray().ToList();
        var ids = cases.Select(c => c.GetProperty("caseId").GetString()).Where(id => id is not null).Select(id => id!).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Equal(10, cases.Count);
        Assert.Contains("p1-500-p2-500-vis-500-p3-350-products-per-box-5", ids);
        Assert.Contains("p3-353-products-per-box-5-loose-products-3", ids);
        Assert.Contains("p1-p2-dimensional-imbalance-blocks-packaging-reduction", ids);
        Assert.Contains("p3-dimensions-out-of-masterdata-block-packaging-optimization", ids);
        Assert.Contains("underweight-boxes-block-giveaway-optimization", ids);
        Assert.Contains("proofer-out-of-range-aligns-with-p2-dimensional-growth", ids);
        Assert.Contains("oven-out-of-range-aligns-with-vis-defect-increase", ids);
        Assert.Contains("cooler-freezer-out-of-range-aligns-with-p3-dimension-drift", ids);
        Assert.Contains("discarded-dough-batch-products-per-batch-virtual-loss", ids);
        Assert.Contains("bad-telemetry-rejected-or-quarantined", ids);

        Assert.All(cases, c =>
        {
            Assert.True(c.GetProperty("advisoryOnly").GetBoolean());
            Assert.False(c.GetProperty("machineControlAllowed").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(c.GetProperty("expectedReliabilityStatus").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(c.GetProperty("expectedActionType").GetString()));
        });
    }

    [Theory]
    [InlineData(350, 70, 0, 350)]
    [InlineData(353, 70, 3, 350)]
    public async Task GoldenReplay_PackagingUsesP3CountAndProductsPerBox_NotTimeWindowOrBreadToBoxIdentity(int p3Count, int expectedFullBoxes, int remainingLooseProducts, int expectedMatchedProducts)
    {
        await using var db = TestDbFactory.NewDb($"golden-packaging-{p3Count}");
        var product = new Product { Id = Guid.NewGuid(), Code = "GOLD", Name = "Golden Bread", ValuePerUnit = 1.25m, NominalUnitWeightG_P3 = 100m };
        var run = new Run { Id = Guid.NewGuid(), ProductId = product.Id, StartUtc = DateTime.UtcNow.AddHours(-1), Status = RunStatus.Running, LineId = "LINE-1" };
        var limits = new ProductProcessLimits
        {
            ProductId = product.Id,
            PackProductsPerBoxTarget = 5m,
            PackAverageWeightMinG = 495m,
            PackAverageWeightTargetG = 500m,
            PackAverageWeightMaxG = 520m
        };
        db.Products.Add(product);
        db.Runs.Add(run);
        db.ProductProcessLimits.Add(limits);
        for (var i = 0; i < expectedFullBoxes; i++)
        {
            var ts = DateTime.UtcNow.AddMinutes(i);
            db.PackagingLoadEvents.Add(new PackagingLoadEvent { RunId = run.Id, TsUtc = ts, ProductsInBox = 5, TargetProductsInBox = 5, SourceDeviceId = "golden-pack" });
            db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = run.Id, TsUtc = ts.AddSeconds(5), WeightG = 512m, SourceDeviceId = "golden-scale" });
        }
        await db.SaveChangesAsync();

        var matcher = new AIPackagingCohortMatcherService(db, TestDbFactory.Config());
        var result = await matcher.MatchAsync(run, product, limits, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(20), p3Count, p3ProductsBeforeCohort: 0, CancellationToken.None);

        Assert.Equal(expectedFullBoxes, result.MatchedBoxCount);
        Assert.Equal(expectedMatchedProducts, result.MatchedProductCount);
        using var matchDoc = JsonDocument.Parse(result.MatchJson);
        var root = matchDoc.RootElement;
        Assert.Equal("count_based_from_p3_products_per_box", root.GetProperty("matching").GetString());
        Assert.Equal(expectedFullBoxes, root.GetProperty("expectedFullBoxCount").GetInt32());
        Assert.Equal(remainingLooseProducts, root.GetProperty("remainingLooseProducts").GetInt32());
        Assert.Contains("no per-bread or per-box product identity", result.MatchJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not from an independent time window", result.MatchJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("strict_1_to_1_packaging_identity", result.MatchJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void GoldenReplay_BadTelemetryIsRejectedBeforeItCanFeedAiWindows()
    {
        var run = new Run
        {
            Id = Guid.NewGuid(),
            ProductId = Guid.NewGuid(),
            StartUtc = DateTime.UtcNow.AddMinutes(-30),
            Status = RunStatus.Running
        };

        var bad = LiveInputValidator.ValidateTelemetry(
            prooferTemperatureC: 120m,
            prooferTimeMinutes: 40m,
            lineSpeedMps: 0.8m,
            productsPerHour: 6000m,
            ovenZone1TemperatureC: 180m,
            ovenZone2TemperatureC: 185m,
            ovenZone3TemperatureC: 190m,
            ovenZone4TemperatureC: 195m,
            coolerTemperatureC: 3m,
            freezerTemperatureC: -18m,
            ambientTemperatureC: 23m,
            ambientHumidityPct: 150m,
            sourceDeviceId: "operator/panel-1");
        var futureTs = LiveInputValidator.ValidateTimestamp(DateTime.UtcNow.AddHours(2), run);

        Assert.False(bad.IsValid);
        Assert.False(futureTs.IsValid);
        Assert.Contains(bad.Errors, e => e.Contains("Proofer temperature", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(bad.Errors, e => e.Contains("Ambient humidity", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(futureTs.Errors, e => e.Contains("future", StringComparison.OrdinalIgnoreCase));
    }
}
