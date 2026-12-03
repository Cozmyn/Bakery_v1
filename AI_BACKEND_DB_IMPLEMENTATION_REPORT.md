# AI Logic, Backend, and Database Hardening Implementation Report

## Executive summary

This pass implements the requested backend, AI-logic, and database hardening while preserving the accepted line model:

- P1 defines the 20-minute cohort.
- P2 remains strict 1-to-1 with P1 where that check is valid.
- VIS/VIES remains a count/time-aligned cohort after P2, not a physical identity matching problem.
- P3 remains count/time after VIS and manual sorting.
- Manual sorting loss remains `VISCount - P3Count`.
- Packaging remains count-based from `P3Count` and `ProductsPerBox`.
- No VIS identity mode, P3 one-to-one tracking, packaging independent time-window identity model, or bread-to-box identity was introduced.
- The AI Advisor remains advisory-only and still does not write to PLC, SCADA, HMI, recipes, machine settings, line speed, temperature settings, proofing settings, oven settings, packaging settings, or production-control targets.

The largest changes are canonical migration consolidation, stronger masterdata/live-input validation, DB-enforced active deviation deduplication, structured AI reporting fields, live width/height deviation support, historical quantity-basis separation, root-cause candidate versioning, rollback-script hardening, and BI/operator reporting views.

## Implementation status by requested item

| Item | Status | Notes |
|---|---:|---|
| A. Consolidate database migration source of truth | Implemented | Canonical tree is now `backend/Database/Migrations` and `backend/Database/Rollbacks`. Legacy SQL was moved to `db/deprecated_inventory_snapshot` for audit traceability. CI/check scripts fail if legacy live inventories contain SQL. |
| B. Stronger masterdata/process/tolerance validation | Implemented | Added central validator and applied it to product, process limits, tolerance, segment, recipe, product publish/readiness, and governance readiness. |
| C. Stronger live telemetry and packaging input validation | Implemented | Hard physical-limit violations are rejected/quarantined. Plausible but process-out-of-range values are accepted as evidence. Source/device ID is normalized and checked. |
| D. DB-enforced active deviation deduplication | Implemented | Added PostgreSQL partial unique index for active `Open`/`Acknowledged` deviations by `DedupeKey`. Application catches unique violation as a suppressed duplicate. |
| E. Structured AI reporting fields | Implemented | Added and used structured fields for reliability, evidence, benchmark gate, data quality, recommendation version, root-cause version, and decision policy. Removed fragile service/reporting checks based on `EvidenceJson.Contains(...)` and `StructuredActionsJson.Contains(...)`. |
| F. Complete live width/height deviation path | Implemented | Added live P1/P2/P3 width and height fields, populated them, added detection metrics, and added tests. |
| G. Separate historical quantity bases | Implemented | Added explicit P1/P2/VIS/P3/packaged/manual-sort quantity bases. New snapshots no longer label P1/P2 fallback as final sellable output. |
| H. Convert golden replay tests into real pipeline tests | Partially implemented, with expanded executable coverage | The fixture now contains 10 required cases. Executable coverage was added across `AIAdvisorGoldenReplayTests`, `AICohortFlowServiceTests`, `AIProcessStageContextTests`, `AIRootCauseVersioningTests`, `MasterdataAndLiveValidationTests`, `OeeBucketModeTests`, and `PostgreSqlIntegrationTests`. Backend execution could not be validated here because .NET SDK is unavailable. |
| I. Add PostgreSQL integration tests | Implemented as env-gated tests | Added `PostgreSqlIntegrationTests.cs`, using `BAKERY_PG_TEST_CONNECTION`. CI now sets that variable. Local execution was not possible here. |
| J. Version root-cause recalculation instead of deleting | Implemented | Forced recalculation supersedes old candidates and creates a new candidate batch/version. Historical records are retained. |
| K. Harden rollback script quoting | Implemented | Rollback script validates IDs/paths/approval fields and uses safe psql variable quoting for rollback audit inserts. |
| L. Keep governance blocked by default | Preserved | `Advisor:Enabled=false`, `ProductionEnablementApproved=false`, and production signoff gates remain blocked by default. |
| M. Add operator/BI-ready summaries | Implemented | Added BI views for no-advice reasons, outcomes, cohort losses, process telemetry out-of-range, data quality issues, discarded dough virtual product loss, dominant root causes, and dominant priorities. |

