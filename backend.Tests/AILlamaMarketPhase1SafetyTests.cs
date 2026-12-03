using System.Net;
using System.Text;
using System.Globalization;
using Bakery.Api.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class AILlamaMarketPhase1SafetyTests
{
    [Fact]
    public void MachineControlPolicy_RejectsParaphrasedSetpointCommand()
    {
        var violations = AiMachineControlPolicyValidator.ValidateRawText("Send the new setpoint to the proofer controller after this recommendation.");
        Assert.Contains(violations, v => v.Contains("send new setpoint", StringComparison.OrdinalIgnoreCase) || v.Contains("setpoint", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LlamaValidator_RequiresAdvisoryMachineControlFalseAndHumanApproval()
    {
        var output = ValidOutputJson().Replace("\"machineControlAllowed\":false", "\"machineControlAllowed\":true");
        var errors = LlamaReasoningOutputValidator.Validate(output, Context()).ToArray();
        Assert.Contains(errors, e => e.Contains("machineControlAllowed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LlamaValidator_RejectsWrongNumericParameter()
    {
        var output = ValidOutputJson(parameter: "PACKAGING_TARGET_WEIGHT_G", proposedAdjustment: -2.0m);
        var errors = LlamaReasoningOutputValidator.Validate(output, Context(candidateParameter: "PROOFER_TEMPERATURE_C", proposedAdjustment: 1.0m)).ToArray();
        Assert.Contains(errors, e => e.Contains("not the deterministic candidate parameter", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LlamaValidator_AcceptsCleanAdvisoryOutput()
    {
        var errors = LlamaReasoningOutputValidator.Validate(ValidOutputJson(), Context()).ToArray();
        Assert.Empty(errors);
    }

    [Fact]
    public async Task LlamaHttpClient_RejectsOversizedProviderResponseBeforeLoadingUnlimitedBody()
    {
        var handler = new StaticHandler(HttpStatusCode.OK, new string('X', 4096));
        var client = new LlamaHttpInferenceClient(new HttpClient(handler));
        var options = new LlamaReasoningOptions
        {
            Enabled = true,
            Provider = "custom",
            Endpoint = "http://llm.local/generate",
            MaxProviderResponseBytes = 128,
            TimeoutSeconds = 5
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.GenerateAsync(options, "system", "user", deterministicSeed: 123, CancellationToken.None));
    }

    private static LlamaReasoningValidationContext Context(
        string candidateParameter = "PROOFER_TEMPERATURE_C",
        decimal proposedAdjustment = 1.0m) =>
        new(
            CohortRecommendationAllowed: true,
            UnderweightBoxCount: 0,
            P3OutOfSpecCount: 0,
            CandidateStatus: "Draft",
            CandidateParameterCode: candidateParameter,
            CandidateProposedAdjustment: proposedAdjustment,
            CandidateHistoricalSampleSize: 50,
            CandidateBlockedReason: null);

    private static string ValidOutputJson(string parameter = "PROOFER_TEMPERATURE_C", decimal proposedAdjustment = 1.0m)
    {
        var adjustmentText = proposedAdjustment.ToString(CultureInfo.InvariantCulture);
        return $$"""
    {
      "schemaVersion":"llama-reasoning-output.v1",
      "advisoryOnly":true,
      "machineControlAllowed":false,
      "actionType":"advisory_only",
      "dominantIssue":"Proofer variation",
      "rootCauseHypotheses":[{"stage":"PROOFER","hypothesis":"Evidence suggests proofer review is needed","evidence":"deterministic cohort evidence","confidence":0.7}],
      "recommendedAction":"Advisory only: human review should verify the proofer evidence before any approved trial.",
      "numericAdjustments":[{"parameterCode":"{{parameter}}","currentObservedValue":35,"targetValue":36,"proposedAdjustment":{{adjustmentText}},"unit":"C"}],
      "expectedImpact":{"oeePoints":null,"productsPerHour":null,"manualSortLossPct":null,"visDefectRatePct":null,"p3CompliancePct":null,"averageBoxWeightG":null,"giveawayKg":null,"underweightRiskPct":null,"economicValue":null},
      "confidence":0.7,
      "successProbability":0.6,
      "riskIfApplied":"Requires human approval and verification.",
      "riskIfNotApplied":"Loss may continue.",
      "verificationPlan":"Human approval, verify over completed cohorts.",
      "requiredHumanApproval":true,
      "reasonsForBlockingAction":[],
      "missingEvidence":[],
      "operatorSummary":"Advisory only; review evidence with human approval.",
      "engineerAuditSummary":"Uses deterministic evidence only and requires human approval."
    }
    """;
    }

    private sealed class StaticHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;

        public StaticHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json")
            });
        }
    }
}
