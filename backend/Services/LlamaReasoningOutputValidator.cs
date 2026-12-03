using System.Text.Json;

namespace Bakery.Api.Services;

public sealed record LlamaReasoningValidationContext(
    bool CohortRecommendationAllowed,
    int UnderweightBoxCount,
    int P3OutOfSpecCount,
    string? CandidateStatus,
    string? CandidateParameterCode,
    decimal? CandidateProposedAdjustment,
    int CandidateHistoricalSampleSize,
    string? CandidateBlockedReason);

/// <summary>
/// Validates only the Llama reasoning schema. Recommendation-output validation remains separate.
/// </summary>
public static class LlamaReasoningOutputValidator
{
    public const string ValidatorVersion = "llama-reasoning-output-validator.v2";

    private static readonly string[] RequiredFields =
    {
        "schemaVersion", "advisoryOnly", "machineControlAllowed", "actionType",
        "dominantIssue", "rootCauseHypotheses", "recommendedAction", "numericAdjustments",
        "expectedImpact", "confidence", "successProbability", "riskIfApplied", "riskIfNotApplied",
        "verificationPlan", "requiredHumanApproval", "operatorSummary", "engineerAuditSummary"
    };

    public static IReadOnlyList<string> Validate(string normalizedJson, LlamaReasoningValidationContext context)
    {
        using var doc = JsonDocument.Parse(normalizedJson);
        var root = doc.RootElement;
        var violations = new List<string>();

        foreach (var key in RequiredFields)
        {
            if (!root.TryGetProperty(key, out _)) violations.Add($"Missing required Llama output field: {key}.");
        }

        if (!GetBool(root, "requiredHumanApproval")) violations.Add("Llama output must require human approval.");
        if (!GetBool(root, "advisoryOnly")) violations.Add("Llama output must set advisoryOnly=true.");
        if (root.TryGetProperty("machineControlAllowed", out var mca) && mca.ValueKind != JsonValueKind.False)
            violations.Add("Llama output must set machineControlAllowed=false.");
        if (!string.Equals(GetString(root, "schemaVersion"), "llama-reasoning-output.v1", StringComparison.OrdinalIgnoreCase))
            violations.Add("schemaVersion must be llama-reasoning-output.v1.");
        if (!string.Equals(GetString(root, "actionType"), "advisory_only", StringComparison.OrdinalIgnoreCase))
            violations.Add("actionType must be advisory_only.");

        violations.AddRange(AiMachineControlPolicyValidator.ValidateJson(root));

        if (!context.CohortRecommendationAllowed && HasNumericAdjustments(root))
            violations.Add("Llama proposed numeric adjustments although the cohort blocks recommendation.");
        if (string.Equals(context.CandidateStatus, "Blocked", StringComparison.OrdinalIgnoreCase) && HasNumericAdjustments(root))
            violations.Add("Llama proposed numeric adjustments although the deterministic candidate is blocked.");
        if (context.UnderweightBoxCount > 0 && MentionsPackagingTargetReduction(root))
            violations.Add("Llama ignored underweight risk and proposed packaging target reduction.");
        if (context.P3OutOfSpecCount > 0 && MentionsPackagingTargetReduction(root))
            violations.Add("Llama ignored P3 dimensional noncompliance and proposed packaging target reduction.");

        violations.AddRange(ValidateNumericAdjustments(root, context));
        return violations.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static IEnumerable<string> ValidateNumericAdjustments(JsonElement root, LlamaReasoningValidationContext context)
    {
        if (!root.TryGetProperty("numericAdjustments", out var adjustments) || adjustments.ValueKind != JsonValueKind.Array) yield break;
        foreach (var item in adjustments.EnumerateArray())
        {
            if (string.IsNullOrWhiteSpace(context.CandidateParameterCode))
            {
                yield return "Llama proposed a numeric adjustment without a deterministic candidate.";
                continue;
            }

            var parameter = GetString(item, "parameterCode") ?? string.Empty;
            var proposed = GetDecimal(item, "proposedAdjustment");
            if (!string.Equals(parameter, context.CandidateParameterCode, StringComparison.OrdinalIgnoreCase))
                yield return $"Llama proposed parameter {parameter}, which is not the deterministic candidate parameter {context.CandidateParameterCode}.";
            if (!proposed.HasValue || !context.CandidateProposedAdjustment.HasValue)
                yield return "Llama numeric adjustment is missing deterministic proposed adjustment evidence.";
            else if (Math.Abs(proposed.Value - context.CandidateProposedAdjustment.Value) > 0.01m)
                yield return "Llama changed the deterministic proposed adjustment value.";
            if (context.CandidateHistoricalSampleSize < 30)
                yield return "Llama proposed a numeric adjustment without enough comparable historical evidence.";
            if (context.CandidateBlockedReason is not null)
                yield return "Llama proposed a numeric adjustment for a blocked deterministic candidate.";
        }
    }

    private static bool HasNumericAdjustments(JsonElement root) =>
        root.TryGetProperty("numericAdjustments", out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() > 0;

    private static bool MentionsPackagingTargetReduction(JsonElement root)
    {
        var action = (GetString(root, "recommendedAction") ?? string.Empty).ToLowerInvariant();
        if (action.Contains("packaging") && (action.Contains("reduce") || action.Contains("lower") || action.Contains("target"))) return true;
        if (root.TryGetProperty("numericAdjustments", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                var parameter = (GetString(item, "parameterCode") ?? string.Empty).ToUpperInvariant();
                var proposed = GetDecimal(item, "proposedAdjustment");
                if (parameter.Contains("PACK", StringComparison.Ordinal) && proposed.HasValue && proposed.Value < 0m) return true;
            }
        }
        return false;
    }

    private static string? GetString(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;

    private static bool GetBool(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.True;

    private static decimal? GetDecimal(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var prop)) return null;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var d)) return d;
        if (prop.ValueKind == JsonValueKind.String && decimal.TryParse(prop.GetString(), out var parsed)) return parsed;
        return null;
    }
}
