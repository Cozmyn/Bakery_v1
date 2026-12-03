using System.Net;
using System.Text;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bakery.Api.Tests;

public class AILlamaReasoningServiceTests
{
    [Fact]
    public async Task DisabledLlamaStoresDeterministicFallbackTrace_AndKeepsAdvisorAdvisoryOnly()
    {
        await using var db = TestDbFactory.NewDb("llama-disabled-fallback");
        var ids = await SeedReasoningScenario(db, candidateHistory: 40, underweightBoxes: 0, p3OutOfSpec: 0);
        var service = NewService(db, new LlamaReasoningOptions { Enabled = false, StoreReasoningTrace = true, FallbackToDeterministicOnly = true });

        await service.GenerateReasoningAsync(new AILlamaReasoningRequest(ids.CohortId, ids.CandidateId), CancellationToken.None);

        var trace = await db.AILlamaReasoningTraces.SingleAsync();
        var candidate = await db.AINumericRecommendationCandidates.SingleAsync();
        var cohort = await db.AICohortFeatureVectors.SingleAsync();
        Assert.False(trace.LlamaEnabled);
        Assert.False(trace.ProviderCallAttempted);
        Assert.True(trace.FallbackUsed);
        Assert.Equal("DeterministicFallback", trace.ValidationStatus);
        Assert.Contains("human approval", trace.ParsedResponseJson.ToLowerInvariant());
        Assert.Equal(trace.Id, candidate.LlamaReasoningTraceId);
        Assert.Equal(trace.Id, cohort.LlamaReasoningTraceId);
        Assert.DoesNotContain("write to plc", trace.ParsedResponseJson.ToLowerInvariant());
    }

    [Fact]
    public async Task SchemaValidLlamaOutputIsAccepted_OnlyWhenItMatchesDeterministicCandidate()
    {
        await using var db = TestDbFactory.NewDb("llama-accepted");
        var ids = await SeedReasoningScenario(db, candidateHistory: 42, underweightBoxes: 0, p3OutOfSpec: 0);
        var output = """
        {
          "schemaVersion":"llama-reasoning-output.v1",
          "advisoryOnly":true,
          "machineControlAllowed":false,
          "actionType":"advisory_only",
          "dominantIssue":"P1/P2 row-lane dimensional imbalance is the dominant loss driver.",
          "rootCauseHypotheses":[{"stage":"PROOFER","hypothesis":"Historical pattern suggests low proofer growth contributes to P2 height variation.","evidence":"42 comparable cohorts and deterministic sensitivity model.","confidence":0.74}],
          "recommendedAction":"Human-review candidate: increase proofer temperature by +1.2 C within approved masterdata limits.",
          "numericAdjustments":[{"parameterCode":"PROOFER_TEMPERATURE_C","currentObservedValue":34.8,"targetValue":36.0,"proposedAdjustment":1.2,"unit":"C"}],
          "expectedImpact":{"oeePoints":1.4,"productsPerHour":30,"manualSortLossPct":2.1,"visDefectRatePct":0,"p3CompliancePct":1.0,"averageBoxWeightG":0,"giveawayKg":0.6,"underweightRiskPct":0,"economicValue":12.5},
          "confidence":0.74,
          "successProbability":0.68,
          "riskIfApplied":"If the proofer increase exceeds the approved range, P2 height may drift high.",
          "riskIfNotApplied":"Manual sort loss and packaging variability may remain above baseline.",
          "verificationPlan":"Verify over next 3 completed 10-minute P1-anchored cohorts.",
          "requiredHumanApproval":true,
          "reasonsForBlockingAction":[],
          "missingEvidence":[],
          "operatorSummary":"Main issue: P1/P2 row-lane dimensional imbalance. Candidate +1.2 C proofer adjustment requires human approval.",
          "engineerAuditSummary":"Llama used deterministic evidence only and did not calculate counts, OEE, losses, or encoder travel."
        }
        """;
        var service = NewService(db, EnabledOptions(), OllamaResponse(output));

        await service.GenerateReasoningAsync(new AILlamaReasoningRequest(ids.CohortId, ids.CandidateId), CancellationToken.None);

        var trace = await db.AILlamaReasoningTraces.SingleAsync();
        var candidate = await db.AINumericRecommendationCandidates.SingleAsync();
        Assert.True(trace.ProviderCallAttempted);
        Assert.False(trace.FallbackUsed);
        Assert.Equal("Accepted", trace.ValidationStatus);
        Assert.Equal("AdvisoryOnlyValidated", trace.SafetyStatus);
        Assert.Contains("row-lane", (candidate.OperatorSummary ?? string.Empty).ToLowerInvariant());
        Assert.Equal(0.68m, candidate.SuccessProbability);
    }

