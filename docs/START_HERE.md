# Start here - Bakery AI Advisor project

Use this page as the first navigation point for operators, engineers, QA, auditors, and release owners.

## 1. What this system is

Bakery Line is an industrial production visibility platform with an advisory-only AI Advisor. The AI Advisor reads existing production data, summarizes production windows, compares them with benchmarks, detects deviations, explains likely evidence, and creates human-reviewable advice drafts.

It does not control machines, PLCs, SCADA, HMI, recipes, oven/proofer settings, line speed, packaging equipment, or production records.

## 2. Fast path by role

| Role | Start with | Then read |
|---|---|---|
| Operator | `docs/AI_ADVISOR_OPERATOR_RUNBOOK.md` | `docs/AI_ADVISOR_UI_GUIDE.md` |
| Production manager | `docs/manuals/ENTERPRISE_USER_MANUAL.md` | `docs/AI_ADVISOR_VALIDATION_CHECKLIST.md` |
| Process / industrial engineer | `docs/AI_COHORT_FLOW_PROCESS_STAGE_CAUSAL_MAP.md` | `docs/AI_ADVISOR_DECISION_POLICY.md` |
| QA / compliance | `docs/compliance/LEGAL_METROLOGY_SCOPE.md` | `docs/validation/FOOD_SAFETY_VALIDATION_PACKAGE.md` |
| IT / release owner | `docs/PRODUCTION_OPERATIONS_RUNBOOK.md` | `docs/INCIDENT_RESPONSE_RUNBOOK.md` |
| Security / compliance reviewer | `docs/SECURITY_REVIEW_CHECKLIST.md` | `docs/PERFORMANCE_AND_LOAD_TEST_PLAN.md` |
| Auditor | `docs/AI_ADVISOR_PRODUCTION_STEP8_HUMAN_WORKFLOW_AUDIT_REPORT.md` | `docs/AI_ADVISOR_PRODUCTION_STEP10_RELEASE_GOVERNANCE_REPORT.md` |

## 3. Current AI Advisor UI

The current AI Advisor page is organized around three views:

| View | Purpose |
|---|---|
| Operator | Main decision, advice/no-advice state, and recent cohort history |
| Engineer | Data quality, process context, decision priority details, benchmarks, row balance, packaging match, and prediction |
| Audit | Step 8 workflow audit, Step 9 pilot summary, Step 10 governance/signoffs, and raw JSON evidence |

The top of the page also includes:

- AI readiness ribbon
- main decision card
- process-stage causal map
- What the AI cannot see card
- safer action buttons such as **Analyze latest 10-minute cohort**, **Check advice readiness**, **Request advice draft**, and **Update completed windows**

## 4. Validation before production use

Before production use, complete:

1. `docs/AI_ADVISOR_VALIDATION_CHECKLIST.md`
2. `docs/AI_ADVISOR_PRODUCTION_RUNBOOK.md`
3. `docs/AI_ADVISOR_PRODUCTION_ROLLBACK_PLAN.md`
4. `docs/compliance/LEGAL_METROLOGY_SCOPE.md`
5. Step 10 governance review in the AI Advisor Audit view

Do not enable background monitoring until the Step 10 governance gate is reviewed and release owners approve production enablement.

## 5. Known limits that must stay visible

The AI Advisor must not claim exact causes or compliance evidence when required data is unavailable. Current important unavailable or limited inputs include material lot, operator identity, PLC/SCADA/HMI fault codes, checkweigher evidence, water temperature, equipment state, and legal-metrology calibration evidence.

The UI should present these as trust boundaries, not as hidden implementation details.

Current AI learning base: 10-minute P1-anchored cohorts. Legacy 20-minute analytics/reporting buckets may remain for historical dashboards, but AI learning and numeric recommendations must use the P1-anchored 10-minute flow model.


## 6. Production readiness entry points

Phase 6 adds the production-readiness package for deployment, operations, incident response, security review, and performance validation:

- `docs/PRODUCTION_OPERATIONS_RUNBOOK.md`
- `docs/INCIDENT_RESPONSE_RUNBOOK.md`
- `docs/PERFORMANCE_AND_LOAD_TEST_PLAN.md`
- `docs/SECURITY_REVIEW_CHECKLIST.md`
- `scripts/ops/production_preflight.sh`
- `scripts/ops/collect_diagnostics.sh`
- `scripts/ops/live_realtime_probe.py`

Use these before production go-live and when collecting incident evidence. They complement, rather than replace, the AI Advisor-specific runbooks and rollback documents.
