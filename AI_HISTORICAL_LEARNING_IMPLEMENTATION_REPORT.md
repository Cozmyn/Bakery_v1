# Bakery AI Advisor historical learning upgrade report

## Executive summary

This pass adds a structured historical-learning layer to the Bakery AI Advisor while preserving the agreed bakery line model and the advisory-only safety boundary.

The implementation adds a 10-minute P1-anchored cohort feature store, strict P1->P2 product-sequence matching, VIS count/time-flow alignment with shuffled order allowed, encoder-speed-based VIS->P3 travel estimation, packaging calculations from P3Count and ProductsPerBox, structured row/position feature vectors, minute/stage process telemetry vectors, historical baseline comparison, sensitivity/correlation models, numeric recommendation candidates, what-if simulation records, and recommendation verification records.

The AI remains advisory-only. The code added in this pass stores analysis records and candidate recommendations only. It does not write to PLC, SCADA, HMI, recipes, machine settings, line speed, proofer settings, oven settings, cooler/freezer settings, packaging settings, or production-control systems.

## Architecture changes

### 1. 10-minute P1-anchored cohort feature store

A new service, `AICohortFeatureVectorService`, creates the new historical-learning cohort. The cohort starts at P1 and uses a 10-minute P1 source window. It stores the P1 sequence range and downstream alignment data in `AI_CohortFeatureVectors`.

The new model follows the required product-flow logic:

- P1 defines the 10-minute cohort.
- P2 is matched strict one-to-one by `PieceSeqIndex` within the P1 sequence range.
- VIS/VIES is aligned by the same sequence/count flow and accepts shuffled arrival order.
- VIS first and last timestamps are captured.
- P3 start/end are computed from VIS timestamps plus VIS-to-P3 travel distance and encoder-speed integration.
- P3 count is taken from the computed P3 arrival window.
- Manual sort loss is `VISCount - P3Count`.
- Packaging uses `floor(P3Count / ProductsPerBox)` and `P3Count % ProductsPerBox`.
- Loose products are not forced into full boxes.

### 2. Structured feature tables

The implementation adds structured tables instead of relying only on JSON evidence:

- `AI_CohortFeatureVectors`
- `AI_ProductP1P2Matches`
- `AI_RowPositionFeatureVectors`
- `AI_MinuteProcessFeatureVectors`
- `AI_ProcessStageFeatureVectors`
- `AI_HistoricalSensitivityModels`
- `AI_NumericRecommendationCandidates`
- `AI_RecommendationSimulationResults`
- `AI_RecommendationVerificationResults`

JSON fields are still kept for explanation/audit payloads, but the main reporting state and learning features are now structured columns.

### 3. P1/P2 product-level and row/position learning

`AI_ProductP1P2Matches` stores every strict P1->P2 product match for the cohort, including:

- product sequence in cohort,
- P1/P2 measurement IDs,
- row and position,
- length/width/height/volume at P1 and P2,
- dimensional deltas,
- growth percentages,
- outlier flags,
- deviation from row average,
- deviation from cohort average,
- deviation from masterdata target.

`AI_RowPositionFeatureVectors` stores row/position averages, standard deviations, coefficients of variation, target deltas, cohort-average deltas, and stability score.

This supports findings such as row/position imbalance, middle/side differences, and P1/P2 dimensional uniformity drivers.

### 4. Minute and process-stage telemetry vectors

`AI_MinuteProcessFeatureVectors` stores minute-level telemetry where available:

- proofer temperature,
- proofer humidity placeholder as missing when not available,
- proofing time,
- dough temperature from P1/P2 measurements,
- line speed,
- encoder speed,
- products/hour,
- oven zone temperatures,
- cooler/freezer temperatures,
- ambient temperature/humidity.

Each minute row records average/min/max, target/limits, out-of-range flags, severe out-of-range flags, source device, sample count, and missing-data flag.

`AI_ProcessStageFeatureVectors` aggregates the minute rows by stage and metric, including step-change magnitude and missing-minute count.

