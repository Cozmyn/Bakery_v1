# AI Advisor Step 3 - UI documentation alignment notes

## Scope

This Step 3 update aligns documentation with the current AI Advisor UI after the layout and governance-panel changes.

No backend or database files were changed for this step.

## Documentation added

- `docs/START_HERE.md` - first navigation point for users and release owners.
- `docs/AI_ADVISOR_UI_GUIDE.md` - current AI Advisor screen guide.
- `docs/compliance/LEGAL_METROLOGY_SCOPE.md` - legal-metrology boundary and required evidence.

## Documentation updated

- `README.md`
- `docs/manuals/ENTERPRISE_USER_MANUAL.md`
- `docs/AI_ADVISOR_OPERATOR_RUNBOOK.md`
- `docs/AI_ADVISOR_VALIDATION_CHECKLIST.md`
- `docs/AI_ADVISOR_FINAL_PACKAGE_NOTES.md`
- `docs/AI_ADVISOR_PRODUCTION_STEP8_HUMAN_WORKFLOW_AUDIT_REPORT.md`
- `docs/AI_ADVISOR_PRODUCTION_STEP9_EXPERT_PILOT_REPORT.md`
- `docs/AI_ADVISOR_PRODUCTION_STEP10_RELEASE_GOVERNANCE_REPORT.md`

## Current UI truth

The AI Advisor page now has:

- top readiness ribbon,
- main decision card,
- process-stage causal map,
- What the AI cannot see card,
- Operator / Engineer / Audit views,
- Step 8 workflow audit panel in Audit view,
- Step 9 controlled expert pilot panel in Audit view,
- Step 10 governance gate and signoffs in Audit view,
- raw JSON limited to Audit view.

## Important limits kept explicit

The documentation now keeps these boundaries explicit:

- advisory-only AI;
- no machine control;
- no backend/database change in this UI/documentation package;
- legal metrology is operational visibility only, not certified compliance;
- missing material lot, operator identity, PLC/fault-code, checkweigher, water-temperature, and equipment-state inputs limit causal claims.
