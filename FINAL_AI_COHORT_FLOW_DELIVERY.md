# Final delivery - AI Cohort Flow

## Safety boundary

AI Advisor remains advisory-only. It writes AI analysis, review, benchmark, and recommendation records only. It does not control PLC, SCADA, HMI, recipes, machines, line speed, process setpoints, or production equipment. Recommendations are text-only decision support for authorized humans and require manual approval.

## Existing architecture, short audit

The project is a .NET 8 Web API backend with EF Core/PostgreSQL and a React + TypeScript frontend. Existing AI services and `AnalyticsBucket20` remain in place. This delivery adds a separate AI Cohort Flow model and services so existing analytics contracts are not broken.

## Files added or modified for AI Cohort Flow

- `backend/Models/AICohortModels.cs`
- `backend/Services/AICohortFlowServices.cs`
- `backend/Data/AppDbContext.cs`
- `backend/Data/AIAdvisorModelBuilderExtensions.cs`
- `backend/Program.cs`
- `backend/Controllers/AIAdvisorController.cs`
- `backend/Database/Migrations/20260516_000009_ai_cohort_flow.sql`
- `backend/Database/Rollbacks/20260516_000009_ai_cohort_flow.rollback.sql`
- `backend.Tests/AICohortFlowServiceTests.cs`
- `frontend/src/pages/aiAdvisor.tsx`
- `frontend/src/pages/aiAdvisor.uiHelpers.mjs`
- `frontend/src/pages/aiAdvisor.ui.test.mjs`
- `docs/AI_COHORT_FLOW_IMPLEMENTATION.md`
- `IMPLEMENTATION_SUMMARY.md`
- `FINAL_AI_COHORT_FLOW_DELIVERY.md`
- `STEP2_BACKEND_HARDENING_NOTES.md`
- `STEP3_TRUST_BENCHMARKING_NOTES.md`
- `STEP4_API_REFRESH_NOTES.md`
- `STEP5_UI_NOTES.md`

## Database migrations

Created non-destructive migration:

- `backend/Database/Migrations/20260516_000009_ai_cohort_flow.sql`

Created rollback script:

- `backend/Database/Rollbacks/20260516_000009_ai_cohort_flow.rollback.sql`

The migration creates new AI tables and does not delete existing data or alter `AnalyticsBucket20`.

## Backend implementation

Added AI Cohort Flow backend capability:

- `AICohortFlowWindow`
- `AICohortPackagingMatch`
- `AIFineTuneRecommendation`
- `AICohortFlowWindowService`
- `AIPackagingCohortMatcherService`
- `AIRowBalanceAnalysisService`
- `AICohortBenchmarkService`
- `AIFineTunePredictionService`
- `AIFineTuneRecommendationService`

Added API endpoints:

- `POST /ai-advisor/cohorts/latest-20m`
- `GET /ai-advisor/cohorts/summary`
- `POST /ai-advisor/cohorts/refresh-mature`
- `GET /ai-advisor/cohorts/history`
- `POST /ai-advisor/fine-tune/review`
- `POST /ai-advisor/fine-tune/advice`
- `GET /ai-advisor/fine-tune/history`

Existing AI Advisor endpoints are preserved.

## Frontend implementation

Updated `frontend/src/pages/aiAdvisor.tsx` with:

- `Review last 20 minutes`
- `Create fine-tuning advice`
- `Refresh matured cohorts`
- latest/partial/mature/fine-tune-ready cohort summary
- trust meter and trust explanation
- P1 -> P2 -> VIS/VIES -> P3 -> packaging flow cards
- productivity and sellable productivity
- defect, P3 reject, packaging weight, underweight risk, giveaway, net loss
- row/lane balance display
- benchmark and prediction display
- no-advice explanations
- override/masterdata/approval-required display
- advisory-only safety boundary

## Tests added

Added backend tests in `backend.Tests/AICohortFlowServiceTests.cs` for:

