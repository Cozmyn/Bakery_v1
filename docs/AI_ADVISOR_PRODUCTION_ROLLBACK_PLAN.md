# AI Advisor production rollback plan

## Purpose

This rollback plan disables AI Advisor runtime monitoring and returns the system to safe advisory/offline review mode without modifying production equipment.

## Immediate rollback triggers

Rollback immediately if any of the following occur:

- `GET /ai-advisor/governance/summary` reports machine-control audit rows above zero.
- Recommendation wording contains unsafe direct control instructions.
- Unsupported cause claims appear, such as material-lot, operator-specific, PLC, SCADA, HMI, or equipment-fault claims without direct integrated evidence.
- Low-confidence or `NeedsMoreEvidence` rates exceed release thresholds for the agreed monitoring window.
- Rejection rate exceeds threshold and operators/QA report low trust.
- Critical data-quality issues remain open and recommendations continue to be generated.
- Production, QA, safety, engineering, or IT/security withdraw sign-off.

## Rollback steps

1. Set `Advisor:Enabled=false`.
2. Restart the API if configuration reload is not automatic.
3. Verify `GET /ai-advisor/readiness` reports runtime disabled.
4. Stop any scheduled/background AI Advisor job if separately deployed.
5. Keep the AI Advisor page available for audit review, but do not generate new operational recommendations.
6. Preserve all AI tables, workflow audit rows, feedback rows, and data-quality issues for investigation.
7. Export or snapshot relevant recommendation, workflow, pilot, and governance summaries.
8. Review the root cause of rollback with engineering, production, QA, safety, and IT/security.
9. Adjust thresholds/templates/data contracts only after review.
10. Re-run the Step 10 governance gate before any re-enable attempt.

## Data retention during rollback

Do not delete AI Advisor audit records during rollback. Retain:

- recommendation records
- evidence JSON
- structured actions JSON
- workflow audit rows
- recommendation feedback
- outcome records
- data-quality issues
- pilot summary evidence

## Re-enable rule

Do not re-enable until:

- rollback cause is documented,
- corrective action is approved,
- frontend/backend builds pass,
- pilot/governance gates pass again,
- required sign-offs are restored.