## Key code changes

### Migration and rollback consolidation

Modified/added:

- `backend/Database/Migrations/20260517_000015_ai_backend_db_hardening.sql`
- `backend/Database/Rollbacks/20260517_000015_ai_backend_db_hardening.rollback.sql`
- `scripts/ci/check_migration_inventory.sh`
- `scripts/db/dry_run_migrations_against_clone.sh`
- `scripts/db/rollback_migration.sh`
- `.github/workflows/ci.yml`
- `.github/workflows/release-evidence.yml`
- `db/README.md`
- `db/migrations/README.md`
- `db/rollbacks/README.md`
- `docs/STEP5_VERSIONED_DATABASE_MIGRATIONS.md`
- `docs/STEP9_ARCHITECTURE_HARDENING.md`
- `docs/DBA_ROLLBACK_PROCEDURE.md`

What changed:

- Canonical migration source of truth is `backend/Database/Migrations`.
- Canonical rollback source of truth is `backend/Database/Rollbacks`.
- Legacy `db/migrations/*.sql` and `db/rollbacks/*.sql` files were moved to `db/deprecated_inventory_snapshot` instead of deleted.
- CI and release evidence workflows now validate migration inventory consistency.
- Dry-run migration script now runs the canonical inventory check.
- Rollback script defaults to canonical rollback files and validates input.
- Packaging match history remains audit-preserving and is not destroyed by rollback logic.

### New migration `20260517_000015_ai_backend_db_hardening.sql`

Adds:

- Live width/height fields on `AI_LiveWindowFeatures`.
- Explicit historical quantity bases on `AI_RunFeatureSnapshots`:
  - `ProducedQuantityP1`
  - `ConfirmedQuantityP2`
  - `InspectedQuantityVIS`
  - `P3Quantity`
  - `PackagedFullBoxCount`
  - `PackagedProductEquivalent`
  - `ManualSortLossQuantity`
  - `SellableQuantityBasis`
  - `QuantityBasisJson`
- Structured reporting/governance fields on AI deviation, root-cause, recommendation, cohort, and fine-tune tables.
- Root-cause candidate batch/version/superseded fields.
- Active deviation partial unique index:
  - `UX_AI_DeviationEvents_Active_DedupeKey`
- Unique tolerance guard:
  - `UX_ProductTolerances_Product_Point`
- BI/operator views:
  - `BI_AI_NoAdviceReasons`
  - `BI_AI_RecommendationOutcomes`
  - `BI_AI_CohortLossSummary`
  - `BI_AI_DataQualityIssues`
  - `BI_AI_ProcessTelemetryOutOfRange`
  - `BI_AI_DiscardedDoughVirtualProductLoss`
  - `BI_AI_DominantRootCauses`
  - `BI_AI_DominantPriorities`

### Masterdata/process/tolerance validation

Modified/added:

- `backend/Services/ProductMasterdataValidator.cs`
- `backend/Controllers/ProductConfigController.cs`
- `backend/Controllers/ProductsController.cs`
- `backend/Controllers/RecipesController.cs`
- `backend/Services/AIAdvisorProductionGovernanceService.cs`

What changed:

- Validates `min <= target <= max`.
- Validates realistic physical ranges for dimensions, volume, weight, products per box, products per batch, proofing, proofer temperature, oven zones, cooler/freezer, line speed, products/hour, and humidity-related live input.
- Prevents duplicate tolerance definitions per product/point.
- Requires `ProductsPerBox` for packaging analysis readiness.
- Requires `ProductsPerBatch` for discarded dough batch virtual lost product conversion.
- Adds audit records for masterdata changes.
- Blocks product publish/readiness when required limits are missing or invalid.
- Adds production governance blocking if published product masterdata is invalid.

### Live telemetry and packaging validation

Modified/added:

- `backend/Services/LiveInputValidator.cs`
- `backend/Controllers/LiveController.cs`

What changed:

