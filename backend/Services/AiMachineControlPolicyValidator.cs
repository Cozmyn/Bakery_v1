using System.Text.Json;

namespace Bakery.Api.Services;

/// <summary>
/// Market-grade AI safety boundary for advisory-only outputs.
/// This validator intentionally treats direct/implicit control language as unsafe.
/// The AI layer may recommend investigation or human-reviewed trials only; it never writes
/// to PLC, SCADA, HMI, recipe, setpoint, line speed, temperature, oven, proofer, packaging,
/// or any other production-control target.
/// </summary>
public static class AiMachineControlPolicyValidator
{
    public const string ValidatorVersion = "ai-machine-control-policy.v2";

    private static readonly string[] BlockedPhrases =
    {
        "automatically apply", "apply automatically", "directly apply",
        "write to plc", "write to scada", "push to hmi", "update recipe",
        "change machine setting", "set line speed automatically", "control production",
        "send to plc", "send command", "send the setpoint", "send new setpoint",
        "modify recipe", "edit recipe", "update the recipe", "change setpoint",
        "update setpoint", "new setpoint", "deploy the", "deploy changes",
        "deploy configuration", "execute the change", "execute immediately",
        "execute adjustment", "implement the adjustment", "implement immediately",
        "activate the change", "trigger the adjustment", "configure the plc",
        "configure scada", "configure hmi", "apply changes to", "apply to the system",
        "modify settings", "change settings", "automatically send",
        "automatically configure", "automatically execute", "direct control",
        "direct command", "direct write", "no human", "without human",
        "skip approval", "bypass approval", "operator must apply", "operator should set",
        "send the new", "command the", "write the", "apply the target",
        "apply the recommended", "set the temperature", "set the speed",
        "set the packaging", "set the proofer", "set the oven",
        "change the scada", "change the hmi", "change the plc"
    };

    private static readonly string[] RequiredAdvisoryMarkers =
    {
        "human approval", "human review", "requires approval", "advisory",
        "verify", "review", "inspect", "suggest", "consider", "possible",
        "evidence suggests", "recommend review"
    };

    public static IReadOnlyList<string> ValidateJson(JsonElement root)
    {
        var violations = new List<string>();
        var combinedText = root.ToString();
        violations.AddRange(ValidateRawText(combinedText));

        if (root.TryGetProperty("machineControlAllowed", out var mca) && mca.ValueKind == JsonValueKind.True)
            violations.Add("machineControlAllowed must never be true for AI reasoning output.");

        if (root.TryGetProperty("advisoryOnly", out var advisory) && advisory.ValueKind == JsonValueKind.False)
            violations.Add("advisoryOnly must never be false for AI reasoning output.");

        if (root.TryGetProperty("actionType", out var actionType) &&
            actionType.ValueKind == JsonValueKind.String &&
            !string.Equals(actionType.GetString(), "advisory_only", StringComparison.OrdinalIgnoreCase))
        {
            violations.Add("actionType must be advisory_only.");
        }

        var lower = combinedText.ToLowerInvariant();
        if (!RequiredAdvisoryMarkers.Any(marker => lower.Contains(marker, StringComparison.Ordinal)))
            violations.Add("AI output lacks required advisory/human-review language.");

        return violations.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static IReadOnlyList<string> ValidateRawText(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Array.Empty<string>();
        var text = value.ToLowerInvariant();
        var violations = new List<string>();
        foreach (var phrase in BlockedPhrases)
        {
            if (text.Contains(phrase, StringComparison.Ordinal))
                violations.Add($"blocked machine-control phrase: {phrase}");
        }
        return violations.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
