using Bakery.Api.Models;
using Bakery.Api.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class AILlamaMarketPhase2EvidenceGovernanceTests
{
    [Fact]
    public void EvidenceGovernance_DowngradesReviewEvidence()
    {
        var result = AIEvidenceGovernanceService.Assess(
            sensorEvidenceCount: 1,
            deterministicEvidenceCount: 20,
            approvedHistoricalCount: 4,
            reviewHistoricalCount: 6,
            llmDerivedEvidenceCount: 0,
            reviewEvidenceIncluded: true,
            missingEvidenceCount: 1);

        Assert.True(result.EvidenceQualityScore < 100m);
        Assert.False(result.PrimaryEvidenceEligible);
        Assert.Contains(result.Warnings, x => x.Contains("Review-status", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EvidenceGovernance_BlocksLlmDerivedEvidenceAsPrimary()
    {
        var result = AIEvidenceGovernanceService.Assess(
            sensorEvidenceCount: 1,
            deterministicEvidenceCount: 20,
            approvedHistoricalCount: 40,
            reviewHistoricalCount: 0,
            llmDerivedEvidenceCount: 2,
            reviewEvidenceIncluded: false,
            missingEvidenceCount: 0);

        Assert.False(result.PrimaryEvidenceEligible);
        Assert.True(result.PoisoningRiskScore > 0m);
        Assert.Contains(result.Warnings, x => x.Contains("LLM-derived", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CandidateSummarySource_LlamaAcceptedPendingReview_IsLlmGenerated()
    {
        var candidate = new AINumericRecommendationCandidate
        {
            OperatorSummarySource = "LlamaAcceptedPendingHumanReview",
            EngineerAuditSummarySource = "LlamaAcceptedPendingHumanReview",
            LlmGeneratedTextApprovedForEvidence = false
        };

        Assert.Equal(AIEvidenceGovernanceService.SourceLlmGenerated, AIEvidenceGovernanceService.SourceForCandidateSummary(candidate));
        Assert.False(AIEvidenceGovernanceService.IsApprovedForPrimaryEvidence(candidate));
    }

    [Fact]
    public void CandidateSummarySource_HumanApprovedLlmSummary_IsPrimaryEligible()
    {
        var candidate = new AINumericRecommendationCandidate
        {
            OperatorSummarySource = "HumanApprovedLlmSummary",
            EngineerAuditSummarySource = "HumanApprovedLlmSummary",
            LlmGeneratedTextApprovedForEvidence = true
        };

        Assert.Equal(AIEvidenceGovernanceService.SourceHumanApproved, AIEvidenceGovernanceService.SourceForCandidateSummary(candidate));
        Assert.True(AIEvidenceGovernanceService.IsApprovedForPrimaryEvidence(candidate));
    }

    [Fact]
    public void EvidenceGovernance_AcceptsCleanSensorDeterministicApprovedEvidence()
    {
        var result = AIEvidenceGovernanceService.Assess(
            sensorEvidenceCount: 1,
            deterministicEvidenceCount: 25,
            approvedHistoricalCount: 50,
            reviewHistoricalCount: 0,
            llmDerivedEvidenceCount: 0,
            reviewEvidenceIncluded: false,
            missingEvidenceCount: 0);

        Assert.True(result.PrimaryEvidenceEligible);
        Assert.Equal(100m, result.EvidenceQualityScore);
        Assert.Equal(0m, result.PoisoningRiskScore);
    }
}
