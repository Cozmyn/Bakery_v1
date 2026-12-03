# AI Advisor Step 2 implementation report

## Summary

Step 2 adds the AI Advisor database foundation and backend entity model layer. Runtime AI services are still intentionally disabled. This step does not calculate features, create deviations, generate recommendations, call an LLM, or change machine behavior.

## What was added

### Database foundation

Added an idempotent SQL initialization file:

- `db/init/040_ai_advisor.sql`

It creates these AI Advisor tables:

- `AI_RunFeatureSnapshots`
- `AI_LiveWindowFeatures`
- `AI_ProductBenchmarks`
- `AI_DeviationEvents`
- `AI_RootCauseCandidates`
- `AI_Recommendations`
- `AI_RecommendationFeedback`
- `AI_RecommendationOutcomes`
- `AI_DataQualityIssues`

All tables use the project’s existing public-table style with an `AI_` prefix. This avoids introducing a new PostgreSQL schema during the staged MVP.

### Startup schema safety

Added:

- `backend/Services/AIAdvisorSchemaSql.cs`

Updated:

- `backend/Services/DbMigrationService.cs`

The same AI table creation SQL now runs idempotently on application startup. This means the AI tables are created both for fresh Docker database initialization and existing development databases.

### Backend models

Added:

- `backend/Models/AIAdvisorModels.cs`

This contains entities and safe enums for:

- run feature snapshots,
- live window features,
- product benchmarks,
- deviation events,
- root-cause candidates,
- recommendations,
- feedback,
- outcomes,
- data-quality issues.

### Entity Framework mappings

Added:

- `backend/Data/AIAdvisorModelBuilderExtensions.cs`

Updated:

- `backend/Data/AppDbContext.cs`

The DbContext now exposes DbSets for all AI tables and maps:

- JSON evidence/action fields as PostgreSQL `jsonb`,
- recommendation/deviation statuses as strings,
- risk/confidence/action enums as strings,
- indexes for run, product, metric, status, and timestamp queries,
- foreign keys to existing `Runs` and `Products` tables.

### Backend readiness endpoint

Updated:

- `backend/Controllers/AIAdvisorController.cs`

`GET /ai-advisor/readiness` now returns:

- current implementation stage,
- runtime configuration status,
- AI database foundation table counts,
- next approved implementation steps.

### Frontend readiness page

Updated:

- `frontend/src/pages/aiAdvisor.tsx`

The AI Advisor page now displays the installed Step 2 database foundation table counts. Counts will normally be zero until Steps 3-7 generate features, benchmarks, deviations, and recommendations.

## Important design choices

### Public AI-prefixed tables

The project currently uses public PostgreSQL tables such as `Runs`, `Products`, and `MeasurementEvents`. Step 2 follows that pattern with `AI_` prefixes instead of creating a separate PostgreSQL schema. This reduces integration risk in the current staged project.

### No runtime AI behavior yet

Step 2 only adds storage and mappings. Runtime services remain disabled until later approved steps.

### JSONB for evidence

The following fields use PostgreSQL `jsonb`:

- deviation evidence,
- root-cause evidence,
- recommendation evidence,
- structured recommendation actions,
- data-quality evidence.

This allows future reporting and filtering without storing opaque text only.

### String status values

AI enums are stored as strings in the database. This avoids the frontend/backend mismatch where numeric enum values could be returned by mistake.

## Files changed

### Backend

- `backend/Models/AIAdvisorModels.cs`
- `backend/Data/AIAdvisorModelBuilderExtensions.cs`
- `backend/Data/AppDbContext.cs`
- `backend/Services/AIAdvisorSchemaSql.cs`
- `backend/Services/DbMigrationService.cs`
- `backend/Controllers/AIAdvisorController.cs`

### Database

- `db/init/040_ai_advisor.sql`

### Frontend

- `frontend/src/pages/aiAdvisor.tsx`

### Documentation

- `docs/AI_ADVISOR_STEP2_REPORT.md`
- `docs/AI_ADVISOR_DATABASE_SCHEMA.md`

## What Step 2 does not do

Step 2 does not:

- calculate historical run feature snapshots,
- compute product benchmarks,
- monitor live production,
- detect deviations,
- score root causes,
- generate recommendations,
- call an LLM,
- ingest new environmental sensors,
- change PLC or machine settings.

## Manual validation checklist

After downloading this ZIP, run:

```bash
cd backend
dotnet restore
dotnet build
```

Then start the backend and confirm the logs do not show schema errors.

Next, call:

```text
GET /ai-advisor/readiness
```

Expected behavior:

- authenticated Operator/Admin receives HTTP 200,
- `stage` is `Step 2 - database foundation installed`,
- `dataFoundation` is returned with row counts,
- all row counts are expected to be zero before Steps 3-7.

Frontend validation:

```bash
cd frontend
npm ci
npm run typecheck
npm run build
```

Open `/ai-advisor` and confirm the database foundation table count card is visible.

## Approval request for next step

Next step is **Step 3 - Historical run feature snapshots**.

Step 3 will add a backend service that reads completed runs and existing production data, then writes one clean AI feature snapshot per completed run into `AI_RunFeatureSnapshots`.
