using Bakery.Api.Models;

namespace Bakery.Api.Services;

public sealed record AIEvidenceSourceCount(
    string Source,
    int Count,
    bool PrimaryEvidenceEligible,
    string Description);

public sealed record AIEvidenceGovernanceResult(
    string GovernanceVersion,
    decimal EvidenceQualityScore,
    decimal PoisoningRiskScore,
    int TotalEvidenceItems,
    int ApprovedEvidenceCount,
    int ReviewEvidenceCount,
    int LlmDerivedEvidenceCount,
    bool ReviewEvidenceIncluded,
    bool PrimaryEvidenceEligible,
    IReadOnlyList<AIEvidenceSourceCount> SourceBreakdown,
    IReadOnlyList<string> Warnings);

public static class AIEvidenceGovernanceService
{
    public const string GovernanceVersion = "ai-evidence-governance.v1";
    public const string SourceSensor = "Sensor";
    public const string SourceDeterministicModel = "DeterministicModel";
    public const string SourceHumanApproved = "HumanApproved";
    public const string SourceReview = "Review";
    public const string SourceLlmGenerated = "LlmGenerated";
    public const string SourceImportedManual = "ImportedManual";

    private static readonly HashSet<string> ApprovedLlmEvidenceSources = new(StringComparer.OrdinalIgnoreCase)
    {
        "HumanApprovedLlmSummary",
        "HumanApproved",
        "Deterministic",
        "DeterministicFallback"
    };

