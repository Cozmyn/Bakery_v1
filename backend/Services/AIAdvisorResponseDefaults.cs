namespace Bakery.Api.Services;

/// <summary>
/// Stable fallback response contracts for AI Advisor summary endpoints.
///
/// These defaults are intentionally complete: arrays are empty arrays, nested policy
/// objects are present, and numeric counters are zero. This prevents the frontend from
/// receiving a partial "error-only" object while the demo database is still empty,
/// being migrated, or temporarily missing historical AI rows.
/// </summary>
public static class AIAdvisorResponseDefaults
{
    public static object ForComponent(string component, string? message = null)
    {
        return component switch
        {
            "featureSnapshotSummary" => FeatureSnapshotSummary(message),
            "productBenchmarkSummary" => ProductBenchmarkSummary(message),
            "liveWindowSummary" => LiveWindowSummary(message),
            "deviationSummary" => DeviationSummary(message),
            "rootCauseSummary" => RootCauseSummary(message),
            "recommendationSummary" => RecommendationSummary(message),
            "workflowAuditSummary" => WorkflowAuditSummary(message),
            "pilotSummary" => PilotSummary(message),
            "productionGovernanceSummary" => ProductionGovernanceSummary(message),
            _ => Generic(component, message)
        };
    }

    public static object Generic(string component, string? message = null) => new
    {
        status = "Summary unavailable",
        component,
        error = !string.IsNullOrWhiteSpace(message),
        message = string.IsNullOrWhiteSpace(message) ? "No data available yet." : message,
        generatedAtUtc = DateTime.UtcNow
    };

    public static object FeatureSnapshotSummary(string? message = null) => new
    {
        status = Status(message),
        error = HasError(message),
        message = Message(message),
        totalSnapshots = 0,
        eligibleClosedRuns = 0,
        missingSnapshots = 0,
        lowCompletenessSnapshots = 0,
        openDataQualityIssues = 0,
        products = Array.Empty<object>(),
        generatedAtUtc = DateTime.UtcNow
    };

    public static object ProductBenchmarkSummary(string? message = null) => new
    {
        status = Status(message),
        error = HasError(message),
        message = Message(message),
        totalBenchmarks = 0,
        currentBenchmarks = 0,
        expiredBenchmarks = 0,
        productsWithCurrentBenchmarks = 0,
        productsWithSnapshotsButNoBenchmarks = 0,
        metricCount = 0,
        actionableCurrentBenchmarks = 0,
        lowConfidenceCurrentBenchmarks = 0,
        qualityGatePolicy = new
        {
            minSnapshotDataCompleteness = 0.70m,
            minSampleCountForBenchmark = 3,
            minSampleCountForMediumConfidence = 6,
            minSampleCountForHighConfidence = 12,
            minDataQualityForMediumConfidence = 0.80m,
            minDataQualityForHighConfidence = 0.90m,
            minConfidenceForActionableRecommendation = "Medium",
            lowConfidenceActionRule = "Low-confidence benchmark output is inspect-only until more historical runs are available."
        },
        byConfidence = Array.Empty<object>(),
        products = Array.Empty<object>(),
        availableMetricCodes = Array.Empty<object>(),
        generatedAtUtc = DateTime.UtcNow
    };

    public static object LiveWindowSummary(string? message = null) => new
    {
        status = Status(message),
        error = HasError(message),
        message = Message(message),
        totalLiveWindows = 0,
        activeRun = (object?)null,
        latestWindow = (object?)null,
        latestWindowSourceTrace = (object?)null,
        openLiveWindowDataQualityIssues = 0,
        windowMinutes = 10,
        validationPolicy = new
        {
            configuredWindowMinutes = 10,
            minimumCompletenessScore = 0.60m,
            timestampBasis = "UTC event timestamps",
            windowInclusionRule = "Include only events inside the requested live window.",
            timezoneRule = "Store and compare all timestamps in UTC.",
            missingMetricRule = "Missing metrics lower completeness; they do not create fabricated values.",
            sourceTraceRule = "Expose source counts for measurements, defects, operator prompts, telemetry, and packaging records."
        },
        generatedAtUtc = DateTime.UtcNow
    };

