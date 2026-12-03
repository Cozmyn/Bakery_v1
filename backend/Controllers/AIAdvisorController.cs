using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("ai-advisor")]
[Authorize(Policy = "OperatorOrAdmin")]
public class AIAdvisorController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly AIRunFeatureSnapshotService _runFeatureSnapshots;
    private readonly AIProductBenchmarkService _productBenchmarks;
    private readonly AILiveFeatureWindowService _liveWindows;
    private readonly AILiveDeviationMonitorService _deviationMonitor;
    private readonly AIRootCauseScoringService _rootCauseScoring;
    private readonly AIRecommendationService _recommendations;
    private readonly AIRecommendationWorkflowService _workflow;
    private readonly AIAdvisorPilotService _pilot;
    private readonly AIAdvisorProductionGovernanceService _governance;
    private readonly GovernanceSignoffService _signoffs;
    private readonly AICohortFlowWindowService _cohortFlow;
    private readonly AIFineTuneRecommendationService _fineTune;
    private readonly AICohortFeatureVectorService _featureVectorCohorts;
    private readonly AIHistoricalLearningService _historicalLearning;
    private readonly AINumericRecommendationSolverService _numericRecommendations;
    private readonly AILlamaReasoningService _llamaReasoning;

    public AIAdvisorController(
        AppDbContext db,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        AIRunFeatureSnapshotService runFeatureSnapshots,
        AIProductBenchmarkService productBenchmarks,
        AILiveFeatureWindowService liveWindows,
        AILiveDeviationMonitorService deviationMonitor,
        AIRootCauseScoringService rootCauseScoring,
        AIRecommendationService recommendations,
        AIRecommendationWorkflowService workflow,
        AIAdvisorPilotService pilot,
        AIAdvisorProductionGovernanceService governance,
        GovernanceSignoffService signoffs,
        AICohortFlowWindowService cohortFlow,
        AIFineTuneRecommendationService fineTune,
        AICohortFeatureVectorService featureVectorCohorts,
        AIHistoricalLearningService historicalLearning,
        AINumericRecommendationSolverService numericRecommendations,
        AILlamaReasoningService llamaReasoning)
    {
        _db = db;
        _configuration = configuration;
        _environment = environment;
        _runFeatureSnapshots = runFeatureSnapshots;
        _productBenchmarks = productBenchmarks;
        _liveWindows = liveWindows;
        _deviationMonitor = deviationMonitor;
        _rootCauseScoring = rootCauseScoring;
        _recommendations = recommendations;
        _workflow = workflow;
        _pilot = pilot;
        _governance = governance;
        _signoffs = signoffs;
        _cohortFlow = cohortFlow;
        _fineTune = fineTune;
        _featureVectorCohorts = featureVectorCohorts;
        _historicalLearning = historicalLearning;
        _numericRecommendations = numericRecommendations;
        _llamaReasoning = llamaReasoning;
    }

    public record RecalculateRunFeaturesRequest(
        Guid? RunId,
        Guid? ProductId,
        DateTime? FromUtc,
        DateTime? ToUtc,
        bool Force = false,
        int MaxRuns = 250);

    public record RecalculateBenchmarksRequest(
        Guid? ProductId,
        DateTime? FromUtc,
        DateTime? ToUtc,
        bool Force = false,
        int MaxProducts = 250);

    public record CreateLiveWindowRequest(
        Guid? RunId,
        DateTime? WindowStartUtc,
        DateTime? WindowEndUtc,
        bool Force = false);

    public record DetectDeviationsRequest(
        Guid? RunId,
        Guid? LiveWindowFeatureId,
        bool CreateWindowIfMissing = true,
        bool Force = false);

    public record ScoreRootCausesRequest(
        Guid? DeviationEventId,
        Guid? RunId,
        bool Force = false,
        int MaxDeviations = 50);

    public record GenerateRecommendationsRequest(
        Guid? DeviationEventId,
        Guid? RunId,
        bool Force = false,
        int MaxDeviations = 50);

    public record RecommendationCommentRequest(string? Comment);

    public record RejectRecommendationRequest(string RejectedReason, string? Comment);

    public record MarkImplementedRecommendationRequest(string? ResultAfterAction, string? ManagerOperatorComment);

    public record GovernanceSignoffRequest(string Role, string? Comment, string? EvidenceUri, string? ReleaseVersion);

    public record GovernanceRevokeRequest(string? Comment, string? ReleaseVersion);

    public record RecommendationFeedbackRequest(
        bool? Accepted,
        bool? ActionImplemented,
        string? FeedbackType,
        string? RejectedReason,
        string? ResultAfterAction,
        string? ManagerOperatorComment,
        string? SpecialistRole,
        string? FeedbackOutcome,
        string? OutcomeMetricCode,
        decimal? ValueBefore,
        decimal? ValueAfter,
        bool? OutcomeSuccess);

    public record ApproveLlmEvidenceSummaryRequest(string? Reason);


    private sealed record AdvisorInputContractItem(
        string Domain,
        string FieldGroup,
        string Status,
        string Source,
        string Owner,
        string AiUsage,
        string Limitation);

    private sealed record AdvisorUnavailableInput(
        string Domain,
        string FieldGroup,
        string Status,
        string RequiredBeforeUse,
        string ProhibitedClaim);

    private static object BuildDataContractPolicy()
    {
        var availableOrDerivedInputs = new[]
        {
            new AdvisorInputContractItem("Run", "run id, product id, run start/end, run status", "Available", "Runs", "Production", "Feature snapshots, run context, benchmark eligibility", "Closed/completed runs are required for historical snapshots."),
            new AdvisorInputContractItem("Product", "product code/name and tolerance context", "Available", "Products, ProductTolerances", "QA / Product technology", "Benchmark grouping and quality-limit comparison", "Incorrect or missing tolerances lower confidence and produce data-quality issues."),
            new AdvisorInputContractItem("Recipe", "current recipe id/version", "Available when configured", "ProductRecipes", "Process technology", "Recipe-specific benchmark context", "No recipe context means benchmark context falls back to product-level evidence."),
            new AdvisorInputContractItem("Line", "line id", "Configured fallback", "Advisor:DefaultLineId", "Engineering", "Line-specific grouping and reporting", "Current implementation uses the configured default line id until physical line identity is supplied by source events."),
            new AdvisorInputContractItem("Shift", "shift code/name", "Derived", "ShiftCalendars", "Production", "Shift-level context and investigation grouping", "Shift is resolved from UTC clock against configured shift calendars; plant-timezone configuration is still required for multi-timezone deployments."),
            new AdvisorInputContractItem("Live windows", "5-minute window start/end, line status, products/hour", "Available/derived", "AILiveWindowFeatures, LineTelemetryEvents", "Production / Engineering", "Deviation detection input", "Missing live metrics create data-quality issues and block strong recommendations."),
            new AdvisorInputContractItem("OEE", "availability, performance, quality, total", "Derived", "OeeService", "Production excellence", "Benchmarking and deviation evidence", "OEE depends on completed source events and strict calculation mode."),
            new AdvisorInputContractItem("Quality measurements", "P1/P2/P3 dimensions, estimated product weight, and P1/P2 dough temperature", "Available", "MeasurementEvents", "QA / Process technology", "Reject-rate, dimensional deviation, final-product quality, and dough-temperature evidence", "Per-piece checkweigher data is not available; box weight must not be treated as per-piece weight. Dough temperature is used only when populated on P1/P2 measurement events."),
            new AdvisorInputContractItem("Defects", "defect flag, type, confidence, image reference, timestamp", "Available", "VisualDefectEvents", "QA / Vision system owner", "Defect-rate deviation and quality-defect hypotheses", "Defect-to-batch linkage remains inferred unless direct batch linkage is added."),
            new AdvisorInputContractItem("Downtime", "duration, reason code, area, planned/unplanned signal", "Available/derived", "OperatorPrompts, downtime reason configuration", "Production", "Downtime deviation and area hypotheses", "Operator comments support investigation only; they do not prove root cause."),
            new AdvisorInputContractItem("Packaging", "products per box, box weight, reject count/rate", "Available", "PackagingLoadEvents, PackagingWeightEvents", "Packaging", "Packaging deviation and packaging-check recommendations", "Packaging machine fault codes are not integrated."),
            new AdvisorInputContractItem("Process and environment telemetry", "proofer, oven zones, cooler/freezer temperatures, proofer time, ambient temperature, ambient humidity", "Available when telemetry exists", "LineTelemetryEvents, Batches", "Engineering / Process technology", "Process-parameter and environment evidence for proofer, oven, cooling, freezing, and environment hypotheses", "Missing telemetry downgrades confidence and prevents operational recommendations. Ambient values are used only when actual telemetry rows contain them."),
            new AdvisorInputContractItem("Feedback", "accepted, rejected, implemented externally, closed, comments", "Available", "AIRecommendationFeedback, AIRecommendationOutcomes", "Production managers", "Template and threshold review", "Implemented means a human-reported external/manual action only.")
        };

        var unavailableInputs = new[]
        {
            new AdvisorUnavailableInput("Material", "material lot, supplier lot, raw-material certificate data", "Unavailable", "Integrate material-lot traceability and score it as evidence", "Do not claim a material lot or supplier caused a deviation."),
            new AdvisorUnavailableInput("Operator", "operator identity, crew/team identity", "Unavailable", "Integrate role-approved operator/crew fields with governance", "Do not claim an individual operator or crew caused a deviation."),
            new AdvisorUnavailableInput("PLC/SCADA/HMI", "fault codes, alarms, control-state history, setpoint writes", "Unavailable and out of control path", "Integrate read-only fault/alarm history only; no write path", "Do not claim a PLC, SCADA, HMI, or equipment fault caused a deviation without direct read-only evidence."),
            new AdvisorUnavailableInput("Checkweigher", "per-piece checkweigher weight", "Unavailable", "Integrate per-piece checkweigher events", "Do not treat box/package weight as per-piece weight."),
            new AdvisorUnavailableInput("Packaging faults", "packaging machine fault code", "Unavailable", "Integrate read-only packaging fault history", "Do not claim a packaging machine fault code caused a deviation."),
            new AdvisorUnavailableInput("Water temperature", "water temperature", "Unavailable", "Add a trusted water-temperature source event or telemetry field before use", "Do not use water temperature as evidence until actual values are collected."),
            new AdvisorUnavailableInput("Equipment state", "equipment health state, maintenance sensor state", "Partially unavailable", "Integrate read-only equipment-state events and maintenance history mapping", "Do not state equipment failure as a cause without direct evidence.")
        };

        return new
        {
            status = "Step 1 data contract reviewed for production use",
            approvalRequirement = "Production, QA, engineering, process technology, and IT/security must approve data ownership and unavailable-field limitations before production enablement.",
            unavailableFieldRule = "Unavailable fields must be shown as limitations and must not be converted into root-cause claims or operational recommendations.",
            availableOrDerivedInputs,
            unavailableInputs,
            prohibitedClaims = new[]
            {
                "material-lot caused",
                "operator caused",
                "PLC fault caused",
                "SCADA/HMI caused",
                "per-piece checkweigher evidence exists",
                "environment caused without ambient/humidity/dough-temperature evidence"
            },
            generatedAtUtc = DateTime.UtcNow
        };
    }

    private string Actor()
    {
        return User.Claims.FirstOrDefault(c => c.Type.Contains("email", StringComparison.OrdinalIgnoreCase))?.Value
            ?? User.Identity?.Name
            ?? "unknown";
    }

    private IActionResult WorkflowResponse(AIRecommendationWorkflowService.WorkflowResult result)
    {
        if (result.Success) return Ok(result);
        if (result.Status == "not_found") return NotFound(result);
        return BadRequest(result);
    }

    private async Task<object> SafeSummaryAsync(string component, Func<Task<object>> factory)
    {
        try
        {
            return await factory();
        }
        catch (Exception ex)
        {
            return AIAdvisorResponseDefaults.ForComponent(component, ex.Message);
        }
    }

    private async Task<int> SafeCountAsync<T>(DbSet<T> set, CancellationToken ct) where T : class
    {
        try
        {
            return await set.CountAsync(ct);
        }
        catch
        {
            return -1;
        }
    }

    [HttpGet("data-contract")]
    public IActionResult DataContract()
    {
        return Ok(BuildDataContractPolicy());
    }

    [HttpGet("prompt-policy")]
    public IActionResult PromptPolicy()
    {
        return Ok(_recommendations.GetPromptAndTerminologyPolicySummary());
    }

    [HttpGet("readiness")]
    public async Task<IActionResult> Readiness(CancellationToken ct)
    {
        var advisorEnabled = _configuration.GetValue<bool>("Advisor:Enabled");
        var llmProviderConfigured = !string.IsNullOrWhiteSpace(_configuration.GetValue<string>("Anthropic:ApiKey"));
        var sensorApiKeyConfigured = !string.IsNullOrWhiteSpace(_configuration.GetValue<string>("Sensors:ApiKey"));

        var dataFoundation = new
        {
            runFeatureSnapshots = await SafeCountAsync(_db.AIRunFeatureSnapshots, ct),
            liveWindowFeatures = await SafeCountAsync(_db.AILiveWindowFeatures, ct),
            productBenchmarks = await SafeCountAsync(_db.AIProductBenchmarks, ct),
            deviationEvents = await SafeCountAsync(_db.AIDeviationEvents, ct),
            rootCauseCandidates = await SafeCountAsync(_db.AIRootCauseCandidates, ct),
            recommendations = await SafeCountAsync(_db.AIRecommendations, ct),
            recommendationFeedback = await SafeCountAsync(_db.AIRecommendationFeedback, ct),
            recommendationOutcomes = await SafeCountAsync(_db.AIRecommendationOutcomes, ct),
            recommendationWorkflowAudit = await SafeCountAsync(_db.AIRecommendationWorkflowAudits, ct),
            dataQualityIssues = await SafeCountAsync(_db.AIDataQualityIssues, ct),
            cohortFlowWindows = await SafeCountAsync(_db.AICohortFlowWindows, ct),
            cohortPackagingMatches = await SafeCountAsync(_db.AICohortPackagingMatches, ct),
            fineTuneRecommendations = await SafeCountAsync(_db.AIFineTuneRecommendations, ct)
        };

        var featureSnapshotSummary = await SafeSummaryAsync("featureSnapshotSummary", () => _runFeatureSnapshots.GetSummaryAsync(ct));
        var productBenchmarkSummary = await SafeSummaryAsync("productBenchmarkSummary", () => _productBenchmarks.GetSummaryAsync(ct));
        var liveWindowSummary = await SafeSummaryAsync("liveWindowSummary", () => _liveWindows.GetSummaryAsync(ct));
        var deviationSummary = await SafeSummaryAsync("deviationSummary", () => _deviationMonitor.GetSummaryAsync(ct));
        var rootCauseSummary = await SafeSummaryAsync("rootCauseSummary", () => _rootCauseScoring.GetSummaryAsync(ct));
        var recommendationSummary = await SafeSummaryAsync("recommendationSummary", () => _recommendations.GetSummaryAsync(ct));
        var workflowAuditSummary = await SafeSummaryAsync("workflowAuditSummary", () => _workflow.GetWorkflowAuditSummaryAsync(ct));
        var pilotSummary = await SafeSummaryAsync("pilotSummary", () => _pilot.GetSummaryAsync(ct));
        var governanceSummary = await SafeSummaryAsync("productionGovernanceSummary", () => _governance.GetSummaryAsync(ct));
        var cohortFlowSummary = await SafeSummaryAsync("cohortFlowSummary", () => _cohortFlow.GetSummaryAsync(ct));

        return Ok(new
        {
            enabled = advisorEnabled,
            stage = "Step 10 - production release governance gate",
            status = advisorEnabled
                ? "AI Advisor runtime is enabled. Step 10 governance must pass before production enablement remains approved; no machine control is possible."
                : "AI Advisor Step 10 release candidate is prepared, but runtime monitoring is disabled by default until production governance, sign-off, runbook, rollback, build, pilot, and monitoring gates pass.",
            generatedAtUtc = DateTime.UtcNow,
            environment = _environment.EnvironmentName,
            configuration = new
            {
                advisorEnabled,
                llmProviderConfigured,
                explanationLlmEnabled = _configuration.GetValue<bool?>("Advisor:ExplanationLlmEnabled") ?? false,
                deterministicTemplatesOnly = !(_configuration.GetValue<bool?>("Advisor:ExplanationLlmEnabled") ?? false),
                sensorApiKeyConfigured
            },
            dataFoundation,
            featureSnapshotSummary,
            productBenchmarkSummary,
            liveWindowSummary,
            deviationSummary,
            rootCauseSummary,
            recommendationSummary,
            workflowAuditSummary,
            workflowAuditPolicy = _workflow.GetWorkflowAuditPolicySummary(),
            pilotSummary,
            pilotPolicy = _pilot.GetPilotPolicySummary(),
            productionGovernanceSummary = governanceSummary,
            cohortFlowSummary,
            productionGovernancePolicy = _governance.GetReleaseGovernancePolicySummary(),
            dataContract = BuildDataContractPolicy(),
            productionAiPolicy = new
            {
                evidenceFirst = true,
                deterministicRecommendations = true,
                explanationLlmAllowedOnlyForFutureWording = true,
                explanationLlmOnControlPath = false,
                machineControlAllowed = false,
                humanAuthorityRequired = true,
                failedLanguageValidationFallback = "NeedsMoreEvidence inspect-only guidance",
                mandatoryBackgroundPrompt = "You are a bakery production decision-support assistant. Use only database evidence, benchmarks, process limits, and approved templates. Do not claim certainty. Do not invent missing material, operator, PLC, SCADA, HMI, or equipment-fault facts. Do not instruct automatic machine-control actions. If evidence is weak, say it is not reliable enough and recommend inspection or data review only."
            },
            promptAndTerminologyPolicy = _recommendations.GetPromptAndTerminologyPolicySummary(),
            advisoryOnlyBoundary = "The AI Advisor reads production data, writes AI analysis records, and provides text-based insight only. It has no rights or endpoints to modify machines or equipment settings.",
            nextSteps = new[]
            {
                "Production release governance: keep Advisor:Enabled=false until sign-off by engineering, production, QA, safety, and IT/security is recorded; runbook and rollback plan are approved; frontend and backend builds are verified; and monitoring gates pass."
            }
        });
    }

    [HttpPost("cohorts/latest-20m")]
    public async Task<IActionResult> CreateLatestCohort([FromBody] AICohortReviewRequest req, CancellationToken ct)
    {
        // Backward-compatible route. The configured cohort base is now 10 minutes.
        return Ok(await _cohortFlow.CreateOrUpdateLatest20Async(req with { NowUtc = null }, ct));
    }

    [HttpPost("learning/cohorts/latest-10m")]
    public async Task<IActionResult> AnalyzeLatest10MinuteLearningCohort([FromBody] AILearningCohortRequest? req, CancellationToken ct)
    {
        return Ok(await _featureVectorCohorts.AnalyzeLatest10MinuteCohortAsync(req ?? new AILearningCohortRequest(), ct));
    }

    [HttpPost("learning/cohorts/update-completed")]
    public async Task<IActionResult> UpdateCompletedLearningCohorts([FromBody] AILearningCohortRequest? req, CancellationToken ct)
    {
        return Ok(await _featureVectorCohorts.UpdateCompletedCohortsAsync(req ?? new AILearningCohortRequest(), ct));
    }

    [HttpGet("learning/latest")]
    public async Task<IActionResult> LatestLearningCohort(CancellationToken ct)
    {
        return Ok(await _featureVectorCohorts.GetLatestAsync(ct));
    }

    [HttpPost("learning/baseline/compare")]
    public async Task<IActionResult> CompareLearningCohortWithBaseline([FromBody] AIComparableHistoryRequest? req, CancellationToken ct)
    {
        return Ok(await _historicalLearning.CompareWithBestHistoricalBaselineAsync(req ?? new AIComparableHistoryRequest(), ct));
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("learning/sensitivity/recompute")]
    public async Task<IActionResult> RecomputeLearningSensitivity([FromQuery] Guid? productId, CancellationToken ct)
    {
        return Ok(await _historicalLearning.RecomputeSensitivityModelsAsync(productId, ct));
    }

    [HttpPost("learning/recommendations/generate")]
    public async Task<IActionResult> GenerateNumericLearningRecommendation([FromBody] AINumericRecommendationRequest? req, CancellationToken ct)
    {
        return Ok(await _numericRecommendations.GenerateAsync(req ?? new AINumericRecommendationRequest(), ct));
    }

    [HttpPost("learning/recommendations/{candidateId:guid}/simulate")]
    public async Task<IActionResult> SimulateNumericLearningRecommendation(Guid candidateId, CancellationToken ct)
    {
        return Ok(await _numericRecommendations.SimulateAsync(candidateId, ct));
    }

    [HttpPost("learning/recommendations/verify")]
    public async Task<IActionResult> VerifyNumericLearningRecommendation([FromBody] AIVerificationRequest req, CancellationToken ct)
    {
        return Ok(await _numericRecommendations.VerifyAsync(req, ct));
    }

    [HttpGet("learning/llama/status")]
    public IActionResult LlamaLearningStatus()
    {
        return Ok(_llamaReasoning.GetStatus());
    }

    [HttpPost("learning/reasoning/generate")]
    [EnableRateLimiting("LlamaReasoningCalls")]
    public async Task<IActionResult> GenerateLlamaLearningReasoning([FromBody] AILlamaReasoningRequest? req, CancellationToken ct)
    {
        return Ok(await _llamaReasoning.GenerateReasoningAsync(req ?? new AILlamaReasoningRequest(), ct));
    }

    [HttpGet("learning/reasoning/latest")]
    public async Task<IActionResult> LatestLlamaLearningReasoning([FromQuery] Guid? cohortId, CancellationToken ct)
    {
        return Ok(await _llamaReasoning.GetLatestReasoningAsync(cohortId, ct));
    }

    [HttpGet("learning/reasoning/latest/audit")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> LatestLlamaLearningReasoningAudit([FromQuery] Guid? cohortId, CancellationToken ct)
    {
        return Ok(await _llamaReasoning.GetLatestReasoningAuditAsync(cohortId, ct));
    }

    [HttpGet("learning/evidence-governance/latest")]
    public async Task<IActionResult> LatestAiEvidenceGovernance([FromQuery] Guid? cohortId, CancellationToken ct)
    {
        return Ok(await _llamaReasoning.GetEvidenceGovernanceAsync(cohortId, ct));
    }

    [HttpPost("learning/reasoning/{traceId:guid}/approve-evidence-summary")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> ApproveLlmEvidenceSummary(Guid traceId, [FromBody] ApproveLlmEvidenceSummaryRequest? req, CancellationToken ct)
    {
        var approvedBy = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "admin";
        return Ok(await _llamaReasoning.ApproveLlmEvidenceSummaryAsync(traceId, approvedBy, req?.Reason, ct));
    }


    [HttpGet("bi/summary")]
    public async Task<IActionResult> BiSummary(CancellationToken ct)
    {
        var since = DateTime.UtcNow.AddDays(-30);

        var noAdviceReasons = await _db.AIFineTuneRecommendations.AsNoTracking()
            .Where(x => !x.AdviceAvailable && x.RecommendationCreatedAtUtc >= since)
            .GroupBy(x => x.NoAdviceReason ?? "unknown")
            .Select(g => new { reason = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToListAsync(ct);

        var recommendationOutcomesRaw = await _db.AIRecommendations.AsNoTracking()
            .Where(x => x.RecommendationCreatedAtUtc >= since)
            .GroupBy(x => x.Status)
            .Select(g => new { status = g.Key, count = g.Count() })
            .ToListAsync(ct);
        var recommendationOutcomes = recommendationOutcomesRaw
            .Select(x => new { status = x.status.ToString(), x.count })
            .OrderByDescending(x => x.count)
            .ToList();

        var rejectedCount = recommendationOutcomesRaw.Where(x => x.status == AIRecommendationStatus.Rejected).Sum(x => x.count);
        var reviewedCount = recommendationOutcomesRaw.Where(x => x.status == AIRecommendationStatus.Approved || x.status == AIRecommendationStatus.Rejected || x.status == AIRecommendationStatus.Implemented || x.status == AIRecommendationStatus.Closed).Sum(x => x.count);
        decimal? rejectedRecommendationRate = reviewedCount == 0 ? null : Math.Round(rejectedCount / (decimal)reviewedCount, 4);

        var falsePositiveFeedback = await _db.AIRecommendationFeedback.AsNoTracking()
            .Where(x => x.FeedbackAtUtc >= since &&
                (((x.FeedbackType ?? "").ToLower().Contains("false positive")) ||
                 ((x.RejectedReason ?? "").ToLower().Contains("false positive")) ||
                 ((x.ManagerOperatorComment ?? "").ToLower().Contains("false positive")) ||
                 ((x.FeedbackType ?? "").ToLower().Contains("noise")) ||
                 ((x.RejectedReason ?? "").ToLower().Contains("noise")) ||
                 ((x.ManagerOperatorComment ?? "").ToLower().Contains("noise"))))
            .CountAsync(ct);

        var cohortLoss = await _db.AICohortFlowWindows.AsNoTracking()
            .Where(x => x.BucketEndUtc >= since)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                cohortCount = g.Count(),
                manualSortLossProducts = g.Sum(x => x.ManualSortLossEstimate ?? 0),
                packagingGiveawayKg = g.Sum(x => x.GiveawayKg ?? 0m),
                packagingGiveawayValue = g.Sum(x => x.GiveawayValue ?? 0m),
                underweightFullBoxLossKg = g.Sum(x => x.UnderweightFullBoxLossKg ?? 0m),
                underweightFullBoxLossValue = g.Sum(x => x.UnderweightFullBoxLossValue ?? 0m),
                discardedOrKnownPackagingLossValue = g.Sum(x => x.KnownPackagingLossValue ?? 0m)
            })
            .FirstOrDefaultAsync(ct);

        var dataQualityIssues = await _db.AIDataQualityIssues.AsNoTracking()
            .Where(x => x.ObservedAtUtc >= since)
            .GroupBy(x => x.IssueCode)
            .Select(g => new { issueCode = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .Take(20)
            .ToListAsync(ct);

        var processTelemetryOutOfRangeByStage = await _db.AICohortFlowWindows.AsNoTracking()
            .Where(x => x.BucketEndUtc >= since && x.DominantProblemCode == "PROCESS_TELEMETRY_OUT_OF_RANGE")
            .GroupBy(x => x.DominantProblemSummary ?? "Process/environment telemetry out of range")
            .Select(g => new { stageOrSummary = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToListAsync(ct);

        var dominantPriorities = await _db.AICohortFlowWindows.AsNoTracking()
            .Where(x => x.BucketEndUtc >= since)
            .GroupBy(x => x.DominantPriority ?? x.DominantProblemCode ?? "unknown")
            .Select(g => new { priority = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .Take(20)
            .ToListAsync(ct);

        var dominantRootCausesRaw = await _db.AIRootCauseCandidates.AsNoTracking()
            .Where(x => !x.IsSuperseded && x.CreatedAtUtc >= since)
            .GroupBy(x => x.Category)
            .Select(g => new { category = g.Key, count = g.Count() })
            .ToListAsync(ct);
        var dominantRootCauses = dominantRootCausesRaw
            .Select(x => new { category = x.category.ToString(), x.count })
            .OrderByDescending(x => x.count)
            .ToList();

        return Ok(new
        {
            generatedAtUtc = DateTime.UtcNow,
            period = new { sinceUtc = since, days = 30 },
            noAdviceReasons,
            recommendationOutcomes,
            falsePositiveAndRejectedRates = new { reviewedCount, rejectedCount, rejectedRecommendationRate, falsePositiveFeedbackCount = falsePositiveFeedback },
            losses = cohortLoss ?? new { cohortCount = 0, manualSortLossProducts = 0, packagingGiveawayKg = 0m, packagingGiveawayValue = 0m, underweightFullBoxLossKg = 0m, underweightFullBoxLossValue = 0m, discardedOrKnownPackagingLossValue = 0m },
            dataQualityIssues,
            processTelemetryOutOfRangeByStage,
            dominantPriorities,
            dominantRootCauses,
            policy = new
            {
                advisoryOnly = true,
                noMachineControl = true,
                lineModel = "P1 defines the 10-minute cohort; P2 is strict one-to-one by sequence; VIS/P3/packaging are product-flow/count-time aligned, not identity tracked; packaging is derived from P3Count and ProductsPerBox."
            }
        });
    }

    [HttpGet("cohorts/summary")]
    public async Task<IActionResult> CohortSummary(CancellationToken ct)
    {
        return Ok(await SafeSummaryAsync("cohortFlowSummary", () => _cohortFlow.GetSummaryAsync(ct)));
    }

    [HttpPost("cohorts/refresh-mature")]
    public async Task<IActionResult> RefreshMatureCohorts([FromBody] AICohortMatureRefreshRequest? req, CancellationToken ct)
    {
        var safeReq = (req ?? new AICohortMatureRefreshRequest()) with { NowUtc = null };
        return Ok(await _cohortFlow.RefreshPartialCohortsAsync(safeReq, ct));
    }

    [HttpGet("cohorts/history")]
    public async Task<IActionResult> CohortHistory([FromQuery] Guid? runId, [FromQuery] Guid? productId, [FromQuery] int maxResults = 50, CancellationToken ct = default)
    {
        return Ok(await _cohortFlow.GetHistoryAsync(new AICohortHistoryRequest(runId, productId, maxResults), ct));
    }

    [HttpPost("fine-tune/review")]
    public async Task<IActionResult> FineTuneReview([FromBody] AIFineTuneReviewRequest req, CancellationToken ct)
    {
        // Step 3 hardening: review is intentionally side-effect-light.
        // It must not silently refresh cohort windows; operators can explicitly call
        // POST /ai-advisor/cohorts/refresh-mature before requesting advice.
        return Ok(await _fineTune.ReviewAsync(req with { NowUtc = null }, ct));
    }

    [HttpPost("fine-tune/advice")]
    public async Task<IActionResult> FineTuneAdvice([FromBody] AIFineTuneReviewRequest req, CancellationToken ct)
    {
        // Step 3 hardening: advice creation must be based on the currently visible
        // AI cohort evidence. It does not trigger hidden refresh/recalculation.
        return Ok(await _fineTune.CreateAdviceAsync(req with { NowUtc = null }, ct));
    }

    [HttpGet("fine-tune/history")]
    public async Task<IActionResult> FineTuneHistory([FromQuery] Guid? runId, [FromQuery] Guid? productId, [FromQuery] int maxResults = 50, CancellationToken ct = default)
    {
        return Ok(await _fineTune.GetHistoryAsync(new AICohortHistoryRequest(runId, productId, maxResults), ct));
    }

    [HttpGet("fine-tune/no-advice-analytics")]
    public async Task<IActionResult> FineTuneNoAdviceAnalytics([FromQuery] Guid? runId, [FromQuery] Guid? productId, [FromQuery] int maxResults = 250, CancellationToken ct = default)
    {
        return Ok(await _fineTune.GetNoAdviceAnalyticsAsync(new AICohortHistoryRequest(runId, productId, maxResults), ct));
    }

    [HttpGet("features/summary")]
    public async Task<IActionResult> FeatureSnapshotSummary(CancellationToken ct)
    {
        return Ok(await SafeSummaryAsync("featureSnapshotSummary", () => _runFeatureSnapshots.GetSummaryAsync(ct)));
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("recalculate/features")]
    public async Task<IActionResult> RecalculateRunFeatures([FromBody] RecalculateRunFeaturesRequest req, CancellationToken ct)
    {
        var result = await _runFeatureSnapshots.RecalculateAsync(new AIRunFeatureSnapshotService.RecalculateRequest(
            req.RunId,
            req.ProductId,
            req.FromUtc,
            req.ToUtc,
            req.Force,
            req.MaxRuns), ct);

        return Ok(result);
    }

    [HttpGet("benchmarks/summary")]
    public async Task<IActionResult> BenchmarkSummary(CancellationToken ct)
    {
        return Ok(await SafeSummaryAsync("productBenchmarkSummary", () => _productBenchmarks.GetSummaryAsync(ct)));
    }

    [HttpGet("benchmarks")]
    public async Task<IActionResult> CurrentBenchmarks([FromQuery] Guid? productId, [FromQuery] string? metricCode, [FromQuery] int maxResults = 250, CancellationToken ct = default)
    {
        return Ok(await _productBenchmarks.GetCurrentBenchmarksAsync(productId, metricCode, maxResults, ct));
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("recalculate/benchmarks")]
    public async Task<IActionResult> RecalculateBenchmarks([FromBody] RecalculateBenchmarksRequest req, CancellationToken ct)
    {
        // Demo/pilot usability guard: benchmarks are derived from AI_RunFeatureSnapshots.
        // If the user clicks "Recalculate benchmarks" before creating snapshots, create
        // the missing historical snapshots first, then calculate benchmarks in the same request.
        // This keeps the backend contract truthful while making the UI workflow harder to misuse.
        var snapshotQuery = _db.AIRunFeatureSnapshots.AsNoTracking();
        if (req.ProductId is not null)
            snapshotQuery = snapshotQuery.Where(x => x.ProductId == req.ProductId.Value);
        if (req.FromUtc is not null)
            snapshotQuery = snapshotQuery.Where(x => x.RunStartUtc >= req.FromUtc.Value);
        if (req.ToUtc is not null)
            snapshotQuery = snapshotQuery.Where(x => x.RunStartUtc <= req.ToUtc.Value);

        var gatePolicy = _productBenchmarks.GetQualityGatePolicy();
        var minSnapshotCompleteness = gatePolicy.MinSnapshotDataCompleteness;
        var matchingSnapshotCount = await snapshotQuery.CountAsync(ct);
        var usableSnapshotCount = await snapshotQuery
            .CountAsync(x => x.DataCompletenessScore >= minSnapshotCompleteness, ct);

        AIRunFeatureSnapshotService.RecalculateResult? featureSnapshotPreparation = null;

        // Step 1 fix: benchmark recalculation must be self-healing.
        // Before this change, existing low-quality snapshots blocked automatic snapshot preparation.
        // Now the benchmark request prepares/rebuilds historical snapshots when there are no usable inputs.
        if (req.Force || usableSnapshotCount == 0)
        {
            featureSnapshotPreparation = await _runFeatureSnapshots.RecalculateAsync(new AIRunFeatureSnapshotService.RecalculateRequest(
                RunId: null,
                ProductId: req.ProductId,
                FromUtc: req.FromUtc,
                ToUtc: req.ToUtc,
                Force: req.Force || matchingSnapshotCount > 0,
                MaxRuns: Math.Max(250, req.MaxProducts * 100)), ct);
        }

        var result = await _productBenchmarks.RecalculateAsync(new AIProductBenchmarkService.RecalculateRequest(
            req.ProductId,
            req.FromUtc,
            req.ToUtc,
            req.Force,
            req.MaxProducts), ct);

        var explanation = result.BenchmarksCreated > 0
            ? "Benchmarks recalculated successfully."
            : featureSnapshotPreparation is not null && featureSnapshotPreparation.CreatedSnapshots + featureSnapshotPreparation.UpdatedSnapshots > 0
                ? "Historical snapshots were prepared first, but benchmark creation still found no metric with enough usable samples."
                : usableSnapshotCount == 0
                    ? "No usable historical snapshots were found for benchmark calculation."
                    : "No benchmarks were created. Review benchmark sample-count and data-quality gates.";

        return Ok(new
        {
            result.ProductsRequested,
            result.ProductsProcessed,
            result.BenchmarksCreated,
            result.BenchmarksExpired,
            result.ProductsSkipped,
            result.GeneratedAtUtc,
            result.Products,
            featureSnapshotPreparation = featureSnapshotPreparation is null ? null : new
            {
                featureSnapshotPreparation.RequestedRuns,
                featureSnapshotPreparation.ProcessedRuns,
                featureSnapshotPreparation.CreatedSnapshots,
                featureSnapshotPreparation.UpdatedSnapshots,
                featureSnapshotPreparation.SkippedRuns,
                featureSnapshotPreparation.DataQualityIssues,
                featureSnapshotPreparation.GeneratedAtUtc
            },
            message = explanation
        });
    }

    [HttpGet("live/summary")]
    public async Task<IActionResult> LiveWindowSummary(CancellationToken ct)
    {
        return Ok(await SafeSummaryAsync("liveWindowSummary", () => _liveWindows.GetSummaryAsync(ct)));
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("live/windows/latest")]
    public async Task<IActionResult> CreateLatestLiveWindow([FromBody] CreateLiveWindowRequest req, CancellationToken ct)
    {
        var result = await _liveWindows.CreateLatestWindowAsync(new AILiveFeatureWindowService.CreateWindowRequest(
            req.RunId,
            req.WindowStartUtc,
            req.WindowEndUtc,
            req.Force), ct);

        return Ok(result);
    }

    [HttpGet("deviations/summary")]
    public async Task<IActionResult> DeviationSummary(CancellationToken ct)
    {
        return Ok(await SafeSummaryAsync("deviationSummary", () => _deviationMonitor.GetSummaryAsync(ct)));
    }

    [HttpGet("deviations")]
    public async Task<IActionResult> CurrentDeviations([FromQuery] Guid? runId, [FromQuery] string? status = "Open", [FromQuery] int maxResults = 100, CancellationToken ct = default)
    {
        IQueryable<Bakery.Api.Models.AIDeviationEvent> query = _db.AIDeviationEvents.AsNoTracking();
        if (runId is not null) query = query.Where(x => x.RunId == runId.Value);
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<Bakery.Api.Models.AIDeviationStatus>(status, true, out var parsedStatus))
            query = query.Where(x => x.Status == parsedStatus);

        var rawRows = await query
            .OrderByDescending(x => x.DetectedAtUtc)
            .Take(Math.Clamp(maxResults, 1, 100))
            .Select(x => new
            {
                x.Id,
                x.RunId,
                x.ProductId,
                x.LiveWindowFeatureId,
                x.ProductBenchmarkId,
                x.MetricCode,
                x.ActualValue,
                x.ExpectedValue,
                x.BenchmarkMedian,
                x.BenchmarkP25,
                x.BenchmarkP75,
                x.DeviationValue,
                x.DeviationPercent,
                x.Direction,
                x.Severity,
                x.Status,
                x.ConfidenceScore,
                x.DetectionReason,
                x.EvidenceJson,
                x.DedupeKey,
                x.DetectedAtUtc
            })
            .ToListAsync(ct);

        var rows = rawRows.Select(x => new
        {
            x.Id,
            x.RunId,
            x.ProductId,
            x.LiveWindowFeatureId,
            x.ProductBenchmarkId,
            x.MetricCode,
            x.ActualValue,
            x.ExpectedValue,
            x.BenchmarkMedian,
            x.BenchmarkP25,
            x.BenchmarkP75,
            x.DeviationValue,
            x.DeviationPercent,
            x.Direction,
            severity = x.Severity.ToString(),
            status = x.Status.ToString(),
            x.ConfidenceScore,
            x.DetectionReason,
            x.EvidenceJson,
            x.DedupeKey,
            x.DetectedAtUtc
        }).ToList();

        return Ok(new { rows, generatedAtUtc = DateTime.UtcNow });
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("detect-deviations")]
    public async Task<IActionResult> DetectDeviations([FromBody] DetectDeviationsRequest req, CancellationToken ct)
    {
        var result = await _deviationMonitor.DetectLatestAsync(new AILiveDeviationMonitorService.DetectRequest(
            req.RunId,
            req.LiveWindowFeatureId,
            req.CreateWindowIfMissing,
            req.Force), ct);

        return Ok(result);
    }


    [HttpGet("root-causes/summary")]
    public async Task<IActionResult> RootCauseSummary(CancellationToken ct)
    {
        return Ok(await SafeSummaryAsync("rootCauseSummary", () => _rootCauseScoring.GetSummaryAsync(ct)));
    }

    [HttpGet("root-causes")]
    public async Task<IActionResult> CurrentRootCauses([FromQuery] Guid? deviationEventId, [FromQuery] Guid? runId, [FromQuery] int maxResults = 100, CancellationToken ct = default)
    {
        IQueryable<Bakery.Api.Models.AIRootCauseCandidate> query = _db.AIRootCauseCandidates
            .AsNoTracking()
            .Include(x => x.DeviationEvent);

        if (deviationEventId is not null)
            query = query.Where(x => x.DeviationEventId == deviationEventId.Value);
        if (runId is not null)
            query = query.Where(x => x.DeviationEvent != null && x.DeviationEvent.RunId == runId.Value);

        var rawRows = await query
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenBy(x => x.Rank)
            .Take(Math.Clamp(maxResults, 1, 100))
            .Select(x => new
            {
                x.Id,
                x.DeviationEventId,
                runId = x.DeviationEvent == null ? (Guid?)null : x.DeviationEvent.RunId,
                metricCode = x.DeviationEvent == null ? null : x.DeviationEvent.MetricCode,
                x.Category,
                x.CauseCode,
                x.CauseTitle,
                x.Rank,
                x.ContributionScore,
                x.ConfidenceScore,
                x.ConfidenceLevel,
                x.RecommendedActionType,
                x.EvidenceJson,
                x.CreatedAtUtc
            })
            .ToListAsync(ct);

        var rows = rawRows.Select(x => new
        {
            x.Id,
            x.DeviationEventId,
            x.runId,
            x.metricCode,
            category = x.Category.ToString(),
            x.CauseCode,
            x.CauseTitle,
            x.Rank,
            x.ContributionScore,
            x.ConfidenceScore,
            confidenceLevel = x.ConfidenceLevel.ToString(),
            recommendedActionType = x.RecommendedActionType == null ? null : x.RecommendedActionType.ToString(),
            x.EvidenceJson,
            x.CreatedAtUtc
        }).ToList();

        return Ok(new
        {
            rows,
            advisoryOnly = true,
            safetyBoundary = "Root causes are text/evidence records only. The AI Advisor cannot modify machines or production equipment.",
            generatedAtUtc = DateTime.UtcNow
        });
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("score-root-causes")]
    public async Task<IActionResult> ScoreRootCauses([FromBody] ScoreRootCausesRequest req, CancellationToken ct)
    {
        var result = await _rootCauseScoring.ScoreAsync(new AIRootCauseScoringService.ScoreRequest(
            req.DeviationEventId,
            req.RunId,
            req.Force,
            req.MaxDeviations), ct);

        return Ok(result);
    }


    [HttpGet("recommendations/summary")]
    public async Task<IActionResult> RecommendationSummary(CancellationToken ct)
    {
        return Ok(await SafeSummaryAsync("recommendationSummary", () => _recommendations.GetSummaryAsync(ct)));
    }

    [HttpGet("workflow/audit-summary")]
    public async Task<IActionResult> WorkflowAuditSummary(CancellationToken ct)
    {
        return Ok(await SafeSummaryAsync("workflowAuditSummary", () => _workflow.GetWorkflowAuditSummaryAsync(ct)));
    }

    [HttpGet("pilot/summary")]
    public async Task<IActionResult> PilotSummary(CancellationToken ct)
    {
        return Ok(await SafeSummaryAsync("pilotSummary", () => _pilot.GetSummaryAsync(ct)));
    }

    [HttpGet("governance/summary")]
    public async Task<IActionResult> ProductionGovernanceSummary(CancellationToken ct)
    {
        return Ok(await SafeSummaryAsync("productionGovernanceSummary", () => _governance.GetSummaryAsync(ct)));
    }



    [HttpGet("governance/signoffs")]
    public async Task<IActionResult> GovernanceSignoffs([FromQuery] string? releaseVersion = null, CancellationToken ct = default)
    {
        var version = string.IsNullOrWhiteSpace(releaseVersion)
            ? (_configuration.GetValue<string>("Advisor:ProductionReleaseVersion") ?? "current")
            : releaseVersion.Trim();
        var rows = await _signoffs.GetLatestSignoffsAsync(version, ct);
        return Ok(new
        {
            releaseVersion = version,
            items = rows,
            note = "Database sign-offs are the primary governance evidence. Configuration sign-off flags are emergency override evidence only."
        });
    }

    [HttpPost("governance/signoffs")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> RecordGovernanceSignoff([FromBody] GovernanceSignoffRequest req, CancellationToken ct)
    {
        if (req is null || string.IsNullOrWhiteSpace(req.Role))
            return BadRequest(new { error = "role_required" });

        var version = string.IsNullOrWhiteSpace(req.ReleaseVersion)
            ? (_configuration.GetValue<string>("Advisor:ProductionReleaseVersion") ?? "current")
            : req.ReleaseVersion.Trim();
        var actor = Actor();
        var signoff = await _signoffs.RecordAsync(version, req.Role, actor, req.Comment, req.EvidenceUri, ct);
        return Ok(new
        {
            signoff.Id,
            signoff.ReleaseVersion,
            signoff.Role,
            signoff.ApprovedBy,
            signoff.ApprovedAtUtc,
            signoff.Comment,
            signoff.EvidenceUri,
            signoff.ApprovalHash,
            safetyBoundary = "This records human release approval only. It does not enable machine control, modify recipes, or change production equipment."
        });
    }

    [HttpPost("governance/signoffs/{role}/revoke")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> RevokeGovernanceSignoff([FromRoute] string role, [FromBody] GovernanceRevokeRequest req, CancellationToken ct)
    {
        var version = string.IsNullOrWhiteSpace(req?.ReleaseVersion)
            ? (_configuration.GetValue<string>("Advisor:ProductionReleaseVersion") ?? "current")
            : req!.ReleaseVersion!.Trim();
        var revoked = await _signoffs.RevokeAsync(version, role, Actor(), req?.Comment, ct);
        if (!revoked) return NotFound(new { error = "active_signoff_not_found", role, releaseVersion = version });
        return Ok(new { revoked = true, role, releaseVersion = version, revokedAtUtc = DateTime.UtcNow });
    }

    [HttpGet("recommendations")]
    public async Task<IActionResult> CurrentRecommendations([FromQuery] Guid? runId, [FromQuery] string? status = null, [FromQuery] int maxResults = 100, CancellationToken ct = default)
    {
        IQueryable<Bakery.Api.Models.AIRecommendation> query = _db.AIRecommendations.AsNoTracking();
        if (runId is not null) query = query.Where(x => x.RunId == runId.Value);
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<Bakery.Api.Models.AIRecommendationStatus>(status, true, out var parsedStatus))
            query = query.Where(x => x.Status == parsedStatus);

        var rawRows = await query
            .OrderByDescending(x => x.RecommendationCreatedAtUtc)
            .Take(Math.Clamp(maxResults, 1, 100))
            .Select(x => new
            {
                x.Id,
                x.DeviationEventId,
                x.RunId,
                x.ProductId,
                x.Title,
                x.Summary,
                x.RecommendedAction,
                x.ExpectedImpact,
                x.FollowUpKpi,
                x.ActionType,
                x.RiskLevel,
                x.ConfidenceScore,
                x.ConfidenceLevel,
                x.ApprovalRequired,
                x.Status,
                x.EvidenceJson,
                x.StructuredActionsJson,
                x.SafetyNotes,
                x.RecommendationCreatedAtUtc,
                x.AcknowledgedAtUtc,
                x.ApprovedAtUtc,
                x.RejectedAtUtc,
                x.ImplementedAtUtc,
                x.ClosedAtUtc
            })
            .ToListAsync(ct);

        var rows = rawRows.Select(x => new
        {
            x.Id,
            x.DeviationEventId,
            x.RunId,
            x.ProductId,
            x.Title,
            x.Summary,
            x.RecommendedAction,
            x.ExpectedImpact,
            x.FollowUpKpi,
            actionType = x.ActionType.ToString(),
            riskLevel = x.RiskLevel.ToString(),
            x.ConfidenceScore,
            confidenceLevel = x.ConfidenceLevel.ToString(),
            x.ApprovalRequired,
            status = x.Status.ToString(),
            x.EvidenceJson,
            x.StructuredActionsJson,
            x.SafetyNotes,
            x.RecommendationCreatedAtUtc,
            x.AcknowledgedAtUtc,
            x.ApprovedAtUtc,
            x.RejectedAtUtc,
            x.ImplementedAtUtc,
            x.ClosedAtUtc
        }).ToList();

        return Ok(new
        {
            rows,
            advisoryOnly = true,
            safetyBoundary = "Recommendations are text-only decision support. The AI Advisor cannot modify machines, equipment settings, PLCs, SCADA, recipes, or production records.",
            generatedAtUtc = DateTime.UtcNow
        });
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("generate-recommendations")]
    public async Task<IActionResult> GenerateRecommendations([FromBody] GenerateRecommendationsRequest req, CancellationToken ct)
    {
        var maxDeviations = Math.Clamp(req.MaxDeviations <= 0 ? 150 : req.MaxDeviations, 1, 250);

        // Step 6.4: advice is for the active production run by default.
        // This prevents the Advisor from mixing multiple products in one production view.
        var activeRunId = req.RunId;
        if (activeRunId is null && req.DeviationEventId is null)
        {
            activeRunId = await _db.Runs.AsNoTracking()
                .Where(x => x.Status == Bakery.Api.Models.RunStatus.Running || x.Status == Bakery.Api.Models.RunStatus.Stopped || x.Status == Bakery.Api.Models.RunStatus.Draining)
                .OrderByDescending(x => x.StartUtc)
                .Select(x => (Guid?)x.Id)
                .FirstOrDefaultAsync(ct);
        }

        // Demo/operator behaviour: one button should create advice, not require the user
        // to know the internal order. Exact advice depends on root-cause candidates,
        // so refresh those first when the user presses Create advice.
        var rootCauseResult = await _rootCauseScoring.ScoreAsync(new AIRootCauseScoringService.ScoreRequest(
            req.DeviationEventId,
            activeRunId,
            Force: req.Force,
            MaxDeviations: maxDeviations), ct);

        var result = await _recommendations.GenerateAsync(new AIRecommendationService.GenerateRequest(
            req.DeviationEventId,
            activeRunId,
            req.Force,
            maxDeviations), ct);

        var exactAdviceCreated = result.Recommendations.Count(x =>
            !string.Equals(x.ActionType, AIActionType.InspectOnly.ToString(), StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(x.ReliabilityStatus, "NeedsMoreEvidence", StringComparison.OrdinalIgnoreCase) &&
            !x.Status.Contains("needs_more_evidence", StringComparison.OrdinalIgnoreCase));
        var missingRootCauseSignals = result.Recommendations.Count(x =>
            string.Equals(x.Status, "skipped_missing_root_cause", StringComparison.OrdinalIgnoreCase));
        var blockedSignals = Math.Max(0, result.Recommendations.Count - exactAdviceCreated);
        var message = exactAdviceCreated > 0
            ? $"{exactAdviceCreated} exact practical advice item(s) created and saved to history."
            : result.DeviationsRequested == 0
                ? "No exact advice was created because there are no open signals for the active production run."
                : missingRootCauseSignals > 0
                    ? "No exact advice was created because the current signals do not have scored root-cause evidence yet. The page now shows this reason instead of staying silent."
                    : "No exact advice was created. The Advisor checked the signals, but no exact professional measure passed the gate. Generic advice remains hidden.";

        return Ok(new
        {
            result.DeviationsRequested,
            result.DeviationsProcessed,
            result.RecommendationsCreated,
            exactAdviceCreated,
            blockedSignals,
            missingRootCauseSignals,
            result.DeviationsSkipped,
            result.GeneratedAtUtc,
            result.Recommendations,
            activeRunId,
            historyKept = true,
            rootCauseCandidatesCreated = rootCauseResult.CandidatesCreated,
            rootCauseDeviationsProcessed = rootCauseResult.DeviationsProcessed,
            message
        });
    }


    [HttpGet("recommendations/{id:guid}")]
    public async Task<IActionResult> RecommendationDetail(Guid id, CancellationToken ct)
    {
        var rec = await _db.AIRecommendations
            .AsNoTracking()
            .Include(x => x.DeviationEvent)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (rec is null) return NotFound(new { message = "Recommendation was not found.", id });

        var feedback = await _db.AIRecommendationFeedback.AsNoTracking()
            .Where(x => x.RecommendationId == id)
            .OrderByDescending(x => x.FeedbackAtUtc)
            .Select(x => new
            {
                x.Id,
                x.Accepted,
                x.ActionImplemented,
                x.FeedbackType,
                x.SpecialistRole,
                x.FeedbackOutcome,
                x.RejectedReason,
                x.ResultAfterAction,
                x.ManagerOperatorComment,
                x.OutcomeMetricCode,
                x.ValueBefore,
                x.ValueAfter,
                x.OutcomeSuccess,
                x.StoredForLearning,
                x.UserEmail,
                x.FeedbackAtUtc
            })
            .ToListAsync(ct);

        var outcomes = await _db.AIRecommendationOutcomes.AsNoTracking()
            .Where(x => x.RecommendationId == id)
            .OrderByDescending(x => x.MeasuredAtUtc)
            .Select(x => new
            {
                x.Id,
                x.MetricCode,
                x.MetricBefore,
                x.MetricAfter,
                x.Delta,
                x.MeasuredWindowMinutes,
                x.Successful,
                x.Comment,
                x.MeasuredAtUtc
            })
            .ToListAsync(ct);

        var workflowAudit = await _db.AIRecommendationWorkflowAudits.AsNoTracking()
            .Where(x => x.RecommendationId == id)
            .OrderByDescending(x => x.TransitionedAtUtc)
            .Select(x => new
            {
                x.Id,
                x.TransitionType,
                x.PreviousStatus,
                x.NewStatus,
                x.Actor,
                x.TransitionedAtUtc,
                x.PolicyDecision,
                x.ExternalManualActionOnly,
                x.AdvisoryOnly,
                x.MachineControlAllowed,
                x.ActorComment,
                x.RejectedReason,
                x.ResultAfterExternalAction
            })
            .ToListAsync(ct);

        return Ok(new
        {
            rec.Id,
            rec.DeviationEventId,
            rec.RunId,
            rec.ProductId,
            rec.Title,
            rec.Summary,
            rec.RecommendedAction,
            rec.ExpectedImpact,
            rec.FollowUpKpi,
            actionType = rec.ActionType.ToString(),
            riskLevel = rec.RiskLevel.ToString(),
            rec.ConfidenceScore,
            confidenceLevel = rec.ConfidenceLevel.ToString(),
            trustRate = rec.TrustRate > 0 ? rec.TrustRate : Math.Round(Math.Clamp(rec.ConfidenceScore, 0m, 1m) * 100m, 0),
            trustLabel = string.IsNullOrWhiteSpace(rec.TrustLabel) ? (rec.ConfidenceLevel == AIConfidenceLevel.High && rec.ConfidenceScore >= 0.70m ? "High trust" : rec.ConfidenceLevel == AIConfidenceLevel.Medium && rec.ConfidenceScore >= 0.45m ? "Medium trust" : "Low trust") : rec.TrustLabel,
            trustExplanation = string.IsNullOrWhiteSpace(rec.TrustExplanation) ? $"Trust rate {Math.Round(Math.Clamp(rec.ConfidenceScore, 0m, 1m) * 100m, 0):0}%. This is an evidence-confidence score, not a guaranteed probability of success." : rec.TrustExplanation,
            rec.PracticalAdviceAvailable,
            rec.FeedbackAllowed,
            rec.PracticalAdviceReason,
            rec.PracticalMeasureJson,
            rec.SuggestedParameter,
            rec.CurrentValue,
            rec.TargetValue,
            rec.MinAllowedValue,
            rec.MaxAllowedValue,
            rec.MeasureUnit,
            rec.ApprovalRequired,
            status = rec.Status.ToString(),
            rec.EvidenceJson,
            rec.StructuredActionsJson,
            rec.SafetyNotes,
            rec.RejectedReason,
            rec.RecommendationCreatedAtUtc,
            rec.AcknowledgedAtUtc,
            rec.ApprovedAtUtc,
            rec.RejectedAtUtc,
            rec.ImplementedAtUtc,
            rec.ClosedAtUtc,
            rec.AcknowledgedBy,
            rec.ApprovedBy,
            rec.RejectedBy,
            rec.ImplementedBy,
            deviation = rec.DeviationEvent == null ? null : new
            {
                rec.DeviationEvent.Id,
                rec.DeviationEvent.MetricCode,
                rec.DeviationEvent.ActualValue,
                rec.DeviationEvent.ExpectedValue,
                rec.DeviationEvent.DeviationPercent,
                rec.DeviationEvent.Direction,
                severity = rec.DeviationEvent.Severity.ToString(),
                status = rec.DeviationEvent.Status.ToString(),
                rec.DeviationEvent.DetectionReason,
                rec.DeviationEvent.DetectedAtUtc
            },
            feedback,
            outcomes,
            workflowAudit,
            workflowAuditPolicy = _workflow.GetWorkflowAuditPolicySummary(),
            advisoryOnly = true,
            safetyBoundary = "Recommendation workflow records human decisions only. The AI Advisor cannot modify machines, equipment settings, recipes, PLCs, SCADA, HMIs, or production controls.",
            generatedAtUtc = DateTime.UtcNow
        });
    }

    [HttpPost("recommendations/{id:guid}/acknowledge")]
    public async Task<IActionResult> AcknowledgeRecommendation(Guid id, [FromBody] RecommendationCommentRequest? req, CancellationToken ct)
    {
        var result = await _workflow.AcknowledgeAsync(id, Actor(), req?.Comment, ct);
        return WorkflowResponse(result);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("recommendations/{id:guid}/approve")]
    public async Task<IActionResult> ApproveRecommendation(Guid id, [FromBody] RecommendationCommentRequest? req, CancellationToken ct)
    {
        var result = await _workflow.ApproveAsync(id, Actor(), req?.Comment, ct);
        return WorkflowResponse(result);
    }

    [HttpPost("recommendations/{id:guid}/reject")]
    public async Task<IActionResult> RejectRecommendation(Guid id, [FromBody] RejectRecommendationRequest req, CancellationToken ct)
    {
        var result = await _workflow.RejectAsync(id, Actor(), req.RejectedReason, req.Comment, ct);
        return WorkflowResponse(result);
    }

    [HttpPost("recommendations/{id:guid}/implemented")]
    public async Task<IActionResult> MarkRecommendationImplemented(Guid id, [FromBody] MarkImplementedRecommendationRequest? req, CancellationToken ct)
    {
        var result = await _workflow.MarkImplementedAsync(id, Actor(), req?.ResultAfterAction, req?.ManagerOperatorComment, ct);
        return WorkflowResponse(result);
    }

    [HttpPost("recommendations/{id:guid}/feedback")]
    public async Task<IActionResult> AddRecommendationFeedback(Guid id, [FromBody] RecommendationFeedbackRequest req, CancellationToken ct)
    {
        var result = await _workflow.AddFeedbackAsync(
            id,
            Actor(),
            req.Accepted,
            req.ActionImplemented,
            req.FeedbackType,
            req.RejectedReason,
            req.ResultAfterAction,
            req.ManagerOperatorComment,
            req.SpecialistRole,
            req.FeedbackOutcome,
            req.OutcomeMetricCode,
            req.ValueBefore,
            req.ValueAfter,
            req.OutcomeSuccess,
            ct);
        return WorkflowResponse(result);
    }

    [HttpPost("recommendations/{id:guid}/close")]
    public async Task<IActionResult> CloseRecommendation(Guid id, [FromBody] RecommendationCommentRequest? req, CancellationToken ct)
    {
        var result = await _workflow.CloseAsync(id, Actor(), req?.Comment, ct);
        return WorkflowResponse(result);
    }

}
