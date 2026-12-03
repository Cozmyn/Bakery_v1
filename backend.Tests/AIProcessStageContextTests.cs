using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Bakery.Api.Tests;

public class AIProcessStageContextTests
{
    [Theory]
    [InlineData("P2_WIDTH", 42, null, null, null, "PROOFER_OUT_OF_RANGE", "Proofer")]
    [InlineData("DEFECT_RATE_PCT", null, 245, null, null, "OVEN_ZONE_OUT_OF_RANGE", "Oven")]
    [InlineData("P3_HEIGHT", null, null, 18, null, "COOLING_FREEZING_OUT_OF_RANGE", "CoolingFreezing")]
    [InlineData("P3_HEIGHT", null, null, null, -5, "COOLING_FREEZING_OUT_OF_RANGE", "CoolingFreezing")]
    public async Task RootCauseScoring_UsesStageTelemetryOnlyAsAlignedContext(string metricCode, int? prooferTemp, int? ovenTemp, int? coolerTemp, int? freezerTemp, string expectedCauseCode, string expectedCategory)
    {
        await using var db = TestDbFactory.NewDb("ai-process-stage-context");
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var windowId = Guid.NewGuid();
        var deviationId = Guid.NewGuid();

        db.Products.Add(new Product { Id = productId, Code = "STAGE", Name = "Stage Context Bread" });
        db.Runs.Add(new Run { Id = runId, ProductId = productId, StartUtc = DateTime.UtcNow.AddHours(-1), Status = RunStatus.Running, LineId = "LINE-1" });
        db.ProductProcessLimits.Add(new ProductProcessLimits
        {
            ProductId = productId,
            ProoferTemperatureMinC = 35m,
            ProoferTemperatureTargetC = 37m,
            ProoferTemperatureMaxC = 39m,
            OvenZone1TemperatureMinC = 175m,
            OvenZone1TemperatureTargetC = 185m,
            OvenZone1TemperatureMaxC = 195m,
            CoolerTemperatureMinC = 2m,
            CoolerTemperatureTargetC = 5m,
            CoolerTemperatureMaxC = 8m,
            FreezerTemperatureMinC = -22m,
            FreezerTemperatureTargetC = -18m,
            FreezerTemperatureMaxC = -16m,
            PackProductsPerBoxTarget = 5m,
            PackAverageWeightMinG = 495m,
            PackAverageWeightTargetG = 500m,
            PackAverageWeightMaxG = 520m
        });
        db.AILiveWindowFeatures.Add(new AILiveWindowFeature
        {
            Id = windowId,
            RunId = runId,
            ProductId = productId,
            WindowStartUtc = DateTime.UtcNow.AddMinutes(-20),
            WindowEndUtc = DateTime.UtcNow,
            AverageProoferTemperature = prooferTemp,
            AverageOvenZone1Temperature = ovenTemp,
            AverageCoolerTemperature = coolerTemp,
            AverageFreezerTemperature = freezerTemp,
            AverageP2Width = metricCode == "P2_WIDTH" ? 72m : null,
            AverageP3Height = metricCode == "P3_HEIGHT" ? 18m : null,
            DefectRatePct = metricCode == "DEFECT_RATE_PCT" ? 8m : null,
            DataCompletenessScore = 0.95m,
            LineId = "LINE-1"
        });
        db.AIDeviationEvents.Add(new AIDeviationEvent
        {
            Id = deviationId,
            RunId = runId,
            ProductId = productId,
            LiveWindowFeatureId = windowId,
            MetricCode = metricCode,
            ActualValue = metricCode == "DEFECT_RATE_PCT" ? 8m : metricCode == "P3_HEIGHT" ? 18m : 72m,
            ExpectedValue = metricCode == "DEFECT_RATE_PCT" ? 2m : metricCode == "P3_HEIGHT" ? 25m : 60m,
            Direction = metricCode == "P3_HEIGHT" ? "LOW" : "HIGH",
            Severity = AISeverity.Warning,
            Status = AIDeviationStatus.Open,
            ConfidenceScore = 0.90m,
            DetectionReason = "stage-aligned golden replay deviation",
            EvidenceJson = "{}",
            DedupeKey = Guid.NewGuid().ToString("N"),
            DetectedAtUtc = DateTime.UtcNow,
            ReliabilityStatus = "LiveDeviationEvidence",
            HumanReviewRequired = true,
            DecisionPolicyStatus = "advisory_only"
        });
        await db.SaveChangesAsync();

        var service = new AIRootCauseScoringService(
            db,
            TestDbFactory.Config(
                ("Advisor:RootCauseMinObservableEvidenceItems", "1"),
                ("Advisor:RootCauseMinConfidenceForOperationalHypothesis", "0.30")),
            NullLogger<AIRootCauseScoringService>.Instance);

        var result = await service.ScoreAsync(new AIRootCauseScoringService.ScoreRequest(deviationId, null, Force: true), CancellationToken.None);

        Assert.Equal(1, result.DeviationsProcessed);
        var candidate = await db.AIRootCauseCandidates.SingleOrDefaultAsync(x => x.DeviationEventId == deviationId && x.CauseCode == expectedCauseCode);
        Assert.NotNull(candidate);
        Assert.Equal(expectedCategory, candidate!.Category.ToString());
        Assert.Contains("configured range", candidate.EvidenceJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("advisoryOnly", candidate.EvidenceJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("confirmed root cause", candidate.EvidenceJson, StringComparison.OrdinalIgnoreCase);
    }
}