    public static object DeviationSummary(string? message = null) => new
    {
        status = Status(message),
        error = HasError(message),
        message = Message(message),
        totalDeviationEvents = 0,
        openDeviationEvents = 0,
        acknowledgedDeviationEvents = 0,
        createdLast24h = 0,
        duplicateOpenDedupeGroups = 0,
        pilotFalsePositiveReview = new
        {
            reviewedDeviationLinkedRecommendations = 0,
            falsePositiveTaggedRecommendations = 0,
            falsePositiveRate = (decimal?)null,
            measurementRule = "False-positive rates require expert feedback linked to deviation recommendations."
        },
        detectionPolicy = new
        {
            defaultSoftDeviationPercent = 0.05m,
            defaultHardDeviationPercent = 0.10m,
            defaultMinDataCompleteness = 0.60m,
            defaultCooldownMinutes = 20,
            thresholdPrecedence = "Product/metric override, then line override, then default threshold.",
            dedupeKeyRule = "One open deviation per run, metric, direction, and context during cooldown.",
            cooldownRule = "Suppress duplicate open deviations during the configured cooldown window.",
            requiredEvidenceFields = Array.Empty<string>(),
            falsePositiveMeasurementRule = "Use expert feedback and measured outcomes to tune thresholds.",
            metricOverrides = Array.Empty<object>(),
            lineOverrides = Array.Empty<object>()
        },
        bySeverity = Array.Empty<object>(),
        latestOpen = Array.Empty<object>(),
        generatedAtUtc = DateTime.UtcNow
    };

    public static object RootCauseSummary(string? message = null) => new
    {
        status = Status(message),
        error = HasError(message),
        message = Message(message),
        totalRootCauseCandidates = 0,
        deviationsWithRootCauseCandidates = 0,
        openDeviationsWithoutRootCauseCandidates = 0,
        createdLast24h = 0,
        hypothesesRequiringMoreEvidence = 0,
        hypothesesRequiringExpertValidation = 0,
        scoringPolicy = new
        {
            minObservableEvidenceItems = 2,
            minConfidenceForOperationalHypothesis = 0.65m,
            expertValidationRequiredForTopCandidates = true,
            expertValidationRoles = new[] { "Production", "QA", "Engineering" }
        },
        blockedUnsupportedClaims = Array.Empty<string>(),
        byCategory = Array.Empty<object>(),
        byConfidence = Array.Empty<object>(),
        latest = Array.Empty<object>(),
        advisoryOnly = true,
        safetyBoundary = SafetyBoundary,
        generatedAtUtc = DateTime.UtcNow
    };

    public static object RecommendationSummary(string? message = null) => new
    {
        status = Status(message),
        error = HasError(message),
        message = Message(message),
        totalRecommendations = 0,
        pendingRecommendations = 0,
        acknowledgedRecommendations = 0,
        approvedRecommendations = 0,
        implementedRecommendations = 0,
        rejectedRecommendations = 0,
        needsMoreEvidenceRecommendations = 0,
        humanReviewRequiredRecommendations = 0,
        actionableWithHumanApprovalRecommendations = 0,
        createdLast24h = 0,
        deviationsWithRecommendations = 0,
        openDeviationsWithRootCauseButNoRecommendation = 0,
        byStatus = Array.Empty<object>(),
        byRisk = Array.Empty<object>(),
        byConfidence = Array.Empty<object>(),
        latest = Array.Empty<object>(),
        reliabilityGatePolicy = new
        {
            minConfidenceForRecommendation = 0.55m,
            minActionableConfidence = 0.70m,
            minEvidenceItemsForRecommendation = 2,
            blockMissingActualOrBenchmarkValues = true,
            blockUnavailableEvidenceDomains = true,
            requireHumanReviewForMediumRiskActions = true
        },
        promptAndTerminologyPolicy = PromptAndTerminologyPolicy(),
        reliabilityStatusDefinitions = Array.Empty<object>(),
        advisoryOnly = true,
        safetyBoundary = SafetyBoundary,
        generatedAtUtc = DateTime.UtcNow
    };

    public static object WorkflowAuditSummary(string? message = null) => new
    {
        status = Status(message),
        error = HasError(message),
        message = Message(message),
        totalWorkflowAuditRows = 0,
        transitionsLast24h = 0,
        manualExternalImplementationRecords = 0,
        blockedWorkflowAttempts = 0,
        missingActorAuditRows = 0,
        missingTimestampAuditRows = 0,
        machineControlAllowedAuditRows = 0,
        byTransitionType = Array.Empty<object>(),
        latest = Array.Empty<object>(),
        policy = WorkflowAuditPolicy(),
        generatedAtUtc = DateTime.UtcNow
    };

    public static object WorkflowAuditPolicy() => new
    {
        status = "Step 8 human workflow and audit policy active",
        advisoryOnly = true,
        machineControlAllowed = false,
        auditTable = "AI_RecommendationWorkflowAudit",
        feedbackTable = "AI_RecommendationFeedback",
        retainedTransitionTypes = new[]
        {
            "ACKNOWLEDGED",
            "APPROVED",
            "REJECTED",
            "IMPLEMENTED_EXTERNALLY",
            "COMMENTED",
            "CLOSED",
            "BLOCKED"
        },
        actorTimestampRule = "Every state transition writes actor, previous status, new status, transition type, and UTC timestamp to the workflow audit table.",
        implementationRule = "Implemented means a human reported an external/manual action only. A result-after-action note is required before implementation can be recorded.",
        blockedReliabilityRule = "NeedsMoreEvidence items cannot be approved or marked implemented as operational recommendations.",
        safetyBoundary = SafetyBoundary
    };

