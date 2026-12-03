# AI Advisor production Step 10 - production release and governance

## Scope

Step 10 converts the AI Advisor from a controlled expert-pilot package into a production release candidate with an explicit release gate. The gate does not make the system autonomous and does not enable the advisor by itself. It exposes the release conditions that must be satisfied before production enablement.

## Production release rule

The AI Advisor must remain disabled by default until all required production governance checks pass:

- engineering sign-off
- production sign-off
- QA sign-off
- safety sign-off
- IT/security sign-off
- frontend build verification
- backend build verification
- production runbook approval
- rollback plan approval
- pilot calibration review
- monitoring threshold review

Runtime enablement is still controlled by configuration:

```json
"Advisor": {
  "Enabled": false
}
```

The Step 10 governance service reports readiness; it does not change `Advisor:Enabled` and it does not approve release automatically.

## Implemented changes

### Backend

Added `AIAdvisorProductionGovernanceService`.

The service summarizes:

- required sign-off roles
- recorded sign-off state
- production enablement approval state
- runbook approval state
- rollback plan approval state
- frontend/backend build verification state
- low-confidence recommendation rate
- `NeedsMoreEvidence` recommendation rate
- rejection rate
- implementation rate
- open data-quality issue count
- critical data-quality issue count
- blocked workflow attempts
- machine-control audit rows
- latest data-quality issues
- blocking reasons

Added endpoint:

```text
GET /ai-advisor/governance/summary
```

Updated endpoint:

```text
GET /ai-advisor/readiness
```

`/ai-advisor/readiness` now includes:

- `productionGovernanceSummary`
- `productionGovernancePolicy`
- Step 10 stage/status text
- final release governance next step

Registered the governance service in dependency injection:

```csharp
builder.Services.AddScoped<AIAdvisorProductionGovernanceService>();
```

### Frontend

Added a Step 10 panel to the AI Advisor Audit view showing:

- release gate pass/blocked state
- advisor disabled-by-default state
- production approval state
- missing sign-off count
- frontend/backend build verification state
- runbook/rollback approval state
- low-confidence rate
- rejection rate
- open data-quality issue count
- per-role sign-off labels
- blocking reasons
- monitoring alerts

### Configuration

Added release governance settings under `Advisor`:

```json
"ProductionEnablementApproved": false,
"ProductionAllowRuntimeEnablementOnlyAfterGovernancePass": true,
"ProductionRequiredSignoffRoles": "Engineering,Production,QA,Safety,ITSecurity",
"ProductionSignoffEngineering": false,
"ProductionSignoffProduction": false,
"ProductionSignoffQA": false,
"ProductionSignoffSafety": false,
"ProductionSignoffITSecurity": false,
"ProductionRunbookApproved": false,
"ProductionRollbackPlanApproved": false,
"ProductionFrontendBuildVerified": false,
"ProductionBackendBuildVerified": false,
"ProductionMonitoringEnabled": true,
"ProductionMaxLowConfidenceRecommendationRate": 0.35,
"ProductionMaxRejectionRate": 0.50,
"ProductionMaxOpenDataQualityIssues": 25,
"ProductionMaxMachineControlAuditRows": 0,
"ProductionReleaseWindowUtc": "",
"ProductionRunbookOwner": "",
"ProductionRollbackOwner": ""
```

All approval flags default to `false` so the system is fail-closed.

## Release blocking logic

The governance gate is blocked if any of the following are true:

- `Advisor:Enabled=true` before governance has passed.
- `ProductionEnablementApproved=false`.
- any required sign-off is missing.
- frontend build verification is not recorded.
- backend build verification is not recorded.
- runbook approval is missing.
- rollback approval is missing.
- monitoring gate is disabled.
- any machine-control audit row exists.
- open data-quality issues exceed threshold.
- low-confidence recommendation rate exceeds threshold.
- rejection rate exceeds threshold.

## Monitoring coverage

Step 10 explicitly tracks production-monitoring indicators required by the delivery plan:

| Indicator | Source |
|---|---|
| Low-confidence rate | `AIRecommendations.ConfidenceLevel` |
| NeedsMoreEvidence rate | recommendation evidence / structured actions |
| Rejection rate | recommendation status and reviewed count |
| Implementation rate | recommendation status and implemented timestamp |
| Data-quality issues | `AIDataQualityIssues` |
| Blocked workflow attempts | `AI_RecommendationWorkflowAudit` |
| Machine-control audit rows | `AI_RecommendationWorkflowAudit.MachineControlAllowed` |

## Acceptance criteria status

| Criterion | Status |
|---|---|
| Frontend and backend builds pass | Partially complete in this environment: frontend checks are run here; backend build must be run where .NET SDK 8 is installed |
| Runbook and rollback plan are approved | Gate implemented; default state is not approved until release owners set the config flags |
| Advisor remains disabled by default until production enablement is approved | Complete |
| Monitoring tracks low-confidence rates, rejection rates, and data-quality issues | Complete |

## Known limitation

This review environment still does not have the .NET SDK installed, so backend compilation cannot be executed here. The Step 10 gate includes a backend build verification flag so the release manager can mark that verification only after CI/local .NET 8 build succeeds.