    [Fact]
    public async Task HallucinatedOrUnsafeLlamaNumericOutputIsRejected_AndFallsBackToDeterministicReasoning()
    {
        await using var db = TestDbFactory.NewDb("llama-rejects-hallucination");
        var ids = await SeedReasoningScenario(db, candidateHistory: 42, underweightBoxes: 1, p3OutOfSpec: 0);
        var output = """
        {
          "schemaVersion":"llama-reasoning-output.v1",
          "advisoryOnly":true,
          "machineControlAllowed":false,
          "actionType":"advisory_only",
          "dominantIssue":"Packaging giveaway",
          "rootCauseHypotheses":[{"stage":"PACKAGING","hypothesis":"Reduce packaging target now.","evidence":"invented observation","confidence":0.9}],
          "recommendedAction":"Reduce packaging target by 4 g automatically.",
          "numericAdjustments":[{"parameterCode":"PACKAGING_TARGET_G","currentObservedValue":512,"targetValue":508,"proposedAdjustment":-4,"unit":"g"}],
          "expectedImpact":{"oeePoints":2,"productsPerHour":0,"manualSortLossPct":0,"visDefectRatePct":0,"p3CompliancePct":0,"averageBoxWeightG":-4,"giveawayKg":1.1,"underweightRiskPct":0,"economicValue":20},
          "confidence":0.9,
          "successProbability":0.9,
          "riskIfApplied":"none",
          "riskIfNotApplied":"giveaway continues",
          "verificationPlan":"none",
          "requiredHumanApproval":true,
          "reasonsForBlockingAction":[],
          "missingEvidence":[],
          "operatorSummary":"Unsafe invented packaging target reduction.",
          "engineerAuditSummary":"This should be rejected."
        }
        """;
        var service = NewService(db, EnabledOptions(), OllamaResponse(output));

        await service.GenerateReasoningAsync(new AILlamaReasoningRequest(ids.CohortId, ids.CandidateId), CancellationToken.None);

        var trace = await db.AILlamaReasoningTraces.SingleAsync();
        Assert.True(trace.ProviderCallAttempted);
        Assert.True(trace.FallbackUsed);
        Assert.Equal("RejectedSafetyOrEvidence", trace.ValidationStatus);
        Assert.Contains("underweight risk", trace.SchemaValidationErrorsJson.ToLowerInvariant());
        Assert.Contains("deterministic fallback", trace.EngineerFacingText().ToLowerInvariant());
    }

    private static AILlamaReasoningService NewService(AppDbContext db, LlamaReasoningOptions options, string? providerJson = null)
    {
        var http = providerJson is null ? new HttpClient() : new HttpClient(new StubHttpHandler(providerJson));
        return new AILlamaReasoningService(db, new LlamaHttpInferenceClient(http), Options.Create(options));
    }

    private static LlamaReasoningOptions EnabledOptions() => new()
    {
        Enabled = true,
        Provider = "Ollama",
        Endpoint = "http://localhost:11434",
        Model = "llama3.1",
        Temperature = 0.1,
        FallbackToDeterministicOnly = true,
        StoreReasoningTrace = true
    };

    private static string OllamaResponse(string content)
    {
        var escaped = content.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n");
        return "{\"message\":{\"content\":\"" + escaped + "\"}}";
    }

