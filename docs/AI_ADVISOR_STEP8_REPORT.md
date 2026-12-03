# AI Advisor Step 8 report - advisory-only recommendation workflow

Status: implemented in `bakery_ai_advisor_step8_full.zip`.

## Scope

Step 8 adds the human workflow around AI recommendations. It does not add machine-control capability. The AI Advisor remains a read-only production intelligence system that writes only to AI-owned analysis, recommendation, feedback, and workflow tables.

## Backend additions

Added:

- `backend/Services/AIRecommendationWorkflowService.cs`

Updated:

- `backend/Program.cs`
- `backend/Controllers/AIAdvisorController.cs`
- `frontend/src/pages/aiAdvisor.tsx`
- `docs/AI_ADVISOR_IMPLEMENTATION_PLAN.md`

## New backend endpoints

Recommendation detail:

- `GET /ai-advisor/recommendations/{id}`

Workflow actions:

- `POST /ai-advisor/recommendations/{id}/acknowledge`
- `POST /ai-advisor/recommendations/{id}/approve`
- `POST /ai-advisor/recommendations/{id}/reject`
- `POST /ai-advisor/recommendations/{id}/implemented`
- `POST /ai-advisor/recommendations/{id}/feedback`
- `POST /ai-advisor/recommendations/{id}/close`

Admin-only:

- `POST /ai-advisor/recommendations/{id}/approve`

Operator or admin:

- acknowledge
- reject
- mark implemented
- feedback
- close

## Workflow status behavior

Supported states are already stored as strings in `AI_Recommendations.Status`:

- `Pending`
- `Acknowledged`
- `Approved`
- `Rejected`
- `Implemented`
- `Measured`
- `Closed`
- `Expired`

Step 8 implements these practical transitions:

- `Pending` -> `Acknowledged`
- `Pending` or `Acknowledged` -> `Approved` by admin
- `Pending`, `Acknowledged`, or `Approved` -> `Rejected`
- `Approved` -> `Implemented`
- `Implemented` or `Rejected` -> `Closed`

Feedback can be attached to any non-deleted recommendation.

## Advisory-only limitation

The `Implemented` action means only this:

> A human reported that an external/manual action was performed outside the AI Advisor.

It does not mean the AI system performed the action.

The Step 8 service explicitly states that it never modifies:

- machines
- equipment settings
- recipes
- production records
- PLCs
- SCADA
- HMIs
- production controls

## Data written by Step 8

Step 8 writes to:

- `AI_Recommendations`
- `AI_RecommendationFeedback`

It does not write to production-control tables or machine-control systems.

## Frontend additions

The AI Advisor page now shows workflow buttons in the recommendation table:

- Ack
- Approve
- Reject
- Mark implemented
- Feedback
- Close

The frontend uses the existing API helper pattern:

```ts
api(path, token, init)
```

## Validation performed

Frontend validation was run successfully:

```bash
cd frontend
npm ci
npm run typecheck
npm run build
```

Backend build was not run in this environment because the `.NET SDK` is not installed. Validate locally:

```bash
cd backend
dotnet restore
dotnet build
```

## Next step

Step 9 should finalize the frontend, documentation, validation checklist, and final ZIP package.