    public static object PilotSummary(string? message = null) => new
    {
        status = Status(message),
        error = HasError(message),
        message = Message(message),
        pilotPolicy = PilotPolicy(),
        scope = new
        {
            productIds = Array.Empty<string>(),
            lineIds = Array.Empty<string>(),
            reviewWindowDays = 30,
            scopeRule = "Demo/pilot rollout is assessed per product and per line."
        },
        metrics = new
        {
            pilotRecommendations = 0,
            deviationLinkedRecommendations = 0,
            reviewedRecommendations = 0,
            acceptedRecommendations = 0,
            rejectedRecommendations = 0,
            implementedExternally = 0,
            feedbackRecords = 0,
            workflowAuditRecords = 0,
            outcomeRecords = 0,
            successfulOutcomeRecords = 0,
            falsePositiveTaggedRecommendations = 0,
            expertReviewedRecommendations = 0,
            operatorDecisionRecords = 0,
            qaDecisionRecords = 0,
            maintenanceDecisionRecords = 0,
            productionManagerDecisionRecords = 0,
            machineControlAuditRows = 0
        },
        rates = new
        {
            deviationPrecisionEstimate = (decimal?)null,
            rootCauseUsefulnessRate = (decimal?)null,
            acceptanceRate = (decimal?)null,
            outcomeSuccessRate = (decimal?)null
        },
        calibration = new
        {
            readyForBroaderRollout = false,
            calibrationRequired = true,
            calibrationReasons = new[] { "No pilot evidence has been collected yet." },
            missingExpertRoles = Array.Empty<string>(),
            thresholdReviewRule = "Review thresholds with production, QA, and engineering before rollout.",
            noMachineControlIntegration = true
        },
        rejectionReasons = Array.Empty<object>(),
        postActionKpiChanges = Array.Empty<object>(),
        comparisonPlan = Array.Empty<string>(),
        safetyBoundary = SafetyBoundary,
        generatedAtUtc = DateTime.UtcNow
    };

    public static object PilotPolicy() => new
    {
        status = "Pilot calibration policy active",
        productScope = "Configured pilot product set",
        lineScope = "Configured pilot line set",
        reviewWindowDays = 30,
        minimumReviewedRecommendations = 20,
        minimumDeviationPrecision = 0.70m,
        minimumRootCauseUsefulness = 0.70m,
        minimumAcceptanceRate = 0.50m,
        minimumOutcomeSuccessRate = 0.50m,
        requiredExpertRoles = new[] { "Production", "QA", "Engineering" },
        calibrationRequiredBeforeRollout = true,
        machineControlIntegrationAllowed = false,
        decisionRule = "Broader rollout remains blocked until reviewed recommendation volume, precision, usefulness, acceptance, and outcome gates pass.",
        implementationBoundary = "The AI Advisor records external human action outcomes only; it never implements machine changes."
    };

