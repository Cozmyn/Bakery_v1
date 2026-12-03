using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Step 8 advisory-only recommendation workflow service.
///
/// This service records human decisions about AI text recommendations. It writes only
/// to AI-owned workflow, feedback, and workflow-audit tables. It never modifies machines,
/// recipes, runs, production settings, PLCs, SCADA, HMIs, or equipment-control systems.
/// </summary>
public class AIRecommendationWorkflowService
{
    private const string SourceName = "ai-advisor-step8-workflow";
    private const string SafetyBoundary = "The AI Advisor records workflow decisions only. It cannot modify machines, equipment settings, recipes, PLCs, SCADA, HMIs, or production controls.";
    private readonly AppDbContext _db;
    private readonly ILogger<AIRecommendationWorkflowService> _logger;

    public AIRecommendationWorkflowService(AppDbContext db, ILogger<AIRecommendationWorkflowService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public record WorkflowResult(
        bool Success,
        string Status,
        string Message,
        Guid RecommendationId,
        string RecommendationStatus,
        DateTime? AcknowledgedAtUtc,
        DateTime? ApprovedAtUtc,
        DateTime? RejectedAtUtc,
        DateTime? ImplementedAtUtc,
        DateTime? ClosedAtUtc,
        Guid? WorkflowAuditId,
        string? TransitionType,
        string? PreviousStatus,
        bool ExternalManualActionOnly,
        bool AuditRetained,
        bool AdvisoryOnly,
        string SafetyBoundary);

    public object GetWorkflowAuditPolicySummary()
    {
        return AIAdvisorResponseDefaults.WorkflowAuditPolicy();
    }

    public async Task<object> GetWorkflowAuditSummaryAsync(CancellationToken ct)
    {
        var createdSince = DateTime.UtcNow.AddHours(-24);

        var byTransitionRaw = await _db.AIRecommendationWorkflowAudits.AsNoTracking()
            .GroupBy(x => x.TransitionType)
            .Select(g => new { key = g.Key, count = g.Count() })
            .ToListAsync(ct);

        var latest = await _db.AIRecommendationWorkflowAudits.AsNoTracking()
            .OrderByDescending(x => x.TransitionedAtUtc)
            .Take(10)
            .Select(x => new
            {
                x.Id,
                x.RecommendationId,
                x.TransitionType,
                x.PreviousStatus,
                x.NewStatus,
                x.Actor,
                x.TransitionedAtUtc,
                x.PolicyDecision,
                x.ExternalManualActionOnly,
                x.AdvisoryOnly,
                x.MachineControlAllowed
            })
            .ToListAsync(ct);

        return new
        {
            totalWorkflowAuditRows = await _db.AIRecommendationWorkflowAudits.AsNoTracking().CountAsync(ct),
            transitionsLast24h = await _db.AIRecommendationWorkflowAudits.AsNoTracking().CountAsync(x => x.TransitionedAtUtc >= createdSince, ct),
            manualExternalImplementationRecords = await _db.AIRecommendationWorkflowAudits.AsNoTracking().CountAsync(x => x.TransitionType == "IMPLEMENTED_EXTERNALLY" && x.ExternalManualActionOnly, ct),
            blockedWorkflowAttempts = await _db.AIRecommendationWorkflowAudits.AsNoTracking().CountAsync(x => x.PolicyDecision == "Blocked", ct),
            missingActorAuditRows = await _db.AIRecommendationWorkflowAudits.AsNoTracking().CountAsync(x => x.Actor == "", ct),
            missingTimestampAuditRows = await _db.AIRecommendationWorkflowAudits.AsNoTracking().CountAsync(x => x.TransitionedAtUtc == DateTime.MinValue, ct),
            machineControlAllowedAuditRows = await _db.AIRecommendationWorkflowAudits.AsNoTracking().CountAsync(x => x.MachineControlAllowed, ct),
            byTransitionType = byTransitionRaw.Select(x => new { transitionType = x.key, x.count }).ToList(),
            latest,
            policy = GetWorkflowAuditPolicySummary(),
            generatedAtUtc = DateTime.UtcNow
        };
    }

    public async Task<WorkflowResult> AcknowledgeAsync(Guid recommendationId, string actor, string? comment, CancellationToken ct)
    {
        var rec = await LoadRecommendationAsync(recommendationId, ct);
        if (rec is null) return NotFound(recommendationId);

        if (rec.Status is AIRecommendationStatus.Rejected or AIRecommendationStatus.Closed or AIRecommendationStatus.Expired)
            return await InvalidWithAuditAsync(rec, actor, "ACKNOWLEDGE_BLOCKED", "This recommendation cannot be acknowledged because it is already final.", comment, ct);

        var previousStatus = rec.Status;
        if (rec.Status == AIRecommendationStatus.Pending)
            rec.Status = AIRecommendationStatus.Acknowledged;

        rec.AcknowledgedAtUtc ??= DateTime.UtcNow;
        rec.AcknowledgedBy ??= actor;
        rec.UpdatedAtUtc = DateTime.UtcNow;
        rec.UpdatedBy = actor;
        rec.Source = SourceName;

        AddFeedback(rec.Id, actor, "ACKNOWLEDGED", accepted: true, actionImplemented: null, rejectedReason: null, resultAfterAction: null, comment);
        var audit = AddWorkflowAudit(rec, previousStatus, rec.Status, "ACKNOWLEDGED", actor, comment, rejectedReason: null, resultAfterExternalAction: null, policyDecision: "Allowed");
        await _db.SaveChangesAsync(ct);

        return Ok(rec, audit, "Recommendation acknowledged. This records human awareness only; no machine or process setting was changed by the AI Advisor.");
    }

    public async Task<WorkflowResult> ApproveAsync(Guid recommendationId, string actor, string? comment, CancellationToken ct)
    {
        var rec = await LoadRecommendationAsync(recommendationId, ct);
        if (rec is null) return NotFound(recommendationId);

        if (rec.Status is AIRecommendationStatus.Rejected or AIRecommendationStatus.Implemented or AIRecommendationStatus.Measured or AIRecommendationStatus.Closed or AIRecommendationStatus.Expired)
            return await InvalidWithAuditAsync(rec, actor, "APPROVAL_BLOCKED", "This recommendation cannot be approved from its current status.", comment, ct);

        if (IsBlockedByReliabilityGate(rec))
            return await InvalidWithAuditAsync(rec, actor, "APPROVAL_BLOCKED", "This item has reliabilityStatus=NeedsMoreEvidence. It is inspect-only guidance and cannot be approved as operational advice.", comment, ct);

        var previousStatus = rec.Status;
        rec.Status = AIRecommendationStatus.Approved;
        rec.ApprovedAtUtc = DateTime.UtcNow;
        rec.ApprovedBy = actor;
        rec.UpdatedAtUtc = DateTime.UtcNow;
        rec.UpdatedBy = actor;
        rec.Source = SourceName;

        if (rec.AcknowledgedAtUtc is null)
        {
            rec.AcknowledgedAtUtc = rec.ApprovedAtUtc;
            rec.AcknowledgedBy = actor;
        }

        AddFeedback(rec.Id, actor, "APPROVED", accepted: true, actionImplemented: null, rejectedReason: null, resultAfterAction: null, comment);
        var audit = AddWorkflowAudit(rec, previousStatus, rec.Status, "APPROVED", actor, comment, rejectedReason: null, resultAfterExternalAction: null, policyDecision: "Allowed");
        await _db.SaveChangesAsync(ct);

        return Ok(rec, audit, "Recommendation approved as advisory text. Any real-world action must still be performed manually outside the AI Advisor by authorized personnel.");
    }

    public async Task<WorkflowResult> RejectAsync(Guid recommendationId, string actor, string rejectedReason, string? comment, CancellationToken ct)
    {
        var rec = await LoadRecommendationAsync(recommendationId, ct);
        if (rec is null) return NotFound(recommendationId);

        if (rec.Status is AIRecommendationStatus.Implemented or AIRecommendationStatus.Measured or AIRecommendationStatus.Closed or AIRecommendationStatus.Expired)
            return await InvalidWithAuditAsync(rec, actor, "REJECTION_BLOCKED", "This recommendation cannot be rejected from its current status.", comment, ct);

        if (string.IsNullOrWhiteSpace(rejectedReason))
            return await InvalidWithAuditAsync(rec, actor, "REJECTION_BLOCKED", "A rejection reason is required.", comment, ct);

        var previousStatus = rec.Status;
        rec.Status = AIRecommendationStatus.Rejected;
        rec.RejectedAtUtc = DateTime.UtcNow;
        rec.RejectedBy = actor;
        rec.RejectedReason = rejectedReason.Trim();
        rec.ClosedAtUtc ??= rec.RejectedAtUtc;
        rec.UpdatedAtUtc = DateTime.UtcNow;
        rec.UpdatedBy = actor;
        rec.Source = SourceName;

        AddFeedback(rec.Id, actor, "REJECTED", accepted: false, actionImplemented: false, rejectedReason: rec.RejectedReason, resultAfterAction: null, comment);
        var audit = AddWorkflowAudit(rec, previousStatus, rec.Status, "REJECTED", actor, comment, rec.RejectedReason, resultAfterExternalAction: null, policyDecision: "Allowed");
        await _db.SaveChangesAsync(ct);

        return Ok(rec, audit, "Recommendation rejected and closed. This feedback will be used to improve future advisory text.");
    }

    public async Task<WorkflowResult> MarkImplementedAsync(Guid recommendationId, string actor, string? resultAfterAction, string? comment, CancellationToken ct)
    {
        var rec = await LoadRecommendationAsync(recommendationId, ct);
        if (rec is null) return NotFound(recommendationId);

        if (rec.Status is AIRecommendationStatus.Rejected or AIRecommendationStatus.Measured or AIRecommendationStatus.Closed or AIRecommendationStatus.Expired)
            return await InvalidWithAuditAsync(rec, actor, "IMPLEMENTATION_BLOCKED", "This recommendation cannot be marked implemented from its current status.", comment, ct);

        if (IsBlockedByReliabilityGate(rec))
            return await InvalidWithAuditAsync(rec, actor, "IMPLEMENTATION_BLOCKED", "This item has reliabilityStatus=NeedsMoreEvidence. It can be acknowledged, rejected, commented on, or closed, but not marked implemented as operational advice.", comment, ct);

        if (rec.ApprovalRequired && rec.Status != AIRecommendationStatus.Approved)
            return await InvalidWithAuditAsync(rec, actor, "IMPLEMENTATION_BLOCKED", "This recommendation requires approval before it can be marked implemented. Marking implemented only records a human/external action; it does not perform the action.", comment, ct);

        if (string.IsNullOrWhiteSpace(resultAfterAction))
            return await InvalidWithAuditAsync(rec, actor, "IMPLEMENTATION_BLOCKED", "A result-after-action note is required. Implemented means a human reported an external/manual action only; the AI Advisor does not perform the action.", comment, ct);

        var previousStatus = rec.Status;
        rec.Status = AIRecommendationStatus.Implemented;
        rec.ImplementedAtUtc = DateTime.UtcNow;
        rec.ImplementedBy = actor;
        rec.UpdatedAtUtc = DateTime.UtcNow;
        rec.UpdatedBy = actor;
        rec.Source = SourceName;

        AddFeedback(rec.Id, actor, "IMPLEMENTED_EXTERNALLY", accepted: true, actionImplemented: true, rejectedReason: null, resultAfterAction, comment);
        var audit = AddWorkflowAudit(rec, previousStatus, rec.Status, "IMPLEMENTED_EXTERNALLY", actor, comment, rejectedReason: null, resultAfterExternalAction: resultAfterAction, policyDecision: "Allowed");
        await _db.SaveChangesAsync(ct);

        return Ok(rec, audit, "Implementation recorded as a human-reported external/manual action. The AI Advisor did not modify any machine, recipe, PLC, SCADA, HMI, or process setting.");
    }

    public async Task<WorkflowResult> AddFeedbackAsync(Guid recommendationId, string actor, bool? accepted, bool? actionImplemented, string? feedbackType, string? rejectedReason, string? resultAfterAction, string? comment, string? specialistRole, string? feedbackOutcome, string? outcomeMetricCode, decimal? valueBefore, decimal? valueAfter, bool? outcomeSuccess, CancellationToken ct)
    {
        var rec = await LoadRecommendationAsync(recommendationId, ct);
        if (rec is null) return NotFound(recommendationId);

        if (!IsFeedbackAllowed(rec))
            return await InvalidWithAuditAsync(rec, actor, "FEEDBACK_BLOCKED", "Feedback is available only for exact practical recommendations. This item has no approved practical measure, so specialist feedback is not collected for it.", comment, ct);

        var previousStatus = rec.Status;
        var normalizedType = string.IsNullOrWhiteSpace(feedbackType) ? "COMMENT" : feedbackType.Trim().ToUpperInvariant();
        AddFeedback(rec.Id, actor, normalizedType, accepted, actionImplemented, rejectedReason, resultAfterAction, comment, specialistRole, feedbackOutcome, outcomeMetricCode, valueBefore, valueAfter, outcomeSuccess);

        rec.UpdatedAtUtc = DateTime.UtcNow;
        rec.UpdatedBy = actor;
        rec.Source = SourceName;

        var transitionType = normalizedType == "COMMENT" ? "COMMENTED" : normalizedType;
        if (accepted == false && !string.IsNullOrWhiteSpace(rejectedReason) && rec.Status is AIRecommendationStatus.Pending or AIRecommendationStatus.Acknowledged or AIRecommendationStatus.Approved)
        {
            rec.Status = AIRecommendationStatus.Rejected;
            rec.RejectedAtUtc = DateTime.UtcNow;
            rec.RejectedBy = actor;
            rec.RejectedReason = rejectedReason.Trim();
            rec.ClosedAtUtc ??= rec.RejectedAtUtc;
            transitionType = "REJECTED";
        }

        var audit = AddWorkflowAudit(rec, previousStatus, rec.Status, transitionType, actor, comment, rejectedReason, resultAfterAction, policyDecision: "Allowed");
        await _db.SaveChangesAsync(ct);
        return Ok(rec, audit, "Feedback recorded. The feedback changes only AI Advisor records and does not affect production equipment.");
    }

    public async Task<WorkflowResult> CloseAsync(Guid recommendationId, string actor, string? comment, CancellationToken ct)
    {
        var rec = await LoadRecommendationAsync(recommendationId, ct);
        if (rec is null) return NotFound(recommendationId);

        if (rec.Status is AIRecommendationStatus.Expired)
            return await InvalidWithAuditAsync(rec, actor, "CLOSE_BLOCKED", "Expired recommendations cannot be manually closed.", comment, ct);

        var previousStatus = rec.Status;
        rec.Status = AIRecommendationStatus.Closed;
        rec.ClosedAtUtc = DateTime.UtcNow;
        rec.UpdatedAtUtc = DateTime.UtcNow;
        rec.UpdatedBy = actor;
        rec.Source = SourceName;

        AddFeedback(rec.Id, actor, "CLOSED", accepted: null, actionImplemented: null, rejectedReason: null, resultAfterAction: null, comment);
        var audit = AddWorkflowAudit(rec, previousStatus, rec.Status, "CLOSED", actor, comment, rejectedReason: null, resultAfterExternalAction: null, policyDecision: "Allowed");
        await _db.SaveChangesAsync(ct);
        return Ok(rec, audit, "Recommendation closed. This affects only the AI Advisor workflow record.");
    }

    private async Task<WorkflowResult> InvalidWithAuditAsync(AIRecommendation rec, string actor, string transitionType, string message, string? comment, CancellationToken ct)
    {
        var audit = AddWorkflowAudit(rec, rec.Status, rec.Status, transitionType, actor, comment, rejectedReason: null, resultAfterExternalAction: null, policyDecision: "Blocked");
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("AI Advisor workflow action blocked for recommendation {RecommendationId}: {Message}", rec.Id, message);
        return Invalid(rec, audit, message);
    }

    private static bool IsBlockedByReliabilityGate(AIRecommendation rec)
    {
        return rec.RequiresMoreEvidence
            || rec.BlocksActionableRecommendation
            || string.Equals(rec.ReliabilityStatus, "NeedsMoreEvidence", StringComparison.OrdinalIgnoreCase)
            || rec.BenchmarkGateStatus.StartsWith("blocked", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsFeedbackAllowed(AIRecommendation rec)
    {
        return rec.FeedbackAllowed || rec.PracticalAdviceAvailable;
    }

    private async Task<AIRecommendation?> LoadRecommendationAsync(Guid id, CancellationToken ct)
    {
        return await _db.AIRecommendations.FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    private void AddFeedback(Guid recommendationId, string actor, string feedbackType, bool? accepted, bool? actionImplemented, string? rejectedReason, string? resultAfterAction, string? comment, string? specialistRole = null, string? feedbackOutcome = null, string? outcomeMetricCode = null, decimal? valueBefore = null, decimal? valueAfter = null, bool? outcomeSuccess = null)
    {
        _db.AIRecommendationFeedback.Add(new AIRecommendationFeedback
        {
            Id = Guid.NewGuid(),
            RecommendationId = recommendationId,
            Accepted = accepted,
            ActionImplemented = actionImplemented,
            FeedbackType = feedbackType,
            SpecialistRole = string.IsNullOrWhiteSpace(specialistRole) ? InferSpecialistRole(feedbackType) : specialistRole.Trim(),
            FeedbackOutcome = string.IsNullOrWhiteSpace(feedbackOutcome) ? InferFeedbackOutcome(feedbackType, accepted, actionImplemented, outcomeSuccess) : feedbackOutcome.Trim(),
            RejectedReason = string.IsNullOrWhiteSpace(rejectedReason) ? null : rejectedReason.Trim(),
            ResultAfterAction = string.IsNullOrWhiteSpace(resultAfterAction) ? null : resultAfterAction.Trim(),
            ManagerOperatorComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
            OutcomeMetricCode = string.IsNullOrWhiteSpace(outcomeMetricCode) ? null : outcomeMetricCode.Trim(),
            ValueBefore = valueBefore,
            ValueAfter = valueAfter,
            OutcomeSuccess = outcomeSuccess,
            StoredForLearning = true,
            UserEmail = actor,
            FeedbackAtUtc = DateTime.UtcNow,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = actor,
            Source = SourceName
        });
    }

    private static string InferSpecialistRole(string feedbackType)
    {
        if (feedbackType.Contains("QA", StringComparison.OrdinalIgnoreCase) || feedbackType.Contains("QUALITY", StringComparison.OrdinalIgnoreCase)) return "QA";
        if (feedbackType.Contains("MAINT", StringComparison.OrdinalIgnoreCase)) return "Maintenance";
        if (feedbackType.Contains("MANAGER", StringComparison.OrdinalIgnoreCase)) return "Production manager";
        if (feedbackType.Contains("TECH", StringComparison.OrdinalIgnoreCase)) return "Technologist";
        return "Operator";
    }

    private static string InferFeedbackOutcome(string feedbackType, bool? accepted, bool? actionImplemented, bool? outcomeSuccess)
    {
        if (outcomeSuccess == true) return "ACTION_WORKED";
        if (outcomeSuccess == false) return "ACTION_DID_NOT_WORK";
        if (actionImplemented == true) return "ACTION_RECORDED";
        if (accepted == true) return "USEFUL";
        if (accepted == false) return feedbackType.Contains("FALSE", StringComparison.OrdinalIgnoreCase) ? "FALSE_ALARM" : "NOT_USEFUL";
        return "COMMENT_ONLY";
    }

    private AIRecommendationWorkflowAudit AddWorkflowAudit(
        AIRecommendation rec,
        AIRecommendationStatus previousStatus,
        AIRecommendationStatus newStatus,
        string transitionType,
        string actor,
        string? comment,
        string? rejectedReason,
        string? resultAfterExternalAction,
        string policyDecision)
    {
        var now = DateTime.UtcNow;
        var audit = new AIRecommendationWorkflowAudit
        {
            Id = Guid.NewGuid(),
            RecommendationId = rec.Id,
            TransitionType = transitionType,
            PreviousStatus = previousStatus.ToString(),
            NewStatus = newStatus.ToString(),
            Actor = string.IsNullOrWhiteSpace(actor) ? "unknown" : actor.Trim(),
            TransitionedAtUtc = now,
            AdvisoryOnly = true,
            MachineControlAllowed = false,
            ExternalManualActionOnly = true,
            PolicyDecision = policyDecision,
            ActorComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
            RejectedReason = string.IsNullOrWhiteSpace(rejectedReason) ? null : rejectedReason.Trim(),
            ResultAfterExternalAction = string.IsNullOrWhiteSpace(resultAfterExternalAction) ? null : resultAfterExternalAction.Trim(),
            SafetyBoundary = SafetyBoundary,
            EvidenceJson = JsonSerializer.Serialize(new
            {
                recommendationId = rec.Id,
                transitionType,
                previousStatus = previousStatus.ToString(),
                newStatus = newStatus.ToString(),
                policyDecision,
                advisoryOnly = true,
                machineControlAllowed = false,
                externalManualActionOnly = true,
                approvalRequired = rec.ApprovalRequired,
                actionType = rec.ActionType.ToString(),
                riskLevel = rec.RiskLevel.ToString(),
                confidenceLevel = rec.ConfidenceLevel.ToString(),
                confidenceScore = rec.ConfidenceScore,
                recordedAtUtc = now,
                safetyBoundary = SafetyBoundary
            }),
            CreatedAtUtc = now,
            CreatedBy = string.IsNullOrWhiteSpace(actor) ? "unknown" : actor.Trim(),
            Source = SourceName
        };

        _db.AIRecommendationWorkflowAudits.Add(audit);
        return audit;
    }

    private static WorkflowResult Ok(AIRecommendation rec, AIRecommendationWorkflowAudit audit, string message)
    {
        return new WorkflowResult(
            Success: true,
            Status: "ok",
            Message: message,
            RecommendationId: rec.Id,
            RecommendationStatus: rec.Status.ToString(),
            AcknowledgedAtUtc: rec.AcknowledgedAtUtc,
            ApprovedAtUtc: rec.ApprovedAtUtc,
            RejectedAtUtc: rec.RejectedAtUtc,
            ImplementedAtUtc: rec.ImplementedAtUtc,
            ClosedAtUtc: rec.ClosedAtUtc,
            WorkflowAuditId: audit.Id,
            TransitionType: audit.TransitionType,
            PreviousStatus: audit.PreviousStatus,
            ExternalManualActionOnly: audit.ExternalManualActionOnly,
            AuditRetained: true,
            AdvisoryOnly: true,
            SafetyBoundary: SafetyBoundary);
    }

    private static WorkflowResult Invalid(AIRecommendation rec, AIRecommendationWorkflowAudit audit, string message)
    {
        return new WorkflowResult(
            Success: false,
            Status: "invalid_state",
            Message: message,
            RecommendationId: rec.Id,
            RecommendationStatus: rec.Status.ToString(),
            AcknowledgedAtUtc: rec.AcknowledgedAtUtc,
            ApprovedAtUtc: rec.ApprovedAtUtc,
            RejectedAtUtc: rec.RejectedAtUtc,
            ImplementedAtUtc: rec.ImplementedAtUtc,
            ClosedAtUtc: rec.ClosedAtUtc,
            WorkflowAuditId: audit.Id,
            TransitionType: audit.TransitionType,
            PreviousStatus: audit.PreviousStatus,
            ExternalManualActionOnly: audit.ExternalManualActionOnly,
            AuditRetained: true,
            AdvisoryOnly: true,
            SafetyBoundary: SafetyBoundary);
    }

    private static WorkflowResult NotFound(Guid recommendationId)
    {
        return new WorkflowResult(
            Success: false,
            Status: "not_found",
            Message: "Recommendation was not found.",
            RecommendationId: recommendationId,
            RecommendationStatus: "NotFound",
            AcknowledgedAtUtc: null,
            ApprovedAtUtc: null,
            RejectedAtUtc: null,
            ImplementedAtUtc: null,
            ClosedAtUtc: null,
            WorkflowAuditId: null,
            TransitionType: null,
            PreviousStatus: null,
            ExternalManualActionOnly: true,
            AuditRetained: false,
            AdvisoryOnly: true,
            SafetyBoundary: SafetyBoundary);
    }
}
