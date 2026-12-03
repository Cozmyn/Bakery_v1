using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Step 9 controlled-pilot reporting for the AI Advisor.
///
/// This service does not make recommendations and it does not control equipment. It summarizes
/// human/expert review data, rejection reasons, and post-action KPI outcome records so production,
/// QA, maintenance, and engineering can calibrate thresholds before broad rollout.
/// </summary>
public class AIAdvisorPilotService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;

    public AIAdvisorPilotService(AppDbContext db, IConfiguration configuration)
    {
        _db = db;
        _configuration = configuration;
    }

    private sealed record PilotPolicy(
        Guid[] ProductIds,
        string[] LineIds,
        int ReviewWindowDays,
        int MinimumReviewedRecommendations,
        decimal MinimumDeviationPrecision,
        decimal MinimumRootCauseUsefulness,
        decimal MinimumAcceptanceRate,
        decimal MinimumOutcomeSuccessRate,
        string[] RequiredExpertRoles,
        bool CalibrationRequiredBeforeRollout,
        bool MachineControlIntegrationAllowed);

    private sealed record PilotFeedbackRow(
        Guid RecommendationId,
        bool? Accepted,
        bool? ActionImplemented,
        string? FeedbackType,
        string? RejectedReason,
        string? ResultAfterAction,
        string? ManagerOperatorComment,
        string? UserEmail,
        DateTime FeedbackAtUtc);

    private sealed record PilotRecommendationRow(
        Guid Id,
        Guid? DeviationEventId,
        AIRecommendationStatus Status,
        AIRiskLevel RiskLevel,
        AIConfidenceLevel ConfidenceLevel,
        decimal ConfidenceScore,
        string? RejectedReason,
        DateTime RecommendationCreatedAtUtc,
        DateTime? ApprovedAtUtc,
        DateTime? RejectedAtUtc,
        DateTime? ImplementedAtUtc);

    private sealed record PilotWorkflowRow(
        Guid RecommendationId,
        string TransitionType,
        string PreviousStatus,
        string NewStatus,
        string Actor,
        DateTime TransitionedAtUtc,
        string PolicyDecision,
        bool MachineControlAllowed);

    private sealed record PilotOutcomeRow(
        Guid RecommendationId,
        string MetricCode,
        decimal? MetricBefore,
        decimal? MetricAfter,
        decimal? Delta,
        int MeasuredWindowMinutes,
        bool? Successful,
        string? Comment,
        DateTime MeasuredAtUtc);

    public object GetPilotPolicySummary()
    {
        var policy = GetPolicy();
        return new
        {
            status = "Step 9 controlled production pilot policy",
            productScope = policy.ProductIds.Length == 0 ? "All products until explicit pilot product IDs are configured" : string.Join(", ", policy.ProductIds),
            lineScope = policy.LineIds.Length == 0 ? "All lines until explicit pilot line IDs are configured" : string.Join(", ", policy.LineIds),
            policy.ReviewWindowDays,
            policy.MinimumReviewedRecommendations,
            policy.MinimumDeviationPrecision,
            policy.MinimumRootCauseUsefulness,
            policy.MinimumAcceptanceRate,
            policy.MinimumOutcomeSuccessRate,
            policy.RequiredExpertRoles,
            policy.CalibrationRequiredBeforeRollout,
            policy.MachineControlIntegrationAllowed,
            decisionRule = "Do not broaden rollout until pilot review volume, deviation precision, root-cause usefulness, acceptance rate, outcome success rate, and expert-role coverage meet policy thresholds.",
            implementationBoundary = "Pilot implementation records are human-reported external/manual actions only; machine-control integration is not allowed."
        };
    }

    public async Task<object> GetSummaryAsync(CancellationToken ct)
    {
        var policy = GetPolicy();
        var createdSince = DateTime.UtcNow.AddDays(-policy.ReviewWindowDays);
        var recommendationQuery = BuildPilotRecommendationQuery(policy)
            .Where(x => x.RecommendationCreatedAtUtc >= createdSince);

        var recommendationRows = await recommendationQuery
            .Select(x => new PilotRecommendationRow(
                x.Id,
                x.DeviationEventId,
                x.Status,
                x.RiskLevel,
                x.ConfidenceLevel,
                x.ConfidenceScore,
                x.RejectedReason,
                x.RecommendationCreatedAtUtc,
                x.ApprovedAtUtc,
                x.RejectedAtUtc,
                x.ImplementedAtUtc))
            .ToListAsync(ct);

        var recommendationIds = recommendationRows.Select(x => x.Id).ToList();
        var recommendationIdSet = recommendationIds.ToHashSet();

        var feedbackRows = recommendationIds.Count == 0
            ? new List<PilotFeedbackRow>()
            : await _db.AIRecommendationFeedback.AsNoTracking()
                .Where(x => recommendationIds.Contains(x.RecommendationId))
                .Select(x => new PilotFeedbackRow(
                    x.RecommendationId,
                    x.Accepted,
                    x.ActionImplemented,
                    x.FeedbackType,
                    x.RejectedReason,
                    x.ResultAfterAction,
                    x.ManagerOperatorComment,
                    x.UserEmail,
                    x.FeedbackAtUtc))
                .ToListAsync(ct);

        var workflowRows = recommendationIds.Count == 0
            ? new List<PilotWorkflowRow>()
            : await _db.AIRecommendationWorkflowAudits.AsNoTracking()
                .Where(x => recommendationIds.Contains(x.RecommendationId))
                .Select(x => new PilotWorkflowRow(
                    x.RecommendationId,
                    x.TransitionType,
                    x.PreviousStatus,
                    x.NewStatus,
                    x.Actor,
                    x.TransitionedAtUtc,
                    x.PolicyDecision,
                    x.MachineControlAllowed))
                .ToListAsync(ct);

        var outcomeRows = recommendationIds.Count == 0
            ? new List<PilotOutcomeRow>()
            : await _db.AIRecommendationOutcomes.AsNoTracking()
                .Where(x => recommendationIds.Contains(x.RecommendationId))
                .Select(x => new PilotOutcomeRow(
                    x.RecommendationId,
                    x.MetricCode,
                    x.MetricBefore,
                    x.MetricAfter,
                    x.Delta,
                    x.MeasuredWindowMinutes,
                    x.Successful,
                    x.Comment,
                    x.MeasuredAtUtc))
                .ToListAsync(ct);

        var reviewedIds = new HashSet<Guid>(feedbackRows.Select(x => x.RecommendationId));
        foreach (var row in workflowRows.Where(x => !x.TransitionType.Contains("BLOCKED", StringComparison.OrdinalIgnoreCase)))
            reviewedIds.Add(row.RecommendationId);
        foreach (var row in recommendationRows.Where(x => x.Status != AIRecommendationStatus.Pending))
            reviewedIds.Add(row.Id);

        var acceptedIds = new HashSet<Guid>(feedbackRows.Where(x => x.Accepted == true).Select(x => x.RecommendationId));
        foreach (var row in recommendationRows.Where(x => x.Status is AIRecommendationStatus.Approved or AIRecommendationStatus.Implemented or AIRecommendationStatus.Measured))
            acceptedIds.Add(row.Id);
        foreach (var row in workflowRows.Where(x => x.TransitionType.Contains("APPROVED", StringComparison.OrdinalIgnoreCase) || x.TransitionType.Contains("IMPLEMENTED", StringComparison.OrdinalIgnoreCase)))
            acceptedIds.Add(row.RecommendationId);

        var rejectedIds = new HashSet<Guid>(feedbackRows.Where(x => x.Accepted == false || !string.IsNullOrWhiteSpace(x.RejectedReason)).Select(x => x.RecommendationId));
        foreach (var row in recommendationRows.Where(x => x.Status == AIRecommendationStatus.Rejected || !string.IsNullOrWhiteSpace(x.RejectedReason)))
            rejectedIds.Add(row.Id);
        foreach (var row in workflowRows.Where(x => x.TransitionType.Contains("REJECT", StringComparison.OrdinalIgnoreCase)))
            rejectedIds.Add(row.RecommendationId);

        var falsePositiveIds = new HashSet<Guid>(feedbackRows.Where(IsFalsePositiveFeedback).Select(x => x.RecommendationId));
        foreach (var row in recommendationRows.Where(x => IsFalsePositiveText(x.RejectedReason)))
            falsePositiveIds.Add(row.Id);

        var expertReviewedIds = new HashSet<Guid>(feedbackRows.Where(IsExpertFeedback).Select(x => x.RecommendationId));
        foreach (var row in workflowRows.Where(IsExpertWorkflow))
            expertReviewedIds.Add(row.RecommendationId);

        var operatorDecisionIds = RoleReviewedIds(feedbackRows, workflowRows, new[] { "operator", "supervisor" });
        var qaDecisionIds = RoleReviewedIds(feedbackRows, workflowRows, new[] { "qa", "quality" });
        var maintenanceDecisionIds = RoleReviewedIds(feedbackRows, workflowRows, new[] { "maintenance", "technician", "engineering" });
        var productionManagerDecisionIds = RoleReviewedIds(feedbackRows, workflowRows, new[] { "production manager", "production", "manager", "director" });

        var expertUsefulIds = feedbackRows
            .Where(x => x.Accepted == true && IsExpertFeedback(x))
            .Select(x => x.RecommendationId)
            .ToHashSet();
        foreach (var id in expertReviewedIds.Where(id => acceptedIds.Contains(id)))
            expertUsefulIds.Add(id);

        var reviewedCount = reviewedIds.Count;
        var deviationPrecision = Rate(reviewedCount - falsePositiveIds.Count, reviewedCount);
        var rootCauseUsefulness = Rate(expertUsefulIds.Count, expertReviewedIds.Count);
        var acceptanceRate = Rate(acceptedIds.Count, reviewedCount);
        var outcomeSuccessRate = Rate(outcomeRows.Count(x => x.Successful == true), outcomeRows.Count);

        var missingRoles = MissingRoles(policy.RequiredExpertRoles, operatorDecisionIds, qaDecisionIds, maintenanceDecisionIds, productionManagerDecisionIds);
        var calibrationReasons = new List<string>();
        if (reviewedCount < policy.MinimumReviewedRecommendations)
            calibrationReasons.Add($"Only {reviewedCount} reviewed recommendation(s); at least {policy.MinimumReviewedRecommendations} are required.");
        if (deviationPrecision is null || deviationPrecision < policy.MinimumDeviationPrecision)
            calibrationReasons.Add($"Deviation precision is {FormatRate(deviationPrecision)}; threshold is {policy.MinimumDeviationPrecision:0.##}.");
        if (rootCauseUsefulness is null || rootCauseUsefulness < policy.MinimumRootCauseUsefulness)
            calibrationReasons.Add($"Root-cause usefulness is {FormatRate(rootCauseUsefulness)}; threshold is {policy.MinimumRootCauseUsefulness:0.##}.");
        if (acceptanceRate is null || acceptanceRate < policy.MinimumAcceptanceRate)
            calibrationReasons.Add($"Acceptance rate is {FormatRate(acceptanceRate)}; threshold is {policy.MinimumAcceptanceRate:0.##}.");
        if (outcomeSuccessRate is null || outcomeSuccessRate < policy.MinimumOutcomeSuccessRate)
            calibrationReasons.Add($"Post-action outcome success rate is {FormatRate(outcomeSuccessRate)}; threshold is {policy.MinimumOutcomeSuccessRate:0.##}.");
        if (missingRoles.Count > 0)
            calibrationReasons.Add($"Missing required expert review role(s): {string.Join(", ", missingRoles)}.");
        if (workflowRows.Any(x => x.MachineControlAllowed))
            calibrationReasons.Add("At least one workflow audit row unexpectedly indicates machine control was allowed.");

        var rejectionReasons = BuildRejectionReasonSummary(recommendationRows, feedbackRows);
        var postActionKpiChanges = outcomeRows
            .GroupBy(x => x.MetricCode)
            .Select(g => new
            {
                metricCode = g.Key,
                outcomeRecords = g.Count(),
                successfulRecords = g.Count(x => x.Successful == true),
                averageDelta = g.Select(GetDelta).Where(x => x.HasValue).Select(x => x!.Value).DefaultIfEmpty().Average(),
                latestMeasuredAtUtc = g.Max(x => x.MeasuredAtUtc)
            })
            .OrderByDescending(x => x.outcomeRecords)
            .Take(10)
            .ToList();

        return new
        {
            status = calibrationReasons.Count == 0 ? "Pilot evidence meets configured rollout gates" : "Pilot evidence requires calibration before broader rollout",
            pilotPolicy = GetPilotPolicySummary(),
            scope = new
            {
                productIds = policy.ProductIds.Select(x => x.ToString()).ToArray(),
                lineIds = policy.LineIds,
                reviewWindowDays = policy.ReviewWindowDays,
                scopeRule = "Configure Advisor:PilotProductIds and Advisor:PilotLineIds to restrict the pilot to selected products/lines. Empty scope means all currently captured AI Advisor recommendations are included for review reporting."
            },
            metrics = new
            {
                pilotRecommendations = recommendationRows.Count,
                deviationLinkedRecommendations = recommendationRows.Count(x => x.DeviationEventId.HasValue),
                reviewedRecommendations = reviewedCount,
                acceptedRecommendations = acceptedIds.Count,
                rejectedRecommendations = rejectedIds.Count,
                implementedExternally = recommendationRows.Count(x => x.ImplementedAtUtc.HasValue) + workflowRows.Count(x => x.TransitionType.Contains("IMPLEMENTED", StringComparison.OrdinalIgnoreCase)),
                feedbackRecords = feedbackRows.Count,
                workflowAuditRecords = workflowRows.Count,
                outcomeRecords = outcomeRows.Count,
                successfulOutcomeRecords = outcomeRows.Count(x => x.Successful == true),
                falsePositiveTaggedRecommendations = falsePositiveIds.Count,
                expertReviewedRecommendations = expertReviewedIds.Count,
                operatorDecisionRecords = operatorDecisionIds.Count,
                qaDecisionRecords = qaDecisionIds.Count,
                maintenanceDecisionRecords = maintenanceDecisionIds.Count,
                productionManagerDecisionRecords = productionManagerDecisionIds.Count,
                machineControlAuditRows = workflowRows.Count(x => x.MachineControlAllowed)
            },
            rates = new
            {
                deviationPrecisionEstimate = deviationPrecision,
                rootCauseUsefulnessRate = rootCauseUsefulness,
                acceptanceRate,
                outcomeSuccessRate
            },
            calibration = new
            {
                readyForBroaderRollout = calibrationReasons.Count == 0 && !policy.MachineControlIntegrationAllowed,
                calibrationRequired = calibrationReasons.Count > 0 || policy.CalibrationRequiredBeforeRollout,
                calibrationReasons,
                missingExpertRoles = missingRoles,
                thresholdReviewRule = "Use pilot reasons, false-positive tags, expert comments, and post-action KPI deltas to tune deviation thresholds, benchmark gates, root-cause scoring, and recommendation templates before broad rollout.",
                noMachineControlIntegration = !policy.MachineControlIntegrationAllowed
            },
            rejectionReasons,
            postActionKpiChanges,
            comparisonPlan = new[]
            {
                "Operator/supervisor: confirm whether the signal matches shop-floor observations and normal variation.",
                "QA: validate product/defect evidence and whether the hypothesis is useful for quality decisions.",
                "Maintenance/engineering: verify equipment or process-context hypotheses only when direct read-only evidence exists.",
                "Production manager: record accept/reject rationale, implementation as external/manual only, and follow-up KPI outcome."
            },
            safetyBoundary = "Step 9 is a controlled production pilot. It compares AI suggestions with expert human decisions and KPI outcomes only; it does not introduce machine-control integration.",
            generatedAtUtc = DateTime.UtcNow
        };
    }

    private IQueryable<AIRecommendation> BuildPilotRecommendationQuery(PilotPolicy policy)
    {
        var query = _db.AIRecommendations.AsNoTracking().AsQueryable();

        if (policy.ProductIds.Length > 0)
            query = query.Where(x => policy.ProductIds.Contains(x.ProductId));

        if (policy.LineIds.Length > 0)
        {
            var lineIds = policy.LineIds;
            query = query.Where(x => x.DeviationEvent != null
                && x.DeviationEvent.LiveWindowFeature != null
                && x.DeviationEvent.LiveWindowFeature.LineId != null
                && lineIds.Contains(x.DeviationEvent.LiveWindowFeature.LineId));
        }

        return query;
    }

    private PilotPolicy GetPolicy()
    {
        return new PilotPolicy(
            ProductIds: ParseGuidList(_configuration.GetValue<string>("Advisor:PilotProductIds")),
            LineIds: ParseStringList(_configuration.GetValue<string>("Advisor:PilotLineIds")),
            ReviewWindowDays: Math.Clamp(_configuration.GetValue<int?>("Advisor:PilotReviewWindowDays") ?? 30, 1, 365),
            MinimumReviewedRecommendations: Math.Clamp(_configuration.GetValue<int?>("Advisor:PilotMinimumReviewedRecommendations") ?? 20, 1, 10000),
            MinimumDeviationPrecision: Math.Clamp(_configuration.GetValue<decimal?>("Advisor:PilotMinimumDeviationPrecision") ?? 0.75m, 0m, 1m),
            MinimumRootCauseUsefulness: Math.Clamp(_configuration.GetValue<decimal?>("Advisor:PilotMinimumRootCauseUsefulness") ?? 0.60m, 0m, 1m),
            MinimumAcceptanceRate: Math.Clamp(_configuration.GetValue<decimal?>("Advisor:PilotMinimumAcceptanceRate") ?? 0.50m, 0m, 1m),
            MinimumOutcomeSuccessRate: Math.Clamp(_configuration.GetValue<decimal?>("Advisor:PilotMinimumOutcomeSuccessRate") ?? 0.60m, 0m, 1m),
            RequiredExpertRoles: ParseStringList(_configuration.GetValue<string>("Advisor:PilotRequiredExpertRoles") ?? "Operator,QA,Maintenance,ProductionManager"),
            CalibrationRequiredBeforeRollout: _configuration.GetValue<bool?>("Advisor:PilotCalibrationRequiredBeforeRollout") ?? true,
            MachineControlIntegrationAllowed: false);
    }

    private static Guid[] ParseGuidList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<Guid>();
        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => Guid.TryParse(x, out var id) ? id : (Guid?)null)
            .Where(x => x.HasValue)
            .Select(x => x!.Value)
            .Distinct()
            .ToArray();
    }

    private static string[] ParseStringList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<string>();
        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static HashSet<Guid> RoleReviewedIds(
        IEnumerable<PilotFeedbackRow> feedbackRows,
        IEnumerable<PilotWorkflowRow> workflowRows,
        string[] terms)
    {
        var ids = feedbackRows.Where(x => ContainsAny(BuildFeedbackText(x), terms)).Select(x => x.RecommendationId).ToHashSet();
        foreach (var id in workflowRows.Where(x => ContainsAny(BuildWorkflowText(x), terms)).Select(x => x.RecommendationId))
            ids.Add(id);
        return ids;
    }

    private static List<string> MissingRoles(
        string[] requiredRoles,
        HashSet<Guid> operatorDecisionIds,
        HashSet<Guid> qaDecisionIds,
        HashSet<Guid> maintenanceDecisionIds,
        HashSet<Guid> productionManagerDecisionIds)
    {
        var missing = new List<string>();
        foreach (var role in requiredRoles)
        {
            if (role.Contains("operator", StringComparison.OrdinalIgnoreCase) && operatorDecisionIds.Count == 0)
                missing.Add(role);
            else if ((role.Contains("qa", StringComparison.OrdinalIgnoreCase) || role.Contains("quality", StringComparison.OrdinalIgnoreCase)) && qaDecisionIds.Count == 0)
                missing.Add(role);
            else if (role.Contains("maintenance", StringComparison.OrdinalIgnoreCase) && maintenanceDecisionIds.Count == 0)
                missing.Add(role);
            else if ((role.Contains("production", StringComparison.OrdinalIgnoreCase) || role.Contains("manager", StringComparison.OrdinalIgnoreCase)) && productionManagerDecisionIds.Count == 0)
                missing.Add(role);
        }
        return missing.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool IsExpertFeedback(PilotFeedbackRow row)
    {
        return ContainsAny(BuildFeedbackText(row), new[] { "operator", "supervisor", "qa", "quality", "maintenance", "technician", "engineering", "production", "manager", "expert" });
    }

    private static bool IsExpertWorkflow(PilotWorkflowRow row)
    {
        return ContainsAny(BuildWorkflowText(row), new[] { "operator", "supervisor", "qa", "quality", "maintenance", "technician", "engineering", "production", "manager", "expert" });
    }

    private static bool IsFalsePositiveFeedback(PilotFeedbackRow row)
    {
        return IsFalsePositiveText(BuildFeedbackText(row));
    }

    private static bool IsFalsePositiveText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        return ContainsAny(value, new[] { "false positive", "false-positive", "noise", "not a deviation", "normal variation" });
    }

    private static string BuildFeedbackText(PilotFeedbackRow row)
    {
        return string.Join(" ", new[]
        {
            row.FeedbackType,
            row.RejectedReason,
            row.ResultAfterAction,
            row.ManagerOperatorComment,
            row.UserEmail
        }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    private static string BuildWorkflowText(PilotWorkflowRow row)
    {
        return string.Join(" ", new[]
        {
            row.TransitionType,
            row.Actor,
            row.PolicyDecision,
            row.PreviousStatus,
            row.NewStatus
        }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    private static bool ContainsAny(string value, IEnumerable<string> terms)
    {
        return terms.Any(term => value.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private static decimal? Rate(int numerator, int denominator)
    {
        if (denominator <= 0) return null;
        return Math.Round(numerator / (decimal)denominator, 4);
    }

    private static string FormatRate(decimal? value)
    {
        return value.HasValue ? value.Value.ToString("0.##") : "not available";
    }

    private static decimal? GetDelta(PilotOutcomeRow row)
    {
        if (row.Delta.HasValue) return row.Delta.Value;
        if (row.MetricBefore.HasValue && row.MetricAfter.HasValue) return row.MetricAfter.Value - row.MetricBefore.Value;
        return null;
    }

    private static object[] BuildRejectionReasonSummary(
        IEnumerable<PilotRecommendationRow> recommendationRows,
        IEnumerable<PilotFeedbackRow> feedbackRows)
    {
        var reasons = recommendationRows.Select(x => x.RejectedReason)
            .Concat(feedbackRows.Select(x => x.RejectedReason))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(NormalizeReason)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
            .Select(g => new { reason = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ThenBy(x => x.reason)
            .Take(10)
            .Cast<object>()
            .ToArray();

        return reasons;
    }

    private static string NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return string.Empty;
        var trimmed = reason.Trim();
        return trimmed.Length <= 120 ? trimmed : trimmed[..120];
    }
}