    public static bool IsLlmDerivedSource(string? source)
    {
        if (string.IsNullOrWhiteSpace(source)) return false;
        return source.Contains("Llama", StringComparison.OrdinalIgnoreCase)
            || source.Contains("Llm", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsApprovedForPrimaryEvidence(AINumericRecommendationCandidate candidate)
    {
        if (candidate.LlmGeneratedTextApprovedForEvidence) return true;
        if (!IsLlmDerivedSource(candidate.OperatorSummarySource) && !IsLlmDerivedSource(candidate.EngineerAuditSummarySource)) return true;
        return ApprovedLlmEvidenceSources.Contains(candidate.OperatorSummarySource)
            && ApprovedLlmEvidenceSources.Contains(candidate.EngineerAuditSummarySource);
    }

    public static string SourceForCandidateSummary(AINumericRecommendationCandidate candidate)
    {
        if (candidate.LlmGeneratedTextApprovedForEvidence) return SourceHumanApproved;
        if (IsLlmDerivedSource(candidate.OperatorSummarySource) || IsLlmDerivedSource(candidate.EngineerAuditSummarySource)) return SourceLlmGenerated;
        return SourceDeterministicModel;
    }

    public static AIEvidenceGovernanceResult Assess(
        int sensorEvidenceCount,
        int deterministicEvidenceCount,
        int approvedHistoricalCount,
        int reviewHistoricalCount,
        int llmDerivedEvidenceCount,
        bool reviewEvidenceIncluded,
        int missingEvidenceCount,
        int outlierWarningCount = 0)
    {
        sensorEvidenceCount = Math.Max(0, sensorEvidenceCount);
        deterministicEvidenceCount = Math.Max(0, deterministicEvidenceCount);
        approvedHistoricalCount = Math.Max(0, approvedHistoricalCount);
        reviewHistoricalCount = Math.Max(0, reviewHistoricalCount);
        llmDerivedEvidenceCount = Math.Max(0, llmDerivedEvidenceCount);
        missingEvidenceCount = Math.Max(0, missingEvidenceCount);
        outlierWarningCount = Math.Max(0, outlierWarningCount);

        var total = sensorEvidenceCount + deterministicEvidenceCount + approvedHistoricalCount + reviewHistoricalCount + llmDerivedEvidenceCount;
        var warnings = new List<string>();
        var quality = 100m;
        var poisoningRisk = 0m;

        if (total == 0)
        {
            quality = 0m;
            warnings.Add("No evidence items are available; LLM reasoning must fall back to deterministic safe output or be skipped.");
        }

        if (reviewEvidenceIncluded && reviewHistoricalCount > 0)
        {
            var penalty = Math.Min(25m, reviewHistoricalCount * 2m);
            quality -= penalty;
            warnings.Add($"{reviewHistoricalCount} Review-status historical cohort(s) were included. Numeric confidence is downgraded until Approved evidence is available.");
        }

        if (missingEvidenceCount > 0)
        {
            var penalty = Math.Min(30m, missingEvidenceCount * 4m);
            quality -= penalty;
            warnings.Add($"{missingEvidenceCount} missing evidence warning(s) are present in the reasoning packet.");
        }

        if (llmDerivedEvidenceCount > 0)
        {
            poisoningRisk += Math.Min(60m, llmDerivedEvidenceCount * 10m);
            quality -= Math.Min(30m, llmDerivedEvidenceCount * 6m);
            warnings.Add($"{llmDerivedEvidenceCount} LLM-derived historical evidence item(s) were detected. They are excluded from primary numeric evidence unless human-approved.");
        }

        if (outlierWarningCount > 0)
        {
            quality -= Math.Min(15m, outlierWarningCount * 3m);
            poisoningRisk += Math.Min(25m, outlierWarningCount * 5m);
            warnings.Add($"{outlierWarningCount} evidence outlier warning(s) were detected; review the audit trace before using the recommendation.");
        }

        var llmShare = total == 0 ? 0m : (decimal)llmDerivedEvidenceCount / total;
        if (llmShare > 0.25m)
        {
            poisoningRisk += 25m;
            warnings.Add("More than 25% of available evidence is LLM-derived; primary evidence quality is not market-grade until human-approved evidence replaces it.");
        }

        quality = Clamp(quality, 0m, 100m);
        poisoningRisk = Clamp(poisoningRisk, 0m, 100m);
        var primaryEligible = total > 0 && quality >= 70m && poisoningRisk < 40m && llmDerivedEvidenceCount == 0
            && !(reviewEvidenceIncluded && reviewHistoricalCount > 0);

        var breakdown = new List<AIEvidenceSourceCount>
        {
            new(SourceSensor, sensorEvidenceCount, true, "Direct sensor/line/acquisition evidence."),
            new(SourceDeterministicModel, deterministicEvidenceCount, true, "Backend-calculated feature vectors, sensitivity models, simulations and safety gates."),
            new(SourceHumanApproved, approvedHistoricalCount, true, "Approved historical cohort evidence."),
            new(SourceReview, reviewHistoricalCount, false, "Review-status evidence; allowed only with explicit confidence downgrade."),
            new(SourceLlmGenerated, llmDerivedEvidenceCount, false, "LLM-generated narrative; never primary numeric evidence unless approved."),
            new(SourceImportedManual, 0, false, "Manual/imported evidence must be tagged by source before it can become primary evidence.")
        };

        return new AIEvidenceGovernanceResult(
            GovernanceVersion,
            quality,
            poisoningRisk,
            total,
            approvedHistoricalCount,
            reviewHistoricalCount,
            llmDerivedEvidenceCount,
            reviewEvidenceIncluded,
            primaryEligible,
            breakdown,
            warnings);
    }

    public static void ApplyToCandidate(AINumericRecommendationCandidate candidate, AIEvidenceGovernanceResult result)
    {
        candidate.EvidenceGovernanceStatus = result.PrimaryEvidenceEligible ? "PrimaryEvidenceEligible" : "GovernanceReviewRequired";
        candidate.EvidenceQualityScore = result.EvidenceQualityScore;
        candidate.PoisoningRiskScore = result.PoisoningRiskScore;
        candidate.LlmDerivedEvidenceCount = result.LlmDerivedEvidenceCount;
        candidate.EvidenceGovernanceWarning = result.Warnings.Count == 0 ? null : TruncateForGovernance(string.Join(" ", result.Warnings), 500);
    }

    private static decimal Clamp(decimal value, decimal min, decimal max) => Math.Min(max, Math.Max(min, value));

    private static string TruncateForGovernance(string value, int maxLength)
    {
        if (value.Length <= maxLength) return value;
        return value[..Math.Max(0, maxLength - 24)] + "...[truncated]";
    }
}
