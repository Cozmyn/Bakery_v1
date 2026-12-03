# AI Advisor Step 7 report - advisory-only text recommendation engine

## Status

Implemented in this ZIP.

## Purpose

Step 7 converts deterministic root-cause candidates from Step 6 into safe, text-only production recommendations. The AI Advisor remains a read-only production intelligence layer from the point of view of equipment and process control.

The recommendation engine:

- reads deviations and root-cause candidates,
- creates one advisory recommendation per deviation when evidence exists,
- writes only to AI-owned tables,
- includes evidence, confidence, risk, approval requirement, and follow-up KPI,
- uses deterministic templates rather than free-form machine-control instructions,
- explicitly states that all production actions must be performed manually by authorized personnel outside the AI Advisor.

## Files added

- `backend/Services/AIRecommendationService.cs`

## Files updated

- `backend/Program.cs`
- `backend/Controllers/AIAdvisorController.cs`
- `frontend/src/pages/aiAdvisor.tsx`
- `docs/AI_ADVISOR_IMPLEMENTATION_PLAN.md`
- `docs/AI_ADVISOR_INTEGRATION_NOTES.md`

## Backend endpoints added

```text
GET  /ai-advisor/recommendations/summary
GET  /ai-advisor/recommendations
POST /ai-advisor/generate-recommendations
```

`POST /ai-advisor/generate-recommendations` is admin-only.

## Recommendation behavior

The service creates recommendation records in `AI_Recommendations` only when a deviation already has root-cause candidates.

If no root-cause evidence exists, the service skips the deviation and returns a message explaining that root causes must be scored first.

## Recommendation fields populated

- title
- summary
- recommended action
- expected impact
- follow-up KPI
- action type
- risk level
- confidence score
- confidence level
- approval required
- status
- evidence JSON
- structured actions JSON
- safety notes

## Advisory-only safety boundary

Every recommendation includes this principle:

```text
The AI Advisor provides text guidance only. Authorized personnel must decide and perform any production action outside this system.
```

The system does not implement and must not implement:

- machine-control endpoints,
- PLC/SCADA writes,
- automatic line-speed changes,
- automatic oven/proofer/cooler/freezer changes,
- automatic production stop/start commands,
- automatic recipe or run modification.

## Examples of generated recommendation types

- check proofer
- check oven
- check packaging
- check maintenance context
- quality hold/review
- environmental review
- manual material check
- inspect only
- review whether manual speed adjustment is appropriate under normal plant procedure

Even the speed-related recommendation is text-only and says that the AI cannot change speed.

## Frontend additions

The AI Advisor page now shows:

- recommendation counts,
- pending/approved/implemented/rejected counts,
- risk breakdown,
- latest recommendations,
- an admin button to generate recommendations,
- the last recommendation-generation result,
- repeated advisory-only safety wording.

## Not implemented yet

Step 7 does not yet add the full recommendation workflow actions:

- acknowledge,
- approve,
- reject,
- mark implemented,
- feedback,
- outcome measurement.

Those are planned for Step 8.
