using System.Text.Json;

namespace Bakery.Api.Services;

public class LlmRecommendationSafetyService
{
    public sealed record ValidationResult(bool Passed, string Status, string[] Violations);

    public ValidationResult ValidateRawJson(string rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
            return new ValidationResult(false, "empty_llm_response", Array.Empty<string>());

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            var violations = new List<string>();

            if (!root.TryGetProperty("schemaVersion", out var schemaVersion) || schemaVersion.GetString() != "ai-recommendation-output.v1")
                violations.Add("schemaVersion must be ai-recommendation-output.v1");
            if (!root.TryGetProperty("humanApprovalRequired", out var humanApprovalRequired) || humanApprovalRequired.ValueKind != JsonValueKind.True)
                violations.Add("humanApprovalRequired must be true");
            if (!root.TryGetProperty("machineControlAllowed", out var machineControlAllowed) || machineControlAllowed.ValueKind != JsonValueKind.False)
                violations.Add("machineControlAllowed must be false");
            if (!root.TryGetProperty("evidenceReferences", out var evidenceReferences) || evidenceReferences.ValueKind != JsonValueKind.Array || evidenceReferences.GetArrayLength() < 1)
                violations.Add("at least one evidence reference is required");

            violations.AddRange(AiMachineControlPolicyValidator.ValidateRawText(root.ToString()));

            return violations.Count == 0
                ? new ValidationResult(true, "passed", Array.Empty<string>())
                : new ValidationResult(false, "failed_llm_safety_validation", violations.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        }
        catch (JsonException ex)
        {
            return new ValidationResult(false, "invalid_json", new[] { ex.Message });
        }
    }
}
