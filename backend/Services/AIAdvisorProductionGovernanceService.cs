using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Step 10 production release and governance reporting for the AI Advisor.
///
/// This service is read-only. It does not enable the advisor, approve deployment, or change any
/// production setting. It exposes the governance gates, sign-off requirements, rollback/runbook
/// status, and monitoring indicators that must be reviewed before production enablement.
/// </summary>
public class AIAdvisorProductionGovernanceService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly AIAdvisorPilotService _pilot;
    private readonly GovernanceSignoffService _signoffs;

    public AIAdvisorProductionGovernanceService(AppDbContext db, IConfiguration configuration, AIAdvisorPilotService pilot, GovernanceSignoffService signoffs)
    {
        _db = db;
        _configuration = configuration;
        _pilot = pilot;
        _signoffs = signoffs;
    }

    private sealed record ReleaseGovernancePolicy(
        bool AdvisorEnabled,
        bool ProductionEnablementApproved,
        bool AllowRuntimeEnablementOnlyAfterGovernancePass,
        bool RunbookApproved,
        bool RollbackPlanApproved,
        bool FrontendBuildVerified,
        bool BackendBuildVerified,
        bool MonitoringEnabled,
        string[] RequiredSignoffRoles,
        IReadOnlyDictionary<string, bool> Signoffs,
        decimal MaxLowConfidenceRecommendationRate,
        decimal MaxRejectionRate,
        int MaxOpenDataQualityIssues,
        int MaxMachineControlAuditRows,
        string ReleaseWindowUtc,
        string RunbookOwner,
        string RollbackOwner,
        string ReleaseVersion);

    public object GetReleaseGovernancePolicySummary()
    {
        var policy = GetPolicy();
        var missingSignoffs = policy.RequiredSignoffRoles
            .Where(role => !policy.Signoffs.TryGetValue(role, out var signed) || !signed)
            .ToArray();

        return new
        {
            status = "Step 10 production release governance policy",
            productionEnablementApproved = policy.ProductionEnablementApproved,
            advisorEnabled = policy.AdvisorEnabled,
            advisorDisabledByDefault = !policy.AdvisorEnabled,
            allowRuntimeEnablementOnlyAfterGovernancePass = policy.AllowRuntimeEnablementOnlyAfterGovernancePass,
            runbookApproved = policy.RunbookApproved,
            rollbackPlanApproved = policy.RollbackPlanApproved,
            frontendBuildVerified = policy.FrontendBuildVerified,
            backendBuildVerified = policy.BackendBuildVerified,
            monitoringEnabled = policy.MonitoringEnabled,
            requiredSignoffRoles = policy.RequiredSignoffRoles,
            signoffs = policy.Signoffs.Select(x => new { role = x.Key, approved = x.Value }).ToArray(),
            missingSignoffs,
            releaseVersion = policy.ReleaseVersion,
            releaseWindowUtc = string.IsNullOrWhiteSpace(policy.ReleaseWindowUtc) ? "Not scheduled" : policy.ReleaseWindowUtc,
            runbookOwner = string.IsNullOrWhiteSpace(policy.RunbookOwner) ? "Not assigned" : policy.RunbookOwner,
            rollbackOwner = string.IsNullOrWhiteSpace(policy.RollbackOwner) ? "Not assigned" : policy.RollbackOwner,
            monitoringThresholds = new
            {
                maxLowConfidenceRecommendationRate = policy.MaxLowConfidenceRecommendationRate,
                maxRejectionRate = policy.MaxRejectionRate,
                maxOpenDataQualityIssues = policy.MaxOpenDataQualityIssues,
                maxMachineControlAuditRows = policy.MaxMachineControlAuditRows
            },
            signoffStorage = "Database sign-offs are the primary release gate. Configuration sign-off flags are treated as emergency override evidence only.",
            decisionRule = "Production enablement must remain blocked until all required database sign-offs, build verification, runbook approval, rollback approval, pilot calibration, and monitoring gates pass.",
            safetyBoundary = "Step 10 governance can report readiness only. It does not enable runtime monitoring, modify machines, approve recommendations, or change production equipment."
        };
    }

    public async Task<object> GetSummaryAsync(CancellationToken ct)
    {
        var policy = GetPolicy();
        var recordedSignoffs = await _signoffs.GetLatestSignoffsAsync(policy.ReleaseVersion, ct);
        var effectiveSignoffs = BuildEffectiveSignoffs(policy, recordedSignoffs);

        var last24hUtc = DateTime.UtcNow.AddDays(-1);

        var totalRecommendations = await _db.AIRecommendations.AsNoTracking().CountAsync(ct);
        var lowConfidenceRecommendations = await _db.AIRecommendations.AsNoTracking()
            .CountAsync(x => x.ConfidenceLevel == AIConfidenceLevel.Low, ct);
        var needsMoreEvidenceRecommendations = await _db.AIRecommendations.AsNoTracking()
            .CountAsync(x => x.RequiresMoreEvidence || x.BlocksActionableRecommendation || x.ReliabilityStatus == "NeedsMoreEvidence" || x.DecisionPolicyStatus == "InspectOnlyBlockedByReliabilityGate", ct);
        var reviewedRecommendations = await _db.AIRecommendations.AsNoTracking()
            .CountAsync(x => x.Status != AIRecommendationStatus.Pending, ct);
        var rejectedRecommendations = await _db.AIRecommendations.AsNoTracking()
            .CountAsync(x => x.Status == AIRecommendationStatus.Rejected, ct);
        var implementedRecommendations = await _db.AIRecommendations.AsNoTracking()
            .CountAsync(x => x.Status == AIRecommendationStatus.Implemented || x.ImplementedAtUtc != null, ct);
        var openDataQualityIssues = await _db.AIDataQualityIssues.AsNoTracking()
            .CountAsync(x => x.Status == "OPEN", ct);
        var criticalOpenDataQualityIssues = await _db.AIDataQualityIssues.AsNoTracking()
            .CountAsync(x => x.Status == "OPEN" && x.Severity >= AISeverity.Critical, ct);
        var blockedWorkflowAttempts = await _db.AIRecommendationWorkflowAudits.AsNoTracking()
            .CountAsync(x => x.TransitionType.Contains("BLOCKED"), ct);
        var machineControlAuditRows = await _db.AIRecommendationWorkflowAudits.AsNoTracking()
            .CountAsync(x => x.MachineControlAllowed, ct);
        var transitionsLast24h = await _db.AIRecommendationWorkflowAudits.AsNoTracking()
            .CountAsync(x => x.TransitionedAtUtc >= last24hUtc, ct);
        var recommendationsLast24h = await _db.AIRecommendations.AsNoTracking()
            .CountAsync(x => x.RecommendationCreatedAtUtc >= last24hUtc, ct);
        var dataQualityIssuesLast24h = await _db.AIDataQualityIssues.AsNoTracking()
            .CountAsync(x => x.ObservedAtUtc >= last24hUtc, ct);
        var invalidPublishedProductMasterdata = await BuildInvalidPublishedProductMasterdataAsync(ct);

        var lowConfidenceRate = Rate(lowConfidenceRecommendations, totalRecommendations);
        var needsMoreEvidenceRate = Rate(needsMoreEvidenceRecommendations, totalRecommendations);
        var rejectionRate = Rate(rejectedRecommendations, reviewedRecommendations);
        var implementationRate = Rate(implementedRecommendations, reviewedRecommendations);

        var missingSignoffs = policy.RequiredSignoffRoles
            .Where(role => !effectiveSignoffs.TryGetValue(role, out var signed) || !signed)
            .ToList();

        var blockingReasons = new List<string>();
        if (policy.AdvisorEnabled && policy.AllowRuntimeEnablementOnlyAfterGovernancePass)
            blockingReasons.Add("Advisor runtime is enabled before the production governance gate has passed; disable Advisor:Enabled until release approval is complete.");
        if (!policy.ProductionEnablementApproved)
            blockingReasons.Add("Production enablement approval is not recorded.");
        if (missingSignoffs.Count > 0)
            blockingReasons.Add($"Missing required sign-off role(s): {string.Join(", ", missingSignoffs)}.");
        if (!policy.FrontendBuildVerified)
            blockingReasons.Add("Frontend build verification is not marked complete in release governance configuration.");
        if (!policy.BackendBuildVerified)
            blockingReasons.Add("Backend build verification is not marked complete in release governance configuration.");
        if (!policy.RunbookApproved)
            blockingReasons.Add("Production runbook approval is not recorded.");
        if (!policy.RollbackPlanApproved)
            blockingReasons.Add("Rollback plan approval is not recorded.");
        if (!policy.MonitoringEnabled)
            blockingReasons.Add("Production monitoring gate is not enabled.");
        if (machineControlAuditRows > policy.MaxMachineControlAuditRows)
            blockingReasons.Add($"Machine-control audit rows detected: {machineControlAuditRows}. Expected maximum is {policy.MaxMachineControlAuditRows}.");
        if (openDataQualityIssues > policy.MaxOpenDataQualityIssues)
            blockingReasons.Add($"Open data-quality issues are {openDataQualityIssues}; release threshold is {policy.MaxOpenDataQualityIssues}.");
        if (invalidPublishedProductMasterdata.Count > 0)
            blockingReasons.Add($"Published product masterdata readiness has {invalidPublishedProductMasterdata.Count} invalid product(s). AI/OEE/reporting release remains blocked until process limits, tolerances, ProductsPerBox, and ProductsPerBatch are valid.");
        if (lowConfidenceRate is not null && lowConfidenceRate > policy.MaxLowConfidenceRecommendationRate)
            blockingReasons.Add($"Low-confidence recommendation rate is {FormatRate(lowConfidenceRate)}; release threshold is {policy.MaxLowConfidenceRecommendationRate:0.##}.");
        if (rejectionRate is not null && rejectionRate > policy.MaxRejectionRate)
            blockingReasons.Add($"Rejection rate is {FormatRate(rejectionRate)}; release threshold is {policy.MaxRejectionRate:0.##}.");

        var monitoringAlerts = new List<string>();
        if (needsMoreEvidenceRate is not null && needsMoreEvidenceRate > policy.MaxLowConfidenceRecommendationRate)
            monitoringAlerts.Add($"NeedsMoreEvidence rate is {FormatRate(needsMoreEvidenceRate)}; review data completeness, benchmark quality, and reliability thresholds.");
        if (criticalOpenDataQualityIssues > 0)
            monitoringAlerts.Add($"Critical open data-quality issues detected: {criticalOpenDataQualityIssues}.");
        if (blockedWorkflowAttempts > 0)
            monitoringAlerts.Add($"Blocked workflow attempts detected: {blockedWorkflowAttempts}; review training, UI labels, and approval policy.");
        if (machineControlAuditRows > 0)
            monitoringAlerts.Add("Unexpected machine-control audit signal detected; investigate immediately and keep production enablement blocked.");

        var latestDataQualityIssueRows = await _db.AIDataQualityIssues.AsNoTracking()
            .OrderByDescending(x => x.ObservedAtUtc)
            .Take(10)
            .Select(x => new
            {
                x.Id,
                x.IssueCode,
                x.IssueTitle,
                x.Severity,
                x.Status,
                x.DataSource,
                x.MetricCode,
                x.ObservedAtUtc
            })
            .ToListAsync(ct);

        var latestDataQualityIssues = latestDataQualityIssueRows.Select(x => new
        {
            x.Id,
            x.IssueCode,
            x.IssueTitle,
            severity = x.Severity.ToString(),
            x.Status,
            x.DataSource,
            x.MetricCode,
            x.ObservedAtUtc
        }).ToList();

        return new
        {
            status = blockingReasons.Count == 0 ? "Production governance gate passed" : "Production governance gate blocked",
            readyForProductionEnablement = blockingReasons.Count == 0,
            advisorEnabled = policy.AdvisorEnabled,
            advisorDisabledByDefault = !policy.AdvisorEnabled,
            releaseGovernancePolicy = GetReleaseGovernancePolicySummary(),
            pilotPolicy = _pilot.GetPilotPolicySummary(),
            signoffGate = new
            {
                requiredRoles = policy.RequiredSignoffRoles,
                effectiveSignoffs = effectiveSignoffs.Select(x => new { role = x.Key, approved = x.Value }).ToArray(),
                databaseSignoffs = recordedSignoffs,
                configEmergencyOverrides = policy.Signoffs.Select(x => new { role = x.Key, approved = x.Value }).ToArray(),
                missingSignoffs,
                releaseVersion = policy.ReleaseVersion
            },
            releaseArtifacts = new
            {
                releaseVersion = policy.ReleaseVersion,
                runbookApproved = policy.RunbookApproved,
                rollbackPlanApproved = policy.RollbackPlanApproved,
                runbookDocument = "docs/AI_ADVISOR_PRODUCTION_RUNBOOK.md",
                rollbackPlanDocument = "docs/AI_ADVISOR_PRODUCTION_ROLLBACK_PLAN.md",
                validationChecklist = "docs/AI_ADVISOR_VALIDATION_CHECKLIST.md",
                runbookOwner = string.IsNullOrWhiteSpace(policy.RunbookOwner) ? "Not assigned" : policy.RunbookOwner,
                rollbackOwner = string.IsNullOrWhiteSpace(policy.RollbackOwner) ? "Not assigned" : policy.RollbackOwner
            },
            buildGate = new
            {
                frontendBuildVerified = policy.FrontendBuildVerified,
                backendBuildVerified = policy.BackendBuildVerified,
                note = "The config flags must be set from CI or release-manager verification. This service does not self-certify builds."
            },
            monitoring = new
            {
                totalRecommendations,
                recommendationsLast24h,
                lowConfidenceRecommendations,
                needsMoreEvidenceRecommendations,
                reviewedRecommendations,
                rejectedRecommendations,
                implementedRecommendations,
                lowConfidenceRate,
                needsMoreEvidenceRate,
                rejectionRate,
                implementationRate,
                openDataQualityIssues,
                criticalOpenDataQualityIssues,
                dataQualityIssuesLast24h,
                blockedWorkflowAttempts,
                transitionsLast24h,
                machineControlAuditRows,
                monitoringAlerts,
                thresholds = new
                {
                    policy.MaxLowConfidenceRecommendationRate,
                    policy.MaxRejectionRate,
                    policy.MaxOpenDataQualityIssues,
                    policy.MaxMachineControlAuditRows
                },
                trackingRule = "Monitor low-confidence/NeedsMoreEvidence rates, rejection rates, blocked workflow attempts, machine-control audit rows, and data-quality issues after each pilot or production window."
            },
            masterdataReadiness = new
            {
                invalidPublishedProductCount = invalidPublishedProductMasterdata.Count,
                invalidPublishedProductMasterdata,
                rule = "Published products used by AI, OEE, and reports must have valid dimensions, process limits, ProductsPerBox, ProductsPerBatch, tolerances, segments, and current recipes."
            },
            latestDataQualityIssues,
            blockingReasons,
            enablementRule = "Keep Advisor:Enabled=false until this gate passes and release approval is recorded. After production enablement, keep machine-control integration blocked and continue monitoring all governance indicators.",
            safetyBoundary = "Production release governance is advisory and audit-oriented. It cannot write to PLC, SCADA, HMI, recipes, production records, or equipment settings.",
            generatedAtUtc = DateTime.UtcNow
        };
    }


    private static Dictionary<string, bool> BuildEffectiveSignoffs(ReleaseGovernancePolicy policy, IReadOnlyList<GovernanceSignoffService.SignoffSnapshot> recordedSignoffs)
    {
        var latestByRole = recordedSignoffs
            .GroupBy(x => x.Role, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in policy.RequiredSignoffRoles)
        {
            var hasDatabaseApproval = latestByRole.TryGetValue(role, out var signoff) && signoff.Approved && !signoff.IsRevoked;
            var hasConfigEmergencyOverride = policy.Signoffs.TryGetValue(role, out var configApproved) && configApproved;
            result[role] = hasDatabaseApproval || hasConfigEmergencyOverride;
        }

        return result;
    }

    private async Task<List<object>> BuildInvalidPublishedProductMasterdataAsync(CancellationToken ct)
    {
        var products = await _db.Products.AsNoTracking()
            .Where(x => x.IsActive && x.PublishedAtUtc != null)
            .OrderBy(x => x.Code)
            .ToListAsync(ct);

        var result = new List<object>();
        foreach (var product in products)
        {
            var issues = new List<string>();
            issues.AddRange(ProductMasterdataValidator.ValidateProduct(product).Errors);

            var densities = await _db.ProductDensityDefaults.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == product.Id, ct);
            if (densities is null) issues.Add("Density defaults P1/P2/P3 are required.");
            else issues.AddRange(ProductMasterdataValidator.ValidateDensityDefaults(densities).Errors);

            var processLimits = await _db.ProductProcessLimits.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == product.Id, ct);
            issues.AddRange(ProductMasterdataValidator.ValidateProcessLimits(processLimits, requireComplete: true).Errors);

            var tolerances = await _db.ProductTolerances.AsNoTracking().Where(x => x.ProductId == product.Id).ToListAsync(ct);
            issues.AddRange(ProductMasterdataValidator.ValidateTolerances(tolerances, requireP1P2P3: true).Errors);

            var segments = await _db.ProductSegments.AsNoTracking().Where(x => x.ProductId == product.Id).ToListAsync(ct);
            issues.AddRange(ProductMasterdataValidator.ValidateSegments(segments, requireComplete: true).Errors);

            var recipe = await _db.ProductRecipes.AsNoTracking()
                .Where(x => x.ProductId == product.Id && x.IsCurrent)
                .OrderByDescending(x => x.Version)
                .FirstOrDefaultAsync(ct);
            var ingredientCount = recipe is null ? 0 : await _db.RecipeIngredients.AsNoTracking().CountAsync(x => x.RecipeId == recipe.Id, ct);
            issues.AddRange(ProductMasterdataValidator.ValidateRecipe(recipe, ingredientCount, requireComplete: true).Errors);

            var distinct = issues.Distinct().OrderBy(x => x).ToArray();
            if (distinct.Length > 0)
            {
                result.Add(new
                {
                    product.Id,
                    product.Code,
                    product.Name,
                    product.PublishedAtUtc,
                    issues = distinct
                });
            }
        }

        return result;
    }

    private ReleaseGovernancePolicy GetPolicy()
    {
        var requiredRoles = ParseStringList(_configuration.GetValue<string>("Advisor:ProductionRequiredSignoffRoles") ?? "Engineering,Production,QA,Safety,ITSecurity");
        var signoffs = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in requiredRoles)
        {
            var normalizedKey = new string(role.Where(char.IsLetterOrDigit).ToArray());
            signoffs[role] = _configuration.GetValue<bool?>("Advisor:ProductionSignoff" + normalizedKey) ?? false;
        }

        return new ReleaseGovernancePolicy(
            AdvisorEnabled: _configuration.GetValue<bool>("Advisor:Enabled"),
            ProductionEnablementApproved: _configuration.GetValue<bool?>("Advisor:ProductionEnablementApproved") ?? false,
            AllowRuntimeEnablementOnlyAfterGovernancePass: _configuration.GetValue<bool?>("Advisor:ProductionAllowRuntimeEnablementOnlyAfterGovernancePass") ?? true,
            RunbookApproved: _configuration.GetValue<bool?>("Advisor:ProductionRunbookApproved") ?? false,
            RollbackPlanApproved: _configuration.GetValue<bool?>("Advisor:ProductionRollbackPlanApproved") ?? false,
            FrontendBuildVerified: _configuration.GetValue<bool?>("Advisor:ProductionFrontendBuildVerified") ?? false,
            BackendBuildVerified: _configuration.GetValue<bool?>("Advisor:ProductionBackendBuildVerified") ?? false,
            MonitoringEnabled: _configuration.GetValue<bool?>("Advisor:ProductionMonitoringEnabled") ?? true,
            RequiredSignoffRoles: requiredRoles,
            Signoffs: signoffs,
            MaxLowConfidenceRecommendationRate: Math.Clamp(_configuration.GetValue<decimal?>("Advisor:ProductionMaxLowConfidenceRecommendationRate") ?? 0.35m, 0m, 1m),
            MaxRejectionRate: Math.Clamp(_configuration.GetValue<decimal?>("Advisor:ProductionMaxRejectionRate") ?? 0.50m, 0m, 1m),
            MaxOpenDataQualityIssues: Math.Clamp(_configuration.GetValue<int?>("Advisor:ProductionMaxOpenDataQualityIssues") ?? 25, 0, 100000),
            MaxMachineControlAuditRows: Math.Clamp(_configuration.GetValue<int?>("Advisor:ProductionMaxMachineControlAuditRows") ?? 0, 0, 100000),
            ReleaseWindowUtc: _configuration.GetValue<string>("Advisor:ProductionReleaseWindowUtc") ?? string.Empty,
            RunbookOwner: _configuration.GetValue<string>("Advisor:ProductionRunbookOwner") ?? string.Empty,
            RollbackOwner: _configuration.GetValue<string>("Advisor:ProductionRollbackOwner") ?? string.Empty,
            ReleaseVersion: _configuration.GetValue<string>("Advisor:ProductionReleaseVersion") ?? "current");
    }

    private static decimal? Rate(decimal numerator, decimal denominator)
    {
        if (denominator <= 0) return null;
        return Math.Round(numerator / denominator, 4);
    }

    private static string FormatRate(decimal? value)
    {
        return value is null ? "not available" : $"{value.Value:P0}";
    }

    private static string[] ParseStringList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<string>();
        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