Missing telemetry remains missing. The AI does not fabricate telemetry values.

### 5. Process-stage causal map enforced in learning services

The sensitivity/recommendation layer keeps process variables tied to the correct physical stage:

- Proofer metrics are linked to P1->P2 growth/uniformity.
- Oven metrics are linked to VIS defect rate.
- Cooler/freezer metrics are linked to P3 dimensional drift.
- Packaging metrics are linked only after P3 and only from P3-derived full boxes.
- Row/lane variation can explain packaging giveaway and underweight risk.

The recommendation evidence explicitly says correlation is not automatic causality and that recommendations remain advisory-only.

### 6. Historical baseline and sensitivity layer

`AIHistoricalLearningService` compares the current cohort against comparable historical cohorts using structured filters:

- same product,
- same recipe where available,
- same line where available,
- same ProductsPerBox where available,
- mature/data-quality-approved cohorts for best baseline.

It calculates expectations for:

- P1 count per 10 minutes,
- P1->P2 growth,
- VIS defect rate,
- P3 count,
- manual sort loss,
- box average weight,
- giveaway,
- underweight count,
- OEE.

It also creates `AI_HistoricalSensitivityModels` for relationship pairs such as:

- proofer temperature -> P2 height growth,
- proofing time -> P2 volume growth,
- dough temperature -> P1/P2 dimensional stability,
- oven zone temperature -> VIS defect rate,
- line speed -> produced products/hour,
- cooler/freezer temperature -> P3 dimensional drift,
- row/lane variation -> packaging giveaway,
- manual sort loss -> OEE,
- average box weight -> giveaway,
- underweight box count -> full-box loss units.

The model stores sample size, effect direction, effect size, correlation, confidence, residual error, context, weak-correlation warnings, and insufficient-history warnings.

### 7. Numeric recommendation, simulation, and verification

`AINumericRecommendationSolverService` adds a deterministic, advisory-only numeric recommendation layer.

It creates numeric candidates only when structured sensitivity evidence is strong enough. It blocks numeric recommendations when:

- underweight boxes exist,
- P3 dimensional compliance fails,
- manual sort loss is dominant/high,
- VIS defects are dominant/high,
- historical sample size/correlation/confidence is insufficient.

Recommendations include:

- current observed value where available,
- target/proposed adjustment,
- historical sample size,
- confidence,
- expected OEE/productivity/manual-sort/VIS/giveaway impact,
- underweight safety status,
- risk level,
- reversibility,
- risk/evidence JSON,
- verification window.

`AI_RecommendationSimulationResults` stores what-if simulation output. `AI_RecommendationVerificationResults` stores the result of later verification over completed cohorts after a human-approved external action.

No service applies a change to production equipment or settings.

### 8. Operator AI page simplification

The AI page now has a new `Historical learning cockpit` section centered on action and expected value:

- current dominant issue,
- recommended numeric adjustment,
- expected improvement,
- historical evidence/sample size/confidence,
- underweight risk,
- verification status,
- compact operational summary cards for row-lane uniformity, manual sort loss, box weights, OEE/loss, and process factor correlation.

Advanced audit JSON remains available but is hidden by default under an engineering/admin-style details panel.

## New API endpoints

Added to `AIAdvisorController`:

- `POST /ai-advisor/learning/cohorts/latest-10m`
- `POST /ai-advisor/learning/cohorts/update-completed`
- `GET /ai-advisor/learning/latest`
- `POST /ai-advisor/learning/baseline/compare`
- `POST /ai-advisor/learning/sensitivity/recompute`
- `POST /ai-advisor/learning/recommendations/generate`
- `POST /ai-advisor/learning/recommendations/{candidateId}/simulate`
- `POST /ai-advisor/learning/recommendations/verify`

The existing legacy route `/ai-advisor/cohorts/latest-20m` remains for backward compatibility, but the AI learning layer now uses the 10-minute P1-anchored model.

## New database migration and rollback

Added migration:

- `backend/Database/Migrations/20260517_000016_ai_historical_learning_engine.sql`

