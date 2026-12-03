# AI Advisor final package notes

## Package status

This ZIP contains the full bakery project plus the AI Advisor production release candidate through Step 10.

Implemented production-readiness stages:

1. Data contract and ownership.
2. Benchmark quality gates.
3. Live-window validation.
4. Deviation detection hardening.
5. Root-cause hypothesis scoring.
6. Recommendation reliability gate.
7. Prompt and terminology control.
8. Human workflow and audit.
9. Controlled production expert pilot.
10. Production release and governance gate.

## Runtime behavior

The background monitor remains disabled by default:

```json
"Advisor": {
  "Enabled": false
}
```

Admins can manually run AI Advisor preparation, detection, root-cause scoring, and recommendation generation from the AI Advisor page.

Do not enable runtime monitoring until the Step 10 governance summary has no blocking reasons and release owners approve production enablement.

## Step 10 governance endpoints

```text
GET /ai-advisor/readiness
GET /ai-advisor/governance/summary
```

The governance summary reports:

- required production sign-offs,
- runbook approval,
- rollback approval,
- frontend/backend build verification,
- low-confidence and `NeedsMoreEvidence` rates,
- rejection rate,
- open data-quality issues,
- blocked workflow attempts,
- machine-control audit rows,
- release blocking reasons.

## Advisory-only limitation

The AI Advisor has no authority to modify machines or production equipment. It creates analysis, recommendation, workflow, feedback, pilot, and governance-reporting records only.

## Main files added or changed

Backend:

- `backend/Controllers/AIAdvisorController.cs`
- `backend/Services/AIAdvisorProductionGovernanceService.cs`
- `backend/Services/AIAdvisorPilotService.cs`
- `backend/Services/AIRecommendationWorkflowService.cs`
- `backend/Services/AIRecommendationService.cs`
- `backend/Services/AIRootCauseScoringService.cs`
- `backend/Services/AILiveDeviationMonitorService.cs`
- `backend/Services/AILiveFeatureWindowService.cs`
- `backend/Services/AIProductBenchmarkService.cs`
- `backend/Services/AIRunFeatureSnapshotService.cs`
- `backend/Program.cs`
- `backend/appsettings.json`

Frontend:

- `frontend/src/pages/aiAdvisor.tsx`
- `frontend/src/styles/app.css`

Documentation:

- `docs/AI_ADVISOR_PRODUCTION_STEP10_RELEASE_GOVERNANCE_REPORT.md`
- `docs/AI_ADVISOR_PRODUCTION_RUNBOOK.md`
- `docs/AI_ADVISOR_PRODUCTION_ROLLBACK_PLAN.md`
- `docs/AI_ADVISOR_VALIDATION_CHECKLIST.md`
- `docs/START_HERE.md`
- `docs/AI_ADVISOR_UI_GUIDE.md`
- `docs/compliance/LEGAL_METROLOGY_SCOPE.md`


## Current frontend AI Advisor layout

The AI Advisor page now presents the production advisory flow in three layers:

1. **Top-level decision layer** - readiness ribbon, main decision card, process-stage causal map, and What the AI cannot see card.
2. **Role views** - Operator, Engineer, and Audit views to reduce clutter for normal users.
3. **Audit/governance layer** - Step 8 workflow audit, Step 9 pilot summary, Step 10 governance/signoffs, and raw JSON evidence.

Raw JSON is intentionally kept in Audit view so normal operator use remains simple and safe.

New documentation added for this layout:

- `docs/START_HERE.md`
- `docs/AI_ADVISOR_UI_GUIDE.md`
- `docs/compliance/LEGAL_METROLOGY_SCOPE.md`
- `docs/AI_ADVISOR_STEP3_UI_DOCUMENTATION_ALIGNMENT_NOTES.md`

## Required release work outside this container

The review container does not include the .NET SDK, so the backend build must be run in CI or a local environment with .NET SDK 8 installed before production sign-off.

Do not set `Advisor:ProductionBackendBuildVerified=true` until that build passes.
