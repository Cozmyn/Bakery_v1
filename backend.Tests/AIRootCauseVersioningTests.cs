using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Bakery.Api.Tests;

public class AIRootCauseVersioningTests
{
    [Fact]
    public async Task ScoreAsync_ForceSupersedesPreviousCandidates_InsteadOfDeletingAuditHistory()
    {
        await using var db = TestDbFactory.NewDb("ai-root-cause-versioning");
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var windowId = Guid.NewGuid();
        var deviationId = Guid.NewGuid();
        var oldCandidateId = Guid.NewGuid();

        db.Products.Add(new Product { Id = productId, Code = "RC", Name = "Root Cause Test Bread" });
        db.Runs.Add(new Run { Id = runId, ProductId = productId, StartUtc = DateTime.UtcNow.AddHours(-1), Status = RunStatus.Running, LineId = "LINE-1" });
        db.ProductProcessLimits.Add(new ProductProcessLimits
        {
            ProductId = productId,
            LineSpeedMinMps = 0.70m,
            LineSpeedTargetMps = 0.90m,
            LineSpeedMaxMps = 1.10m,
            ProductsPerHourMin = 5000m,
            ProductsPerHourTarget = 6500m,
            ProductsPerHourMax = 8000m
        });
        db.AILiveWindowFeatures.Add(new AILiveWindowFeature
        {
            Id = windowId,
            RunId = runId,
            ProductId = productId,
            WindowStartUtc = DateTime.UtcNow.AddMinutes(-20),
            WindowEndUtc = DateTime.UtcNow,
            AverageLineSpeed = 0.45m,
            ProductsPerHour = 4100m,
            DataCompletenessScore = 0.95m,
            LineId = "LINE-1"
        });
        db.AIDeviationEvents.Add(new AIDeviationEvent
        {
            Id = deviationId,
            RunId = runId,
            ProductId = productId,
            LiveWindowFeatureId = windowId,
            MetricCode = "AVERAGE_LINE_SPEED",
            ActualValue = 0.45m,
            ExpectedValue = 0.90m,
            Direction = "LOW",
            Severity = AISeverity.Warning,
            Status = AIDeviationStatus.Open,
            ConfidenceScore = 0.92m,
            DetectionReason = "line speed below expected range",
            EvidenceJson = "{}",
            DedupeKey = Guid.NewGuid().ToString("N"),
            DetectedAtUtc = DateTime.UtcNow
        });
        db.AIRootCauseCandidates.Add(new AIRootCauseCandidate
        {
            Id = oldCandidateId,
            DeviationEventId = deviationId,
            Category = AIRootCauseCategory.LineSpeed,
            CauseCode = "OLD_SPEED_HYPOTHESIS",
            CauseTitle = "Old speed hypothesis",
            EvidenceJson = "{\"source\":\"old\"}",
            ContributionScore = 0.60m,
            ConfidenceScore = 0.60m,
            ConfidenceLevel = AIConfidenceLevel.Medium,
            Rank = 1,
            CandidateBatchId = Guid.NewGuid(),
            CandidateBatchVersion = 1,
            IsCurrent = true,
            IsSuperseded = false,
            RootCauseScoringVersion = "root-cause-scoring.v1"
        });
        await db.SaveChangesAsync();

        var service = new AIRootCauseScoringService(
            db,
            TestDbFactory.Config(
                ("Advisor:RootCauseMinObservableEvidenceItems", "1"),
                ("Advisor:RootCauseMinConfidenceForOperationalHypothesis", "0.30"),
                ("Advisor:RootCauseExpertValidationRequired", "true")),
            NullLogger<AIRootCauseScoringService>.Instance);

        var result = await service.ScoreAsync(new AIRootCauseScoringService.ScoreRequest(deviationId, null, Force: true), CancellationToken.None);

        Assert.Equal(1, result.DeviationsProcessed);
        Assert.True(result.CandidatesCreated > 0);

        var oldCandidate = await db.AIRootCauseCandidates.SingleAsync(x => x.Id == oldCandidateId);
        Assert.True(oldCandidate.IsSuperseded);
        Assert.False(oldCandidate.IsCurrent);
        Assert.NotNull(oldCandidate.SupersededAtUtc);

        var currentCandidates = await db.AIRootCauseCandidates
            .Where(x => x.DeviationEventId == deviationId && !x.IsSuperseded)
            .ToListAsync();
        Assert.NotEmpty(currentCandidates);
        Assert.All(currentCandidates, c =>
        {
            Assert.Equal(2, c.CandidateBatchVersion);
            Assert.True(c.IsCurrent);
            Assert.False(c.IsSuperseded);
            Assert.Equal("AdvisoryOnlyHumanReview", c.DecisionPolicyStatus);
        });

        Assert.Equal(1, await db.AIRootCauseCandidates.CountAsync(x => x.Id == oldCandidateId));
    }
}