Added rollback:

- `backend/Database/Rollbacks/20260517_000016_ai_historical_learning_engine.rollback.sql`

The migration is additive. It does not destroy audit-relevant migration history and does not destroy previously corrected packaging match history.

The migration adds:

- `ProductProcessLimits.VisToP3DistanceMeters`
- structured AI historical learning tables
- indexes for cohort lookup, product/line baselines, row/position analysis, telemetry vectors, sensitivity models, recommendations, simulation, and verification
- BI/reporting views:
  - `BI_AI_HistoricalLearningCohortLossSummary`
  - `BI_AI_ProcessTelemetryOutOfRangeByStage`
  - `BI_AI_NumericRecommendationOutcomes`
  - `BI_AI_DominantRootCausePriority`

## Files modified

Root guardrail docs:

- `IMPORTANT_AI_ADVISOR_DECISION_POLICY.md`
- `IMPORTANT_AI_COHORT_FLOW_LINE_MODEL_DO_NOT_CHANGE.md`
- `IMPORTANT_DIMENSIONAL_UNIFORMITY_AND_PACKAGING_GUARDRAIL.md`
- `IMPORTANT_OEE_LOSS_MODEL_DO_NOT_CHANGE.md`
- `IMPORTANT_PROCESS_ENVIRONMENT_CONTEXT_GUARDRAIL.md`
- `IMPORTANT_PROCESS_STAGE_CAUSAL_MAP_DO_NOT_CHANGE.md`

Backend:

- `backend/Controllers/AIAdvisorController.cs`
- `backend/Controllers/ProductConfigController.cs`
- `backend/Controllers/ProductsController.cs`
- `backend/Data/AIAdvisorModelBuilderExtensions.cs`
- `backend/Data/AppDbContext.cs`
- `backend/Database/Migrations/20260517_000016_ai_historical_learning_engine.sql`
- `backend/Database/Rollbacks/20260517_000016_ai_historical_learning_engine.rollback.sql`
- `backend/Models/AICohortModels.cs`
- `backend/Models/AIHistoricalLearningModels.cs`
- `backend/Models/ProductProcessLimits.cs`
- `backend/Program.cs`
- `backend/Services/AIAdvisorResponseDefaults.cs`
- `backend/Services/AICohortFlowServices.cs`
- `backend/Services/AIHistoricalLearningServices.cs`
- `backend/Services/DemoProductionSeeder.cs`
- `backend/Services/ProductMasterdataValidator.cs`
- `backend/Services/SeedService.cs`
- `backend/appsettings.json`

Backend tests:

- `backend.Tests/AIHistoricalLearningEngineTests.cs`
- `backend.Tests/PostgreSqlIntegrationTests.cs`

Frontend:

- `frontend/src/pages/aiAdvisor.tsx`
- `frontend/src/pages/aiAdvisor.ui.test.mjs`
- `frontend/src/pages/aiAdvisor.uiHelpers.mjs`
- `frontend/src/styles/app.css`

Docs:

- `docs/AI_ADVISOR_DECISION_POLICY.md`
- `docs/AI_ADVISOR_OPERATOR_RUNBOOK.md`
- `docs/AI_ADVISOR_UI_GUIDE.md`
- `docs/AI_ADVISOR_VALIDATION_CHECKLIST.md`
- `docs/AI_COHORT_FLOW_DIMENSIONAL_UNIFORMITY_GUARDRAIL.md`
- `docs/AI_COHORT_FLOW_LINE_MODEL_DO_NOT_CHANGE.md`
- `docs/AI_COHORT_FLOW_PROCESS_ENVIRONMENT_CONTEXT_GUARDRAIL.md`
- `docs/AI_COHORT_FLOW_PROCESS_STAGE_CAUSAL_MAP.md`
- `docs/AI_HISTORICAL_LEARNING_ENGINE.md`
- `docs/OEE_PRODUCTION_LOSS_MODEL.md`
- `docs/START_HERE.md`
- `docs/manuals/ENTERPRISE_USER_MANUAL.md`