- 20-minute P1 cohort creation
- P2/VIS mapping by `PieceSeqIndex`
- P3 strict mapping by `PieceSeqIndex`
- P3 mapping by `PieceUid`/piece link when sequence does not match
- P3 inferred mapping by time when no strict/linked match exists
- packaging matching by P3 count to `ProductsInBox`
- underweight full-box loss
- giveaway and net packaging loss
- lower trust for inferred/partial matching
- early signal low-trust behavior
- higher maturity/trust when downstream evidence arrives
- no weight-target decrease when underweight risk is too high
- cooldown/deadband for fine-tuning advice
- row/lane imbalance
- expected output in advice
- refresh of existing partial cohort after downstream data arrives
- summary fields for latest/partial/mature/low-trust/unstable cohorts

Added frontend tests in `frontend/src/pages/aiAdvisor.ui.test.mjs` for:

- maturity tier labels
- no-advice reason text
- alert severity mapping

## Validation results in this container

Executed successfully:

- `cd frontend && npm install`
- `cd frontend && npm run typecheck`
- `cd frontend && npm run build`
- `cd frontend && npm run test:ci`

Result:

- frontend typecheck: passed
- frontend production build: passed
- frontend tests: 8 passed, 0 failed

Not executed:

- `dotnet build`
- `dotnet test`

Reason: this execution environment does not have the .NET SDK installed (`dotnet` command not found). Backend tests were added, but they must be run in a .NET 8 environment before production acceptance.

## Calculation documentation

### Cohort calculation

P1 defines the physical cohort. The service reads P1 `MeasurementEvent` rows in `[BucketStartUtc, BucketEndUtc)`, derives `PieceSeqStart` and `PieceSeqEnd`, and maps P2/VIS/VIES using the same sequence range. P3 is mapped by sequence first, then by `PieceUid`/piece link, and only then inferred by time.

### P3 -> packaging matching

Packaging does not include bread identity. Matching is therefore inferred by time and product count. The matcher uses P3 count, estimated P3->packaging delay, packaging loads, packaging weights, chronological ordering, and product-count coverage tolerance. The match is stored as inferred/partial/not arrived where appropriate. The code does not claim exact bread-to-box identity.

### TrustRate

TrustRate is deterministic and combines data completeness, maturity class, matching mode, event volume, flow completeness, packaging status, latest cohort stability, benchmark sample quality, masterdata limit availability, and partial/inferred penalties.

### Underweight full-box loss

If a box is under the configured minimum, the potential loss is the full box weight, not only the gram difference:

`UnderweightFullBoxLossKg = sum(BoxWeightG for boxes where BoxWeightG < PackAverageWeightMinG) / 1000`

Value is calculated only when economic data exists. Missing economic data remains null.

### Giveaway

Giveaway is calculated against the packaging target:

`GiveawayKg = sum(max(0, BoxWeightG - PackAverageWeightTargetG)) / 1000`

Value is calculated only when product economic data exists. Missing economic data remains null.

### Expected output

Expected output is deterministic and conservative. It uses the current cohort, packaging target/min/max, underweight risk, trust state, and fine-tuning limits. Low-trust predictions explicitly state that packaging is incomplete or inferred.

## Remaining limitations

- P3 -> packaging is still inferred because packaging tables do not contain bread identity.
- P3 row/lane impact is inferred when P3 data has no row/position linkage.
- Backend build/test must be run in an external .NET 8 environment.
- This implementation does not add automatic background jobs; `refresh-mature` is exposed as an explicit API action.
- UI presents detailed cards and JSON-derived sections, but not all analytics are rendered as charts.
- No automatic production changes exist or should be added without a separate human-governed control project.

## Recommended next step after delivery

Run in a .NET 8 environment:

```bash
cd backend
dotnet build
cd ../backend.Tests
dotnet test
```

Then apply the SQL migration to a cloned test database, run the UI against that test environment, and perform QA/production-manager review before any pilot.
