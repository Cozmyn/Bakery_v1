# Demo AI Advisor Backend Contract Fix

## Problem

The AI Advisor UI was hardened with React fallbacks, but backend summary endpoints could still return partial error-only objects such as:

```json
{
  "error": true,
  "component": "workflowAuditSummary",
  "message": "..."
}
```

That shape is not compatible with the normal AI Advisor contract. The frontend expects stable nested objects such as `workflowAuditSummary.policy.actorTimestampRule`, `productionGovernanceSummary.releaseGovernancePolicy`, and arrays for sign-offs, recommendations, transitions, and KPI rows.

## Fix

Added `backend/Services/AIAdvisorResponseDefaults.cs`.

The backend now returns complete default response objects for AI Advisor summary endpoints even when the database is empty, a component is temporarily unavailable, or a summary query throws during startup/demo seeding.

Default responses include:

- all expected nested policy objects
- empty arrays instead of missing arrays
- zero numeric counters instead of missing counters
- advisory-only safety boundary text
- error/message metadata when the default was caused by an exception

## Endpoints covered

The following direct endpoints now use the same safe backend contract logic as `/ai-advisor/readiness`:

- `/ai-advisor/features/summary`
- `/ai-advisor/benchmarks/summary`
- `/ai-advisor/live/summary`
- `/ai-advisor/deviations/summary`
- `/ai-advisor/root-causes/summary`
- `/ai-advisor/recommendations/summary`
- `/ai-advisor/workflow/audit-summary`
- `/ai-advisor/pilot/summary`
- `/ai-advisor/governance/summary`

## Why this is not just a frontend workaround

The backend now owns the API response contract. The UI fallbacks remain useful as a last safety layer, but the normal backend behavior is now to emit a stable schema.

## Expected UI result

The AI Advisor should render pending/empty states instead of crashing when demo AI history is still being created or if one AI summary component is not ready yet.
