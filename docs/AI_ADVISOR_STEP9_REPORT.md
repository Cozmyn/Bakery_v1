# AI Advisor Step 9 report - final advisory-only integration package

## Summary

Step 9 finalizes the AI Advisor MVP package for pilot validation. It does not add autonomous control. The system remains an advisory-only production intelligence layer.

The AI Advisor can:

- read existing production data,
- create historical run feature snapshots,
- compute product benchmarks,
- create live feature windows,
- detect live deviations,
- score likely root-cause candidates from deterministic evidence,
- generate safe text recommendations,
- record human acknowledgement, approval, rejection, implementation notes, feedback, and closure.

The AI Advisor cannot:

- modify machines,
- change equipment settings,
- change oven, proofer, line-speed, packaging, or recipe values,
- write commands to PLC/SCADA/HMI/equipment,
- start or stop equipment,
- perform any machine-control action.

## Step 9 updates

### Backend

Updated `AIAdvisorController` readiness status to Step 9 and replaced the old "next step" with a pilot-validation instruction.

No new machine-control endpoints were added.

### Frontend

Updated the AI Advisor page wording to describe the finalized Step 9 MVP package. The page now makes it clear that the package is ready for validation and that runtime monitoring should only be enabled after local tests.

### Documentation

Added the final validation and release documents:

- `docs/AI_ADVISOR_STEP9_REPORT.md`
- `docs/AI_ADVISOR_VALIDATION_CHECKLIST.md`
- `docs/AI_ADVISOR_OPERATOR_RUNBOOK.md`
- `docs/AI_ADVISOR_FINAL_PACKAGE_NOTES.md`

Updated:

- `docs/AI_ADVISOR_IMPLEMENTATION_PLAN.md`
- `docs/AI_ADVISOR_INTEGRATION_NOTES.md`
- `README.md`

## Recommended pilot flow

1. Build backend locally.
2. Build frontend locally.
3. Start Docker stack from a clean or known-good database.
4. Log in as Admin.
5. Open `/ai-advisor`.
6. Confirm readiness endpoint returns Step 9.
7. Generate missing historical snapshots.
8. Recalculate product benchmarks.
9. Start or select an active run.
10. Create latest live window.
11. Detect deviations.
12. Score root causes.
13. Generate recommendations.
14. Walk one recommendation through acknowledge, approve, implemented, feedback, and close.
15. Review data-quality issues and false positives before enabling `Advisor:Enabled=true`.

## Go-live recommendation

Keep `Advisor:Enabled=false` until the team completes the validation checklist. Use manual admin buttons first. After confidence is acceptable, enable the background worker for selected pilot conditions only.

