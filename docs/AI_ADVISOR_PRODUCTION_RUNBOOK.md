# AI Advisor production runbook

## Purpose

This runbook defines how to operate the AI Advisor as production decision support. The AI Advisor remains advisory-only. It cannot write to PLC, SCADA, HMI, recipes, production records, equipment settings, or machine controls.

## Pre-enable checklist

Do not set `Advisor:Enabled=true` until all items are complete:

1. Run backend build in an environment with .NET SDK 8.
2. Run frontend typecheck and production build.
3. Verify database migrations/schema ensure complete successfully.
4. Verify `GET /ai-advisor/readiness` returns Step 10 governance fields.
5. Verify `GET /ai-advisor/governance/summary` reports no blocking reasons.
6. Verify `GET /ai-advisor/pilot/summary` shows pilot gates accepted or formally reviewed.
7. Confirm sign-off from engineering, production, QA, safety, and IT/security.
8. Confirm `ProductionRunbookApproved=true` and `ProductionRollbackPlanApproved=true` only after the relevant owners approve this runbook and rollback plan.
9. Confirm monitoring thresholds are suitable for the production line.
10. Confirm advisor remains advisory-only and machine-control integration is absent.

## Enablement procedure

1. Keep `Advisor:Enabled=false` while validating.
2. Start the API and frontend.
3. Sign in as an admin.
4. Open the AI Advisor page.
5. Review the Step 10 production release and governance panel.
6. Resolve any blocking reasons.
7. After governance approval, set the production sign-off and approval flags from the release process.
8. Run the backend build and frontend build in CI/release environment.
9. Set build verification flags only after successful builds.
10. Set `Advisor:Enabled=true` only after the governance summary is ready for production enablement.
11. Restart the API if configuration reload is not automatic.
12. Re-open `/ai-advisor/readiness` and verify runtime status.

## Daily operational review

Review these values from `/ai-advisor/governance/summary`:

- low-confidence recommendation rate
- NeedsMoreEvidence recommendation rate
- rejection rate
- open data-quality issues
- critical open data-quality issues
- blocked workflow attempts
- machine-control audit rows
- latest data-quality issues

If any monitoring alert appears, keep recommendations advisory-only, investigate the reason, and consider disabling runtime monitoring until resolved.

## Recommendation handling

- `NeedsMoreEvidence` items are inspection/data-review guidance only.
- Do not approve `NeedsMoreEvidence` items as operational recommendations.
- Any implemented status means a human reported an external/manual action.
- Record the result after external/manual action.
- Do not describe AI output as an instruction to change equipment.

## Escalation

Escalate immediately to engineering, production, QA, safety, and IT/security if:

- machine-control audit rows are non-zero,
- direct equipment-control wording appears,
- a recommendation claims unsupported material/operator/PLC/SCADA/HMI causality,
- rejection rate or false-positive rate rises above release threshold,
- critical data-quality issues remain open.