- Validates timestamps against the active run window.
- Rejects physically impossible telemetry values.
- Rejects impossible packaging counts and box weights.
- Normalizes and validates source/device IDs.
- Stores source/device IDs.
- Returns `quarantine=true` in invalid input responses.
- Allows plausible but process-out-of-range values and returns them as evidence rather than silently discarding them.

### Active deviation deduplication

Modified/added:

- `backend/Database/Migrations/20260517_000015_ai_backend_db_hardening.sql`
- `backend/Data/AIAdvisorModelBuilderExtensions.cs`
- `backend/Services/AILiveDeviationMonitorService.cs`
- `backend.Tests/PostgreSqlIntegrationTests.cs`

What changed:

- Adds partial unique index for active deviation dedupe.
- Application catches PostgreSQL unique violation and reports duplicate active deviation as suppressed.
- Added PostgreSQL integration test coverage for JSONB and partial unique index behavior when `BAKERY_PG_TEST_CONNECTION` is configured.

### Structured AI reporting fields

Modified/added:

- `backend/Models/AIAdvisorModels.cs`
- `backend/Models/AICohortModels.cs`
- `backend/Data/AIAdvisorModelBuilderExtensions.cs`
- `backend/Services/AILiveDeviationMonitorService.cs`
- `backend/Services/AIRootCauseScoringService.cs`
- `backend/Services/AIRecommendationService.cs`
- `backend/Services/AIRecommendationWorkflowService.cs`
- `backend/Services/AICohortFlowServices.cs`
- `backend/Services/AIAdvisorProductionGovernanceService.cs`

What changed:

- Adds/uses fields such as:
  - `ReliabilityStatus`
  - `RequiresMoreEvidence`
  - `HumanReviewRequired`
  - `BlocksActionableRecommendation`
  - `BenchmarkGateStatus`
  - `RecommendationVersion`
  - `RootCauseScoringVersion`
  - `DataQualityStatus`
  - `DecisionPolicyStatus`
- JSON evidence remains available for explanation, but service/reporting logic no longer depends on string-searching JSON to infer state.

### Live width/height deviation path

Modified/added:

- `backend/Models/AIAdvisorModels.cs`
- `backend/Services/AILiveFeatureWindowService.cs`
- `backend/Services/AILiveDeviationMonitorService.cs`
- `backend.Tests/AILiveDeviationMonitorServiceTests.cs`

What changed:

- Added live P1/P2/P3 width and height fields.
- Populated live width/height averages.
- Added deviation metrics for:
  - `P1_WIDTH`
  - `P1_HEIGHT`
  - `P2_WIDTH`
  - `P2_HEIGHT`
  - `P3_WIDTH`
  - `P3_HEIGHT`
- P3 compliance remains dimensional/masterdata-based, not estimated-weight-based.

### Historical quantity-basis separation

Modified/added:

- `backend/Models/AIAdvisorModels.cs`
- `backend/Services/AIRunFeatureSnapshotService.cs`
- `backend/Database/Migrations/20260517_000015_ai_backend_db_hardening.sql`

What changed:

- Stores distinct quantity bases for P1, P2, VIS, P3, packaging, manual sorting, and selected sellable basis.
- New snapshots use explicit P3/sellable basis rather than falling back to max upstream count as final output.
- Evidence JSON explains the selected basis.

### Root-cause versioning

Modified/added:

- `backend/Models/AIAdvisorModels.cs`
- `backend/Data/AIAdvisorModelBuilderExtensions.cs`
- `backend/Services/AIRootCauseScoringService.cs`
- `backend.Tests/AIRootCauseVersioningTests.cs`

What changed:

- Forced rescoring supersedes prior candidates instead of deleting them.
- Candidate batch ID/version is stored.
- Old explanations remain available for audit and drill-down.

### Process stage context

Modified/added:

- `backend/Services/AIRootCauseScoringService.cs`
- `backend.Tests/AIProcessStageContextTests.cs`

What changed:

- Proofer context aligns with P1→P2 dimensional/growth issues.
- Oven context aligns with P2→VIS defects/post-bake quality issues.
- Cooler/freezer context aligns with VIS→P3 dimensional/stability drift.
- Stage telemetry remains contextual only when real, out of expected range, and aligned with the observed problem.
- Missing telemetry is not invented.

