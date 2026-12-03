# Bakery AI Advisor - Llama Reasoning Upgrade Report

## Executive summary

This pass upgrades the Bakery AI Advisor with a constrained Llama-powered reasoning layer on top of the already-added deterministic 10-minute historical-learning system.

The implementation keeps the accepted physical line model unchanged:

`P1 -> Proofer -> P2 -> Oven -> VIS/VIES -> Manual Sorting -> Cooler/Freezer -> P3 -> Packaging`

The Advisor remains advisory-only. Llama does not calculate industrial metrics from raw data and does not control production. Deterministic backend services continue to calculate cohorts, P1/P2 matching, row/position features, VIS/P3 alignment, encoder-based P3 windows, packaging from P3Count and ProductsPerBox, OEE/loss metrics, historical baselines, sensitivity, confidence, numeric candidates, simulations, and verification records.

Llama is added as a configurable reasoning provider that receives compact structured evidence packets, produces schema-validated operator/engineer reasoning, and is rejected or replaced with deterministic fallback when unsafe, unsupported, unavailable, or invalid.

## Architecture changes

### 1. Configurable Llama reasoning provider

Added a backend Llama provider abstraction supporting:

- Ollama-compatible endpoints;
- llama.cpp server endpoints;
- internal/generic HTTP inference endpoints.

New configuration section:

```json
"Llama": {
  "Enabled": false,
  "Provider": "Ollama",
  "Endpoint": "http://localhost:11434",
  "Model": "llama3.1",
  "MaxContextTokens": 8192,
  "Temperature": 0.1,
  "TopP": 0.9,
  "TimeoutSeconds": 30,
  "MaxEvidenceCohorts": 80,
  "ReasoningMode": "deterministic-evidence-only",
  "RequireDeterministicEvidenceOnly": true,
  "StoreReasoningTrace": true,
  "FallbackToDeterministicOnly": true
}
```

Defaults keep Llama disabled and deterministic fallback enabled.

### 2. Deterministic evidence packets

Llama receives compact evidence packets that include:

- current 10-minute P1-anchored cohort feature vector;
- P1/P2 row-position feature vectors;
- process-stage feature vectors;
- comparable historical cohort summaries;
- historical sensitivity models;
- numeric recommendation candidate;
- simulation results;
- safety gates;
- missing evidence flags.

Llama does not directly query the database.

### 3. Schema-validated Llama output

Required Llama output fields:

- `dominantIssue`
- `rootCauseHypotheses[]`
- `recommendedAction`
- `numericAdjustments[]`
- `expectedImpact`
- `confidence`
- `successProbability`
- `riskIfApplied`
- `riskIfNotApplied`
- `verificationPlan`
- `requiredHumanApproval`
- `reasonsForBlockingAction`
- `missingEvidence`
- `operatorSummary`
- `engineerAuditSummary`

Llama output is rejected if it:

- fails JSON/schema validation;
- does not require human approval;
- recommends automatic/direct production control;
- proposes numeric adjustments without deterministic evidence;
- changes the deterministic numeric adjustment value;
- proposes a parameter different from the deterministic candidate;
- proposes numeric changes with insufficient historical evidence;
- ignores underweight risk;
- proposes packaging target reduction when P3 dimensional noncompliance or underweight risk is present.

When Llama is rejected or unavailable and fallback is enabled, the system stores deterministic-only reasoning instead.

### 4. New structured persistence

Added structured persistence for:

- Llama reasoning traces;
- recommendation outcome verification;
- additional cohort packaging and productivity fields;
- additional sensitivity model metadata;
- additional numeric recommendation impact/success fields.

### 5. Operator UI update

The AI Advisor cockpit now highlights:

- current dominant issue;
- recommended numeric adjustment;
- expected improvement;
- historical sample size;
- confidence;
- success probability;
- Llama/reasoning-layer status;
- underweight risk;
- verification plan;
- compact cohort charts/cards;
- advanced JSON hidden under a details panel.

The main operator view avoids raw JSON and long technical limitations.

## New migration and rollback

Added:

- `backend/Database/Migrations/20260517_000017_ai_llama_reasoning_layer.sql`
- `backend/Database/Rollbacks/20260517_000017_ai_llama_reasoning_layer.rollback.sql`

The migration is additive and audit-preserving. It does not delete prior migration history and does not destroy packaging match history.

New tables:

- `AI_LlamaReasoningTraces`
- `AI_RecommendationOutcomeVerification`

Updated tables include:

- `AI_CohortFeatureVectors`
- `AI_HistoricalSensitivityModels`
- `AI_NumericRecommendationCandidates`

New/updated BI views include:

- `BI_AI_LlamaReasoningQuality`
- `BI_AI_HistoricalLearningCohortLossSummary`
- `BI_AI_NumericRecommendationOutcomes`

## Files modified

Backend:

- `backend/Controllers/AIAdvisorController.cs`
- `backend/Data/AIAdvisorModelBuilderExtensions.cs`
- `backend/Data/AppDbContext.cs`
- `backend/Models/AIHistoricalLearningModels.cs`
- `backend/Program.cs`
- `backend/Services/AIHistoricalLearningServices.cs`
- `backend/Services/AILlamaReasoningServices.cs`
- `backend/appsettings.json`

Database:

- `backend/Database/Migrations/20260517_000017_ai_llama_reasoning_layer.sql`
- `backend/Database/Rollbacks/20260517_000017_ai_llama_reasoning_layer.rollback.sql`

