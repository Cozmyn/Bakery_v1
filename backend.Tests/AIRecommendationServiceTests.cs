using System.Text.Json;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Bakery.Api.Tests;

public class AIRecommendationServiceTests
{
    [Fact]
    public async Task GenerateAsync_SkipsDeviationWithoutRootCauseCandidate()
    {
        await using var db = TestDbFactory.NewDb("ai-rec-no-cause");
        var deviation = SeedDeviation(db, metricCode: "DEFECT_RATE_PCT", actual: 8m, expected: 2m, confidence: 0.90m);
        await db.SaveChangesAsync();

        var service = NewService(db);
        var result = await service.GenerateAsync(new AIRecommendationService.GenerateRequest(deviation.Id, null), CancellationToken.None);

        Assert.Equal(1, result.DeviationsRequested);
        Assert.Equal(0, result.RecommendationsCreated);
        Assert.Equal(1, result.DeviationsSkipped);
        Assert.Equal("skipped_missing_root_cause", result.Recommendations.Single().Status);
    }

    [Fact]
    public async Task GenerateAsync_FallsBackToInspectOnlyWhenEvidenceIsWeak()
    {
        await using var db = TestDbFactory.NewDb("ai-rec-weak");
        var deviation = SeedDeviation(db, metricCode: "DEFECT_RATE_PCT", actual: null, expected: null, confidence: 0.25m);
        SeedCause(db, deviation, AIRootCauseCategory.QualityDefect, AIActionType.QualityHoldReview, confidence: 0.25m);
        await db.SaveChangesAsync();

        var service = NewService(db);
        var result = await service.GenerateAsync(new AIRecommendationService.GenerateRequest(deviation.Id, null), CancellationToken.None);

        Assert.Equal(1, result.RecommendationsCreated);
        var rec = db.AIRecommendations.Single();
        Assert.Equal(AIActionType.InspectOnly, rec.ActionType);
        Assert.Equal(AIRiskLevel.Low, rec.RiskLevel);
        Assert.False(rec.ApprovalRequired);
        Assert.Contains("NeedsMoreEvidence", rec.EvidenceJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("inspect-only", rec.SafetyNotes ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GenerateAsync_RequiresHumanReviewForMediumRiskAdvisoryAction()
    {
        await using var db = TestDbFactory.NewDb("ai-rec-human-review");
        var deviation = SeedDeviation(db, metricCode: "AVERAGE_LINE_SPEED", actual: 0.75m, expected: 1.00m, confidence: 0.95m);
        SeedCause(db, deviation, AIRootCauseCategory.LineSpeed, AIActionType.AdjustSpeedWithApproval, confidence: 0.95m);
        db.ProductProcessLimits.Add(new ProductProcessLimits
        {
            ProductId = deviation.ProductId, LineSpeedTargetMps = 1.00m,
            LineSpeedMinMps = 0.70m, LineSpeedMaxMps = 1.10m
        });
        await db.SaveChangesAsync();

        var service = NewService(db);
        var result = await service.GenerateAsync(new AIRecommendationService.GenerateRequest(deviation.Id, null), CancellationToken.None);

        Assert.Equal(1, result.RecommendationsCreated);
        var rec = db.AIRecommendations.Single();
        Assert.Equal(AIActionType.AdjustSpeedWithApproval, rec.ActionType);
        Assert.Equal(AIRiskLevel.Medium, rec.RiskLevel);
        Assert.True(rec.ApprovalRequired);
        Assert.Contains("HumanReviewRequired", rec.EvidenceJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cannot and will not change line speed", rec.RecommendedAction, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("write to plc", rec.RecommendedAction, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GenerateAsync_BlocksUnconfirmedMaterialAdviceUntilTraceabilityExists()
    {
        await using var db = TestDbFactory.NewDb("ai-rec-material");
        var deviation = SeedDeviation(db, metricCode: "DEFECT_RATE_PCT", actual: 8m, expected: 2m, confidence: 0.90m);
        SeedCause(db, deviation, AIRootCauseCategory.MaterialPossibleUnconfirmed, AIActionType.MaterialCheckManual, confidence: 0.90m);
        await db.SaveChangesAsync();

        var service = NewService(db);
        var result = await service.GenerateAsync(new AIRecommendationService.GenerateRequest(deviation.Id, null), CancellationToken.None);

        Assert.Equal(1, result.RecommendationsCreated);
        var rec = db.AIRecommendations.Single();
        Assert.Equal(AIActionType.InspectOnly, rec.ActionType);
        Assert.False(rec.ApprovalRequired);
        Assert.Contains("material_lot_traceability_not_integrated", rec.EvidenceJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NeedsMoreEvidence", rec.EvidenceJson, StringComparison.OrdinalIgnoreCase);
    }

    private static AIRecommendationService NewService(Bakery.Api.Data.AppDbContext db) =>
        new(db, TestDbFactory.Config(
            ("Advisor:MinEvidenceItemsForRecommendation", "6"),
            ("Advisor:ValidateRecommendationLanguage", "true")),
            NullLogger<AIRecommendationService>.Instance);

    private static AIDeviationEvent SeedDeviation(Bakery.Api.Data.AppDbContext db, string metricCode, decimal? actual, decimal? expected, decimal confidence)
    {
        var product = new Product { Id = Guid.NewGuid(), Code = "TST", Name = "Test Bun" };
        var run = new Run { Id = Guid.NewGuid(), ProductId = product.Id, StartUtc = DateTime.UtcNow.AddHours(-1), Status = RunStatus.Running };
        var deviation = new AIDeviationEvent
        {
            Id = Guid.NewGuid(),
            RunId = run.Id,
            ProductId = product.Id,
            MetricCode = metricCode,
            ActualValue = actual,
            ExpectedValue = expected,
            BenchmarkMedian = expected,
            DeviationPercent = actual.HasValue && expected.HasValue && expected.Value != 0m
                ? Math.Round((actual.Value - expected.Value) / Math.Abs(expected.Value) * 100m, 2)
                : null,
            Direction = actual.HasValue && expected.HasValue && actual.Value > expected.Value ? "HIGH" : "LOW",
            Severity = AISeverity.Warning,
            Status = AIDeviationStatus.Open,
            ConfidenceScore = confidence,
            DetectionReason = "test deviation",
            EvidenceJson = "{}",
            DedupeKey = Guid.NewGuid().ToString("N"),
            DetectedAtUtc = DateTime.UtcNow
        };
        db.Products.Add(product);
        db.Runs.Add(run);
        db.AIDeviationEvents.Add(deviation);
        return deviation;
    }

    private static void SeedCause(Bakery.Api.Data.AppDbContext db, AIDeviationEvent deviation, AIRootCauseCategory category, AIActionType actionType, decimal confidence)
    {
        db.AIRootCauseCandidates.Add(new AIRootCauseCandidate
        {
            Id = Guid.NewGuid(),
            DeviationEventId = deviation.Id,
            Category = category,
            CauseCode = category.ToString().ToUpperInvariant(),
            CauseTitle = $"{category} possible contributor",
            EvidenceJson = JsonSerializer.Serialize(new { source = "unit-test" }),
            ContributionScore = confidence,
            ConfidenceScore = confidence,
            ConfidenceLevel = confidence >= 0.70m ? AIConfidenceLevel.High : confidence >= 0.40m ? AIConfidenceLevel.Medium : AIConfidenceLevel.Low,
            Rank = 1,
            RecommendedActionType = actionType
        });
    }
}