### Golden replay and test catalog

Modified/added:

- `backend.Tests/AIAdvisorGoldenReplayTests.cs`
- `backend.Tests/TestData/ai_advisor_golden_cases.json`
- `backend.Tests/MasterdataAndLiveValidationTests.cs`
- `backend.Tests/MigrationInventoryTests.cs`
- `backend.Tests/PostgreSqlIntegrationTests.cs`
- `backend.Tests/AIProcessStageContextTests.cs`
- `backend.Tests/AIRootCauseVersioningTests.cs`
- `backend.Tests/AILiveDeviationMonitorServiceTests.cs`
- `backend.Tests/Bakery.Api.Tests.csproj`

The fixture includes the requested 10 cases:

1. `P1=500, P2=500, VIS=500, P3=350, ProductsPerBox=5, ExpectedFullBoxCount=70`.
2. `P3=353, ProductsPerBox=5, ExpectedFullBoxCount=70, RemainingLooseProducts=3`.
3. P1/P2 dimensional imbalance blocks packaging target reduction.
4. P3 dimensions out of masterdata block packaging optimization.
5. Underweight boxes block giveaway optimization.
6. Proofer out-of-range aligns with P2 dimensional growth.
7. Oven out-of-range aligns with VIS defect increase.
8. Cooler/freezer out-of-range aligns with P3 dimension drift.
9. Discarded dough batch uses `ProductsPerBatch` as virtual lost breads in OEE.
10. Bad telemetry is rejected/quarantined.

## Files modified or added

Main backend/database files:

- `.github/workflows/ci.yml`
- `.github/workflows/release-evidence.yml`
- `backend/Controllers/AIAdvisorController.cs`
- `backend/Controllers/LiveController.cs`
- `backend/Controllers/ProductConfigController.cs`
- `backend/Controllers/ProductsController.cs`
- `backend/Controllers/RecipesController.cs`
- `backend/Data/AIAdvisorModelBuilderExtensions.cs`
- `backend/Data/AppDbContext.cs`
- `backend/Models/AIAdvisorModels.cs`
- `backend/Models/AICohortModels.cs`
- `backend/Services/AIAdvisorProductionGovernanceService.cs`
- `backend/Services/AICohortFlowServices.cs`
- `backend/Services/AILiveDeviationMonitorService.cs`
- `backend/Services/AILiveFeatureWindowService.cs`
- `backend/Services/AIRecommendationService.cs`
- `backend/Services/AIRecommendationWorkflowService.cs`
- `backend/Services/AIRootCauseScoringService.cs`
- `backend/Services/AIRunFeatureSnapshotService.cs`
- `backend/Services/LiveInputValidator.cs`
- `backend/Services/ProductMasterdataValidator.cs`
- `scripts/ci/check_migration_inventory.sh`
- `scripts/db/dry_run_migrations_against_clone.sh`
- `scripts/db/rollback_migration.sh`

Database/docs files:

- `backend/Database/Migrations/20260517_000015_ai_backend_db_hardening.sql`
- `backend/Database/Rollbacks/20260517_000015_ai_backend_db_hardening.rollback.sql`
- `db/README.md`
- `db/migrations/README.md`
- `db/rollbacks/README.md`
- `db/deprecated_inventory_snapshot/...`
- `docs/DBA_ROLLBACK_PROCEDURE.md`
- `docs/STEP5_VERSIONED_DATABASE_MIGRATIONS.md`
- `docs/STEP9_ARCHITECTURE_HARDENING.md`
- `STEP5_UPDATE_NOTES.md`

Test files:

- `backend.Tests/AIAdvisorGoldenReplayTests.cs`
- `backend.Tests/AICohortFlowServiceTests.cs`
- `backend.Tests/AILiveDeviationMonitorServiceTests.cs`
- `backend.Tests/AIProcessStageContextTests.cs`
- `backend.Tests/AIRootCauseVersioningTests.cs`
- `backend.Tests/MasterdataAndLiveValidationTests.cs`
- `backend.Tests/MigrationInventoryTests.cs`
- `backend.Tests/PostgreSqlIntegrationTests.cs`
- `backend.Tests/TestData/ai_advisor_golden_cases.json`
- `backend.Tests/Bakery.Api.Tests.csproj`