    public static object ProductionGovernanceSummary(string? message = null) => new
    {
        status = HasError(message) ? "Production governance summary unavailable" : "Production governance gate blocked",
        error = HasError(message),
        message = Message(message),
        readyForProductionEnablement = false,
        advisorEnabled = false,
        advisorDisabledByDefault = true,
        releaseGovernancePolicy = ProductionGovernancePolicy(),
        pilotPolicy = PilotPolicy(),
        signoffGate = new
        {
            requiredRoles = new[] { "Engineering", "Production", "QA", "Safety", "ITSecurity" },
            signoffs = Array.Empty<object>(),
            effectiveSignoffs = Array.Empty<object>(),
            databaseSignoffs = Array.Empty<object>(),
            configEmergencyOverrides = Array.Empty<object>(),
            missingSignoffs = new[] { "Engineering", "Production", "QA", "Safety", "ITSecurity" },
            releaseVersion = "current"
        },
        releaseArtifacts = new
        {
            releaseVersion = "current",
            runbookApproved = false,
            rollbackPlanApproved = false,
            runbookDocument = "docs/AI_ADVISOR_PRODUCTION_RUNBOOK.md",
            rollbackPlanDocument = "docs/AI_ADVISOR_PRODUCTION_ROLLBACK_PLAN.md",
            validationChecklist = "docs/AI_ADVISOR_VALIDATION_CHECKLIST.md",
            runbookOwner = "Not assigned",
            rollbackOwner = "Not assigned"
        },
        buildGate = new
        {
            frontendBuildVerified = false,
            backendBuildVerified = false,
            note = "Build verification is not marked complete."
        },
        monitoring = new
        {
            totalRecommendations = 0,
            recommendationsLast24h = 0,
            lowConfidenceRecommendations = 0,
            needsMoreEvidenceRecommendations = 0,
            reviewedRecommendations = 0,
            rejectedRecommendations = 0,
            implementedRecommendations = 0,
            lowConfidenceRate = (decimal?)null,
            needsMoreEvidenceRate = (decimal?)null,
            rejectionRate = (decimal?)null,
            implementationRate = (decimal?)null,
            openDataQualityIssues = 0,
            criticalOpenDataQualityIssues = 0,
            dataQualityIssuesLast24h = 0,
            blockedWorkflowAttempts = 0,
            transitionsLast24h = 0,
            machineControlAuditRows = 0,
            monitoringAlerts = Array.Empty<string>(),
            thresholds = new
            {
                maxLowConfidenceRecommendationRate = 0.35m,
                maxRejectionRate = 0.50m,
                maxOpenDataQualityIssues = 25,
                maxMachineControlAuditRows = 0
            },
            trackingRule = "Monitor recommendation quality, data-quality issues, and safety-boundary audit rows before enablement."
        },
        latestDataQualityIssues = Array.Empty<object>(),
        blockingReasons = new[] { "Production governance defaults block enablement until sign-offs and release evidence are recorded." },
        enablementRule = "Keep Advisor:Enabled=false until governance gates pass.",
        safetyBoundary = "Production release governance is advisory and audit-oriented. It cannot write to PLC, SCADA, HMI, recipes, production records, or equipment settings.",
        generatedAtUtc = DateTime.UtcNow
    };

    public static object ProductionGovernancePolicy() => new
    {
        status = "Step 10 production release governance policy",
        productionEnablementApproved = false,
        advisorEnabled = false,
        advisorDisabledByDefault = true,
        allowRuntimeEnablementOnlyAfterGovernancePass = true,
        runbookApproved = false,
        rollbackPlanApproved = false,
        frontendBuildVerified = false,
        backendBuildVerified = false,
        monitoringEnabled = true,
        requiredSignoffRoles = new[] { "Engineering", "Production", "QA", "Safety", "ITSecurity" },
        signoffs = Array.Empty<object>(),
        missingSignoffs = new[] { "Engineering", "Production", "QA", "Safety", "ITSecurity" },
        releaseVersion = "current",
        releaseWindowUtc = "Not scheduled",
        runbookOwner = "Not assigned",
        rollbackOwner = "Not assigned",
        monitoringThresholds = new
        {
            maxLowConfidenceRecommendationRate = 0.35m,
            maxRejectionRate = 0.50m,
            maxOpenDataQualityIssues = 25,
            maxMachineControlAuditRows = 0
        },
        signoffStorage = "Database sign-offs are the primary release gate. Configuration sign-off flags are emergency override evidence only.",
        decisionRule = "Production enablement remains blocked until sign-offs, build verification, runbook, rollback, pilot calibration, and monitoring gates pass.",
        safetyBoundary = "Step 10 governance can report readiness only. It does not enable runtime monitoring, modify machines, approve recommendations, or change production equipment."
    };

    public static object PromptAndTerminologyPolicy() => new
    {
        explanationLlmEnabled = false,
        explanationLlmMode = "DisabledDeterministicTemplatesOnly",
        structuredEvidenceOnly = true,
        requireJsonSchemaOutput = true,
        validateRecommendationLanguage = true,
        fallbackToInspectOnlyOnLanguageViolation = true,
        mandatoryBackgroundPrompt = "Use only database evidence and approved terminology. Do not invent machine-control facts or prescribe automatic equipment changes.",
        approvedTerms = Array.Empty<string>(),
        restrictedTerms = Array.Empty<string>(),
        blockedMachineControlPhrases = Array.Empty<string>(),
        validationScope = new[] { "deterministic templates", "LLM explanations", "operator-facing text" },
        failureFallback = "NeedsMoreEvidence inspect-only guidance"
    };

    private const string SafetyBoundary = "The AI Advisor reads production data and writes advisory analysis only. It cannot modify machines, PLCs, SCADA, HMIs, recipes, or production equipment settings.";

    private static bool HasError(string? message) => !string.IsNullOrWhiteSpace(message);
    private static string Status(string? message) => HasError(message) ? "Summary unavailable" : "No data available yet";
    private static string Message(string? message) => string.IsNullOrWhiteSpace(message) ? "No data available yet." : message;
}
