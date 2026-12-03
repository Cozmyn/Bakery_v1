# AI Advisor production Step 8 - human workflow and audit

Step 8 strengthens the human authority layer around AI Advisor recommendations. The AI Advisor remains advisory-only: it records acknowledgement, approval, rejection, feedback, external/manual implementation, and closure decisions, but it does not perform production actions or write to machines, recipes, PLCs, SCADA, HMIs, or equipment settings.

## Production goal

Every recommendation decision must be traceable. The system must show who acted, when they acted, what status changed, and whether the action was allowed or blocked by policy.

## Implemented changes

### 1. Dedicated workflow audit table

Added `AI_RecommendationWorkflowAudit` as a separate audit trail for recommendation state transitions.

Each audit row stores:

- recommendation id,
- transition type,
- previous status,
- new status,
- actor,
- UTC timestamp,
- policy decision,
- actor comment,
- rejected reason when present,
- result after external/manual action when present,
- advisory-only flag,
- machine-control-allowed flag,
- external/manual-action-only flag,
- structured evidence JSON.

This supplements `AI_RecommendationFeedback`, which remains the human feedback and comment store.

### 2. Stronger implementation rule

`MarkImplemented` now requires a result-after-action note. This prevents implementation from being treated as an automatic system action.

The production interpretation is now explicit:

> Implemented means a human reported an external/manual action only.

The workflow response and audit row record that the AI Advisor did not perform the action.

### 3. Blocked workflow attempts are auditable

Blocked attempts are written with `PolicyDecision=Blocked`, including attempts such as:

- approval from an invalid status,
- approval of `NeedsMoreEvidence` guidance,
- implementation of `NeedsMoreEvidence` guidance,
- implementation without approval when approval is required,
- implementation without a result-after-action note.

### 4. New workflow audit summary

Added `GET /ai-advisor/workflow/audit-summary`.

The readiness endpoint also includes:

- `workflowAuditSummary`,
- `workflowAuditPolicy`.

The summary exposes:

- total workflow audit rows,
- transitions in the last 24 hours,
- manual external implementation records,
- blocked workflow attempts,
- missing actor rows,
- missing timestamp rows,
- machine-control audit rows,
- latest workflow audit rows,
- transition type counts.

### 5. Recommendation detail includes audit history

`GET /ai-advisor/recommendations/{id}` now returns the recommendation's workflow audit trail together with feedback and outcome rows.

### 6. Frontend visibility

The AI Advisor Audit view now includes a Step 8 workflow audit panel showing:

- audit row count,
- last-24-hour transition count,
- manual external implementation count,
- blocked attempt count,
- missing actor/timestamp count,
- machine-control row count,
- transition type badges,
- the actor/timestamp rule,
- the implementation rule.

The UI also refuses to call the implementation endpoint when the user leaves the result-after-action note empty.

## Acceptance criteria status

| Criterion | Status |
|---|---|
| Every transition records actor and timestamp | Complete |
| Implemented means "human reported an external/manual action" only | Complete |
| Audit logs are retained and reviewable | Complete |

## Safety boundary

The workflow service writes only to AI-owned workflow, feedback, and audit records. It does not call or write to production-control systems.

The AI Advisor cannot:

- modify machine settings,
- change recipes,
- write to PLCs,
- write to SCADA,
- write to HMIs,
- start or stop equipment,
- execute production actions.

## Validation notes

Run these checks in a full backend environment:

1. `GET /ai-advisor/readiness` returns `workflowAuditSummary` and `workflowAuditPolicy`.
2. `GET /ai-advisor/workflow/audit-summary` returns workflow transition counts.
3. Acknowledge/approve/reject/feedback/close actions create rows in `AI_RecommendationWorkflowAudit`.
4. Mark implemented requires a result-after-action note.
5. Mark implemented creates `TransitionType=IMPLEMENTED_EXTERNALLY` and `ExternalManualActionOnly=true`.
6. Approval or implementation of `NeedsMoreEvidence` creates a blocked audit row and returns `400`.
7. No workflow audit row has `MachineControlAllowed=true`.

## Known limitation from this environment

Backend compilation still requires a local environment with .NET SDK 8 installed. Frontend checks can be run in this review container.