## New migration and rollback files

Migration:

- `backend/Database/Migrations/20260517_000015_ai_backend_db_hardening.sql`

Rollback:

- `backend/Database/Rollbacks/20260517_000015_ai_backend_db_hardening.rollback.sql`

Rollback is audit-preserving and does not delete AI cohort packaging match history, recommendations, workflow history, or packaging match audit history.

## Actual validation run in this environment

Passed:

```bash
cd /mnt/data/bakery_work
bash scripts/ci/check_migration_inventory.sh
```

Result:

```text
[migration-inventory] PASS: 15 canonical migrations, legacy runnable inventories empty, rollbacks present
```

Passed:

```bash
sh -n scripts/ci/check_migration_inventory.sh
sh -n scripts/db/dry_run_migrations_against_clone.sh
sh -n scripts/db/rollback_migration.sh
```

Result:

```text
OK scripts/ci/check_migration_inventory.sh
OK scripts/db/dry_run_migrations_against_clone.sh
OK scripts/db/rollback_migration.sh
```

Passed:

```bash
bash scripts/ci/check_test_inventory.sh
```

Result:

```text
Test inventory OK: backend_test_files=19 frontend_test_files=3 ai_golden_cases=10
```

Passed static grep check:

```bash
grep -R "EvidenceJson.*Contains\|\.Contains(.*EvidenceJson\|StructuredActionsJson.*Contains\|\.Contains(.*StructuredActionsJson\|ExtractRequiresMoreEvidence\|ExtractReliabilityStatus" -n backend/Services backend/Controllers
```

Result: no matches.

Checked .NET availability:

```bash
dotnet --info
```

Result:

```text
bash: dotnet: command not found
```

## Could not validate in this environment

The following were not executed here because the environment does not include the .NET SDK and does not provide a running PostgreSQL/Testcontainers environment:

- `dotnet restore`
- `dotnet build`
- `dotnet test`
- PostgreSQL-backed integration tests
- applying the new SQL migration to PostgreSQL
- running the rollback file against PostgreSQL
- Docker Compose smoke tests
- browser/API end-to-end smoke tests

I did not claim backend tests pass. They must be run in CI or a local .NET 8 + PostgreSQL environment.

## Required validation commands for maintainers

Run in a .NET 8 environment:

```bash
dotnet restore backend/Bakery.Api.csproj
dotnet restore backend.Tests/Bakery.Api.Tests.csproj
dotnet build backend/Bakery.Api.csproj --configuration Release --no-restore
dotnet test backend.Tests/Bakery.Api.Tests.csproj --configuration Release --no-restore
```

Run PostgreSQL integration tests with:

```bash
export BAKERY_PG_TEST_CONNECTION='Host=localhost;Port=5432;Database=bakery_ai_advisor_test;Username=bakery;Password=...'
dotnet test backend.Tests/Bakery.Api.Tests.csproj --configuration Release
```

Run migration dry-run against a production backup clone:

```bash
BACKUP_FILE=/path/to/prod-backup.dump scripts/db/dry_run_migrations_against_clone.sh
```

Run Docker smoke testing after migrations:

```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml config
docker compose up --build
```

Then smoke test:

- login/session refresh;
- product publish/readiness;
- process limits/tolerances/recipes;
- live telemetry rejection/quarantine;
- live telemetry out-of-range evidence;
- AI deviation creation and active dedupe;
- root-cause rescoring and superseded history;
- reports/BI views;
- AI governance page;
- CSV/PDF exports from the previously upgraded frontend.

## Final recommendation

The next development step should be CI execution in a .NET 8 + PostgreSQL environment. Do not enable production AI until:

1. backend build and tests pass;
2. the PostgreSQL migration applies cleanly to a clone;
3. rollback procedure is rehearsed;
4. product masterdata readiness is clean for all published products;
5. governance remains blocked until required signoffs, build evidence, runbook, rollback plan, and monitoring gates are complete.