## Tests added

Added `backend.Tests/AIHistoricalLearningEngineTests.cs` with coverage for:

- 10-minute P1-anchored cohort creation
- P1 product sequence range persistence
- P1->P2 strict product matching
- P1->P2 length/width/height/volume deltas
- row/position feature vector generation
- VIS cohort flow alignment with shuffled order allowed
- VIS first/last timestamps
- P3 window computed from VIS timestamps plus encoder-speed integration
- varying encoder speed changing arrival calculation
- `ManualSortLossCount = VISCount - P3Count`
- P3=1500 and ProductsPerBox=5 -> 300 boxes
- P3=1503 and ProductsPerBox=5 -> 300 boxes and 3 loose products
- packaging box-weight metrics from expected full boxes
- discarded dough batch virtual products from ProductsPerBatch
- insufficient-history recommendation block
- sufficient-history numeric recommendation allow path
- underweight risk blocking packaging target reduction
- simulation and verification persistence

Expanded `backend.Tests/PostgreSqlIntegrationTests.cs` to check:

- canonical migration inventory
- rollbacks exist
- JSONB fields
- active deviation partial unique index
- new historical learning tables
- new BI views
- feature vector persistence
- recommendation verification persistence

Added frontend helper tests for:

- simplified 10-minute P1-anchored AI page copy
- recommendation panel status mapping
- expected improvement summary
- advanced audit hidden by default
- underweight and insufficient-history warning behavior

## Actual validation results

Successfully ran:

```bash
bash scripts/ci/check_migration_inventory.sh
```

Result:

```text
[migration-inventory] PASS: 16 canonical migrations, legacy runnable inventories empty, rollbacks present
```

Successfully ran:

```bash
bash scripts/ci/check_test_inventory.sh
```

Result:

```text
Test inventory OK: backend_test_files=20 frontend_test_files=3 ai_golden_cases=10
```

Successfully ran shell syntax checks:

```bash
bash -n scripts/ci/check_migration_inventory.sh
bash -n scripts/ci/check_test_inventory.sh
bash -n scripts/db/rollback_migration.sh
bash -n scripts/db/dry_run_migrations_against_clone.sh
```

Successfully ran frontend install and checks:

```bash
cd frontend
npm ci
npm run typecheck
npm test -- --runInBand
npm run build
```

Frontend results:

- `npm ci`: passed, 69 packages installed, 0 vulnerabilities reported.
- `npm run typecheck`: passed.
- `npm test -- --runInBand`: passed, 24 tests passed and 0 failed.
- `npm run build`: passed.

Verified JSON config parses successfully:

```bash
python3 -c 'import json; json.load(open("backend/appsettings.json"))'
```

Verified governance defaults remain blocked:

- `Advisor:Enabled=false`
- `Advisor:ProductionEnablementApproved=false`
- production signoff gates remain required/false by default.

## Could not be validated in this environment

Backend .NET tests were **not run** because the .NET SDK is not installed in this environment:

```text
dotnet: command not found
```

PostgreSQL migration execution and PostgreSQL integration tests were **not run** because PostgreSQL and Docker are not available in this environment:

```text
psql: command not found
docker: command not found
```

Therefore, I do not claim backend tests pass. The backend tests and PostgreSQL integration tests were added and should be run in a .NET 8 + PostgreSQL/Docker environment.

Required next validation:

```bash
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```

Then run PostgreSQL migration dry-run and rollback rehearsal:

```bash
BACKUP_FILE=/path/to/prod-backup.dump scripts/db/dry_run_migrations_against_clone.sh
```

## Safety statement

The AI Advisor remains advisory-only.

This implementation does not add any code path that writes or pushes changes to PLC, SCADA, HMI, recipes, machine settings, line speed, proofer settings, oven settings, cooler/freezer settings, packaging settings, or production-control systems.

Numeric recommendations are stored as human-review candidates. Simulation is read-only. Verification records measure outcome after a human-approved external/manual action.
