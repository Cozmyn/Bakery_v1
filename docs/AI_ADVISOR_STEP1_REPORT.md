# AI Advisor Step 1 implementation report

## Summary

Step 1 prepares the full bakery project for AI Advisor implementation without enabling runtime AI behavior.

This ZIP contains:
- A full project copy.
- A new frontend route: `/ai-advisor`.
- A placeholder AI Advisor page that calls a backend readiness endpoint.
- A backend readiness endpoint: `GET /ai-advisor/readiness`.
- Disabled-by-default AI Advisor configuration.
- Documentation for staged implementation.

## Files changed

### Frontend

- `frontend/src/app.tsx`
  - Added lazy import for `AIAdvisorPage`.
  - Added route key `aiAdvisor`.
  - Added navigation item `/ai-advisor`.
  - Added render case for the page.

- `frontend/src/pages/aiAdvisor.tsx`
  - Added safe Step 1 placeholder page.
  - Uses the existing `api(path, token, init)` helper.
  - Does not use the incompatible `api.get()` / `api.post()` style from the external AI package.

### Backend

- `backend/Controllers/AIAdvisorController.cs`
  - Added `GET /ai-advisor/readiness`.
  - Requires the existing `OperatorOrAdmin` authorization policy.
  - Reports configuration readiness only.
  - Does not start AI services or create recommendations.

- `backend/appsettings.json`
  - Added disabled `Advisor` section.
  - Added empty `Anthropic` and `Sensors` sections.

### Environment

- `.env.example`
  - Added AI Advisor configuration placeholders.

### Documentation

- `docs/AI_ADVISOR_IMPLEMENTATION_PLAN.md`
- `docs/AI_ADVISOR_STEP1_REPORT.md`
- `docs/AI_ADVISOR_DATA_CONTRACT.md`
- `docs/AI_ADVISOR_INTEGRATION_NOTES.md`

## Important Step 1 decisions

### Runtime AI remains disabled

`Advisor:Enabled` is set to `false`. This prevents confusion: the frontend shell is visible, but there are no live AI calculations yet.

### No database schema changes yet

Database tables will be added in Step 2 after approval.

### No LLM integration yet

`Anthropic:ApiKey` is present as a placeholder only. The backend does not call any LLM in Step 1.

### No sensor ingestion endpoint yet

`Sensors:ApiKey` is present as a placeholder only. Sensor ingestion will be handled in a later approved step if needed.

## Known issues from the external AI Advisor package that are intentionally not integrated yet

The uploaded external AI Advisor package contains model and integration mismatches. These must be corrected during later implementation steps before any of that code is used:

- `WeightG` should be `EstimatedWeightG` in this project.
- `OperatorEvent.EventType` and `OperatorEvent.Payload` do not exist; this project uses `Type`, `ReasonCode`, and `Comment`.
- Product tolerance fields must use this project's min/max fields.
- Environmental event mapping must not use keyless EF insertion.
- Hosted service registration must avoid duplicate instances.
- Recommendation status should be returned as explicit strings in DTOs.
- Baseline computation must preserve run identity for metric values.
- LLM output must not be used as the source of truth for root-cause decisions.

## How to test Step 1 manually

1. Start the backend and frontend normally.
2. Log in as Operator or Admin.
3. Open `/ai-advisor` from the sidebar.
4. Confirm the page loads.
5. Confirm the readiness card says the AI Advisor shell is installed but runtime services are disabled.
6. Confirm `GET /ai-advisor/readiness` returns JSON.

Expected response status: 200 for authenticated Operator/Admin users.

## Validation performed in this environment

- Frontend TypeScript check: passed with `npm run typecheck`.
- Frontend production build: attempted, but the local dependency install produced an incomplete `victory-vendor` package used by Recharts. This appears to be an environment/package-install issue and not caused by the AI Advisor Step 1 code, because TypeScript compilation passed and the missing package is a third-party dependency of existing Recharts charts.
- Backend build: not executed because the container does not have the `dotnet` SDK installed.

Recommended local validation after download:

```bash
cd frontend
npm ci
npm run typecheck
npm run build

cd ../backend
dotnet restore
dotnet build
```