Frontend:

- `frontend/src/pages/aiAdvisor.tsx`
- `frontend/src/pages/aiAdvisor.uiHelpers.mjs`
- `frontend/src/pages/aiAdvisor.ui.test.mjs`

Tests:

- `backend.Tests/AILlamaReasoningServiceTests.cs`
- `backend.Tests/PostgreSqlIntegrationTests.cs`

Docs:

- `docs/AI_LLAMA_REASONING_LAYER.md`

## Tests added

### Backend tests added

New file:

- `backend.Tests/AILlamaReasoningServiceTests.cs`

Coverage added for:

- disabled Llama creates deterministic fallback trace;
- reasoning traces remain advisory-only;
- schema-valid Llama output is accepted only when it matches deterministic candidate evidence;
- hallucinated/unsafe Llama numeric output is rejected;
- unsafe packaging-target reduction under underweight risk falls back to deterministic reasoning.

### PostgreSQL integration test coverage expanded

Updated:

- `backend.Tests/PostgreSqlIntegrationTests.cs`

Coverage expanded for:

- `AI_LlamaReasoningTraces` table;
- `AI_RecommendationOutcomeVerification` table;
- `BI_AI_LlamaReasoningQuality` view;
- Llama trace persistence;
- recommendation outcome verification persistence.

### Frontend tests added

Updated:

- `frontend/src/pages/aiAdvisor.ui.test.mjs`
- `frontend/src/pages/aiAdvisor.uiHelpers.mjs`

Coverage added for:

- Llama reasoning validation/fallback UI states;
- concise operator summary selection;
- underweight/P3 safety gate display;
- expected improvement field mapping;
- advanced audit hidden by default remains preserved.

## Actual validation results

The following checks were run successfully in this environment:

```bash
bash scripts/ci/check_migration_inventory.sh
```

Result:

```text
[migration-inventory] PASS: 17 canonical migrations, legacy runnable inventories empty, rollbacks present
```

```bash
bash scripts/ci/check_test_inventory.sh
```

Result:

```text
Test inventory OK: backend_test_files=21 frontend_test_files=3 ai_golden_cases=10
```

Shell syntax checks passed:

```bash
bash -n scripts/ci/check_migration_inventory.sh
bash -n scripts/ci/check_test_inventory.sh
bash -n scripts/db/rollback_migration.sh
bash -n scripts/db/dry_run_migrations_against_clone.sh
```

App configuration JSON validation passed:

```bash
python3 -m json.tool backend/appsettings.json
```

Frontend validation passed:

```bash
cd frontend
npm ci
npm run typecheck
npm test -- --runInBand
npm run build
```

Results:

- `npm ci`: passed; 69 packages installed; 0 vulnerabilities reported.
- `npm run typecheck`: passed.
- `npm test -- --runInBand`: passed; 27 tests passed, 0 failed.
- `npm run build`: passed.

Governance defaults were checked and remain blocked by default:

- `Advisor:Enabled=false`
- `Advisor:ProductionEnablementApproved=false`
- `Llama:Enabled=false`
- `Llama:FallbackToDeterministicOnly=true`

## Backend and PostgreSQL validation status

Backend .NET tests were **not run** in this environment.

Reason:

```text
dotnet: command not found
```

PostgreSQL migration execution and PostgreSQL integration tests were **not run** in this environment.

Reason:

```text
psql: command not found
docker: command not found
```

Required next validation in a .NET 8 + PostgreSQL/Docker environment:

```bash
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```

Then run migration dry-run and rollback rehearsal:

```bash
BACKUP_FILE=/path/to/prod-backup.dump scripts/db/dry_run_migrations_against_clone.sh
```

## Llama integration status

Llama integration was implemented as real configurable backend code, not only as a placeholder.

Implemented:

- configurable provider options;
- Ollama-compatible HTTP call path;
- llama.cpp HTTP call path;
- internal/generic HTTP endpoint path;
- evidence-packet construction;
- schema validation;
- safety/evidence validation;
- deterministic fallback;
- reasoning trace persistence;
- operator/engineer summaries;
- frontend rendering of reasoning status and expected improvements;
- tests with stubbed HTTP provider responses.

Not live-validated here:

- a real local Ollama server;
- a real llama.cpp server;
- a production internal inference endpoint;
- model latency, token usage, or quality on real plant data.

## Important implementation notes

The deterministic layer remains the source of truth. Llama only reasons over deterministic evidence.

The implementation does not add hidden automation and does not apply any recommendation. Verification records represent human-approved external/manual actions only.

The sensitivity engine remains deterministic correlation/slope based with stage constraints and additional metadata for Llama. Advanced multivariate ML such as gradient boosting, random forest, or SHAP-style driver ranking was not implemented in this pass and should be considered a next-stage model-service enhancement after PostgreSQL-backed validation and real historical data volume are available.

## Could not be validated in this environment

- Backend compile.
- Backend unit tests.
- PostgreSQL migrations applying to a live database.
- Rollback execution against PostgreSQL.
- PostgreSQL JSONB/index/constraint behavior.
- Real Llama provider invocation.
- Large-cohort performance with thousands/millions of observations.
- Model quality against real production history.

## Safety confirmation

The AI Advisor remains advisory-only.

No code path was added that writes to PLC, SCADA, HMI, recipes, machine settings, line speed, proofer settings, oven settings, cooler/freezer settings, packaging settings, or production-control systems.

Llama does not control production. Human review and approval remain required for every change.