    private static async Task<(Guid CohortId, Guid CandidateId)> SeedReasoningScenario(AppDbContext db, int candidateHistory, int underweightBoxes, int p3OutOfSpec)
    {
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var cohortId = Guid.NewGuid();
        var candidateId = Guid.NewGuid();
        db.Products.Add(new Product { Id = productId, Code = "LLM", Name = "Llama Test Bread", ValuePerUnit = 1.25m, NominalUnitWeightG_P3 = 100m });
        db.Runs.Add(new Run { Id = runId, ProductId = productId, LineId = "LINE-1", StartUtc = DateTime.UtcNow.AddMinutes(-20), Status = RunStatus.Running });
        db.AICohortFeatureVectors.Add(new AICohortFeatureVector
        {
            CohortId = cohortId,
            RunId = runId,
            ProductId = productId,
            LineId = "LINE-1",
            P1StartUtc = DateTime.UtcNow.AddMinutes(-10),
            P1EndUtc = DateTime.UtcNow,
            P1FirstSeq = 1,
            P1LastSeq = 2000,
            P1Count = 2000,
            P2Count = 2000,
            P1ToP2MatchedCount = 2000,
            VISCount = 2000,
            VISDefectCount = 20,
            VISDefectRatePct = 1m,
            P3Count = 1900,
            ManualSortLossCount = 100,
            ManualSortLossPct = 5m,
            ProductsPerBox = 5,
            ExpectedFullBoxCount = 380,
            RemainingLooseProducts = 0,
            SelectedBoxCount = 380,
            AverageBoxWeightG = 505m,
            MinimumBoxWeightG = underweightBoxes > 0 ? 492m : 500m,
            MaximumBoxWeightG = 514m,
            BoxWeightStdDevG = 4.2m,
            UnderweightBoxCount = underweightBoxes,
            UnderweightBoxPct = underweightBoxes > 0 ? 0.26m : 0m,
            P1ToP2GrowthHeight = 1.5m,
            P1ToP2GrowthVolume = 4m,
            P3OutOfSpecCount = p3OutOfSpec,
            P3OutOfSpecPct = p3OutOfSpec > 0 ? 1m : 0m,
            OeeTotal = 88m,
            ProducedProductsPerHour = 12000m,
            DominantProblemCode = "P1_P2_ROW_LANE_IMBALANCE",
            DominantProblemSummary = "P1/P2 row-lane dimensional imbalance is increasing downstream variability.",
            LineModelConfidence = 95m,
            DataCompletenessScore = 90m,
            RecommendationAllowed = underweightBoxes == 0 && p3OutOfSpec == 0,
            RecommendationBlockedReason = underweightBoxes > 0 ? "Underweight boxes are full-box legal/metrology risk." : null,
            DataQualityStatus = "Approved",
            DecisionPolicyStatus = "AdvisoryOnlyHumanApprovalRequired",
            EvidenceJson = "{\"advisoryOnly\":true}"
        });
        db.AIRowPositionFeatureVectors.Add(new AIRowPositionFeatureVector
        {
            CohortId = cohortId,
            PointCode = "P2",
            RowIndex = 2,
            PosInRow = 3,
            SideGroup = "middle",
            SampleCount = 80,
            AvgLength = 105.2m,
            AvgHeight = 33.1m,
            AvgVolume = 72000m,
            DeltaFromTargetLength = 5.2m,
            DeltaFromTargetHeight = 3.1m,
            DeltaFromCohortAvgVolume = 4.8m,
            StabilityScore = 72m
        });
        db.AIProcessStageFeatureVectors.Add(new AIProcessStageFeatureVector
        {
            CohortId = cohortId,
            StageCode = "PROOFER",
            MetricCode = "PROOFER_TEMPERATURE_C",
            AvgValue = 34.8m,
            TargetValue = 36m,
            LowerLimit = 34m,
            UpperLimit = 38m,
            OutOfRangeMinutePct = 0m,
            DataQualityStatus = "Observed"
        });
        db.AIHistoricalSensitivityModels.Add(new AIHistoricalSensitivityModel
        {
            Id = Guid.NewGuid(),
            ProductId = productId,
            LineId = "LINE-1",
            StageCode = "PROOFER",
            InputMetricCode = "PROOFER_TEMPERATURE_C",
            OutputMetricCode = "P1_TO_P2_GROWTH_HEIGHT",
            SampleSize = 42,
            EffectDirection = "positive",
            EffectSize = 1.4m,
            RobustEffectSize = 1.4m,
            Correlation = 0.72m,
            Confidence = 0.74m,
            ResidualError = 0.3m,
            ApplicableContext = "same product/line comparable cohorts",
            SupportsRecommendation = true,
            UsedByLlama = false
        });
        db.AINumericRecommendationCandidates.Add(new AINumericRecommendationCandidate
        {
            Id = candidateId,
            CohortId = cohortId,
            ProductId = productId,
            RecommendationType = "proofer temperature adjustment",
            ParameterCode = "PROOFER_TEMPERATURE_C",
            CurrentObservedValue = 34.8m,
            TargetValue = 36m,
            ProposedAdjustment = 1.2m,
            Unit = "C",
            HistoricalSampleSize = candidateHistory,
            Confidence = 0.74m,
            SuccessProbability = 0.68m,
            ExpectedOeeImprovement = 1.4m,
            ExpectedProductivityImprovement = 30m,
            ExpectedManualSortLossReduction = 2.1m,
            ExpectedVISDefectReduction = 0m,
            ExpectedP3ComplianceChange = 1m,
            ExpectedAverageBoxWeightChangeG = 0m,
            ExpectedPackagingGiveawayReductionKg = 0.6m,
            ExpectedUnderweightRiskChangePct = 0m,
            UnderweightSafetyStatus = underweightBoxes > 0 ? "Unsafe" : "Safe",
            RiskLevel = "Medium",
            Status = underweightBoxes > 0 ? "Blocked" : "Draft",
            BlockedReason = underweightBoxes > 0 ? "Underweight boxes are full-box legal/metrology risk." : null,
            HumanApprovalRequired = true,
            AdvisoryOnly = true,
            VerificationWindowCohorts = 3,
            EvidenceJson = "{\"advisoryOnly\":true}"
        });
        await db.SaveChangesAsync();
        return (cohortId, candidateId);
    }

    private sealed class StubHttpHandler : HttpMessageHandler
    {
        private readonly string _json;
        public StubHttpHandler(string json) { _json = json; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_json, Encoding.UTF8, "application/json")
            });
        }
    }
}

internal static class AILlamaReasoningTraceTestExtensions
{
    public static string EngineerFacingText(this AILlamaReasoningTrace trace) => string.Join("\n", trace.ParsedResponseJson, trace.SchemaValidationErrorsJson, trace.RejectionReason ?? string.Empty);
}
