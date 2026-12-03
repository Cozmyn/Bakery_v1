using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Bakery.Api.Tests;

public class AIRecommendationWorkflowServiceTests
{
    [Fact]
    public async Task ApproveAsync_BlocksNeedsMoreEvidenceAndWritesAuditRow()
    {
        await using var db = TestDbFactory.NewDb("workflow-block");
        var recommendation = SeedRecommendation(db, evidenceJson: "{\"reliabilityStatus\":\"NeedsMoreEvidence\",\"requiresMoreEvidence\":true}");
        await db.SaveChangesAsync();

        var service = new AIRecommendationWorkflowService(db, NullLogger<AIRecommendationWorkflowService>.Instance);
        var result = await service.ApproveAsync(recommendation.Id, "qa@example.com", "reviewed", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("invalid_state", result.Status);
        Assert.Equal(AIRecommendationStatus.Pending, recommendation.Status);
        var audit = await db.AIRecommendationWorkflowAudits.SingleAsync();
        Assert.Equal("APPROVAL_BLOCKED", audit.TransitionType);
        Assert.Equal("Blocked", audit.PolicyDecision);
        Assert.True(audit.AdvisoryOnly);
        Assert.False(audit.MachineControlAllowed);
    }

    [Fact]
    public async Task MarkImplementedAsync_RequiresResultAfterExternalAction()
    {
        await using var db = TestDbFactory.NewDb("workflow-implemented-note");
        var recommendation = SeedRecommendation(db, status: AIRecommendationStatus.Approved, evidenceJson: "{\"reliabilityStatus\":\"ActionableWithHumanApproval\"}");
        await db.SaveChangesAsync();

        var service = new AIRecommendationWorkflowService(db, NullLogger<AIRecommendationWorkflowService>.Instance);
        var result = await service.MarkImplementedAsync(recommendation.Id, "manager@example.com", "", "missing note", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(AIRecommendationStatus.Approved, recommendation.Status);
        var audit = await db.AIRecommendationWorkflowAudits.SingleAsync();
        Assert.Equal("IMPLEMENTATION_BLOCKED", audit.TransitionType);
        Assert.Equal("Blocked", audit.PolicyDecision);
    }

    [Fact]
    public async Task MarkImplementedAsync_RecordsExternalManualOnlyImplementation()
    {
        await using var db = TestDbFactory.NewDb("workflow-implemented-ok");
        var recommendation = SeedRecommendation(db, status: AIRecommendationStatus.Approved, evidenceJson: "{\"reliabilityStatus\":\"ActionableWithHumanApproval\"}");
        await db.SaveChangesAsync();

        var service = new AIRecommendationWorkflowService(db, NullLogger<AIRecommendationWorkflowService>.Instance);
        var result = await service.MarkImplementedAsync(recommendation.Id, "manager@example.com", "Operator inspected packaging and recorded no machine changes.", "done", CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal("Implemented", result.RecommendationStatus);
        Assert.True(result.ExternalManualActionOnly);
        Assert.True(result.AdvisoryOnly);
        Assert.Equal(AIRecommendationStatus.Implemented, recommendation.Status);
        var audit = await db.AIRecommendationWorkflowAudits.SingleAsync();
        Assert.Equal("IMPLEMENTED_EXTERNALLY", audit.TransitionType);
        Assert.True(audit.ExternalManualActionOnly);
        Assert.False(audit.MachineControlAllowed);
        Assert.Contains("external/manual", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static AIRecommendation SeedRecommendation(Bakery.Api.Data.AppDbContext db, AIRecommendationStatus status = AIRecommendationStatus.Pending, string evidenceJson = "{}")
    {
        var product = new Product { Id = Guid.NewGuid(), Code = "TST", Name = "Test Bun" };
        var run = new Run { Id = Guid.NewGuid(), ProductId = product.Id, StartUtc = DateTime.UtcNow.AddHours(-1), Status = RunStatus.Running };
        var rec = new AIRecommendation
        {
            Id = Guid.NewGuid(),
            RunId = run.Id,
            ProductId = product.Id,
            Title = "Review packaging signal",
            Summary = "Advisory-only test recommendation.",
            RecommendedAction = "Review the area manually.",
            ActionType = AIActionType.CheckPackaging,
            RiskLevel = AIRiskLevel.Low,
            ConfidenceScore = 0.88m,
            ConfidenceLevel = AIConfidenceLevel.High,
            ApprovalRequired = true,
            ReliabilityStatus = status == AIRecommendationStatus.Approved ? "ActionableWithHumanApproval" : "NeedsMoreEvidence",
            RequiresMoreEvidence = status != AIRecommendationStatus.Approved,
            BlocksActionableRecommendation = status != AIRecommendationStatus.Approved,
            PracticalAdviceAvailable = status == AIRecommendationStatus.Approved,
            FeedbackAllowed = status == AIRecommendationStatus.Approved,
            Status = status,
            EvidenceJson = evidenceJson,
            StructuredActionsJson = "[]",
            RecommendationCreatedAtUtc = DateTime.UtcNow
        };
        db.Products.Add(product);
        db.Runs.Add(run);
        db.AIRecommendations.Add(rec);
        return rec;
    }
}
