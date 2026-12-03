# AI Advisor Step 3 implementation report

## Summary

Step 3 adds the historical run feature snapshot layer. This converts completed production runs into clean AI-ready rows stored in `AI_RunFeatureSnapshots`. These rows are the required input for Step 4 product benchmarks.

Step 3 still does **not** create deviations, root causes, recommendations, LLM output, or live AI decisions.

## What was added

### Backend service

Added:

- `backend/Services/AIRunFeatureSnapshotService.cs`

The service calculates one snapshot per completed/closed run using existing project data:

- `Runs`
- `Products`
- `ProductRecipes`
- `ProductProcessLimits`
- `MeasurementEvents`
- `VisualDefectEvents`
- `EncoderEvents`
- `LineTelemetryEvents`
- `PackagingLoadEvents`
- `PackagingWeightEvents`
- `OperatorPrompts`
- `Batches`
- existing `OeeService`

### Backend registration

Updated:

- `backend/Program.cs`

Registered:

```csharp
builder.Services.AddScoped<AIRunFeatureSnapshotService>();
```

### Backend API endpoints

Updated:

- `backend/Controllers/AIAdvisorController.cs`

New/updated endpoints:

```text
GET  /ai-advisor/readiness
GET  /ai-advisor/features/summary
POST /ai-advisor/recalculate/features
```

`POST /ai-advisor/recalculate/features` is admin-only.

Request body example:

```json
{
  "force": false,
  "maxRuns": 250
}
```

Optional filters:

```json
{
  "runId": "...",
  "productId": "...",
  "fromUtc": "2026-05-01T00:00:00Z",
  "toUtc": "2026-05-13T23:59:59Z",
  "force": true,
  "maxRuns": 250
}
```

### Frontend

Updated:

- `frontend/src/pages/aiAdvisor.tsx`

The AI Advisor page now shows:

- total feature snapshots,
- eligible closed runs,
- missing snapshots,
- low-completeness snapshots,
- open data-quality issues,
- product-level snapshot counts,
- admin buttons to create missing snapshots or force recalculate.

### Configuration

Updated:

- `backend/appsettings.json`
- `.env.example`

Added:

```text
Advisor:DefaultLineId = LINE-1
ADVISOR__DEFAULTLINEID=LINE-1
```

The current project does not have a run-level production line field. Step 3 therefore records `LINE-1` by default so Step 4 can group benchmarks consistently.

## Snapshot metrics calculated

Step 3 populates these `AI_RunFeatureSnapshots` fields where source data exists:

- recipe context,
- line id,
- shift code,
- run duration,
- actual quantity,
- actual products/hour,
- OEE availability/performance/quality/total,
- VIS defect rate,
- P3 out-of-tolerance reject rate,
- downtime minutes and count,
- average line speed,
- average encoder speed,
- speed stability score,
- P1/P2/P3 average dimensions,
- average estimated product weight,
- average box weight,
- packaging reject count/rate,
- proofer temperature/time,
- oven zone temperatures,
- cooler/freezer temperature,
- data completeness score.

## Data-quality handling

Step 3 also writes open issues to `AI_DataQualityIssues` for snapshot-related gaps such as:

- missing current recipe context,
- missing process limits,
- no P1/P2/P3 measurements,
- no line telemetry,
- no encoder events,
- no VIS events,
- no packaging events,
- low completeness score.

Existing open Step 3 quality issues for the same run are replaced on recalculation to avoid duplicate warnings.

## Important limitations

### Planned quantity remains null

Your current `Run` model does not store planned quantity. Step 3 leaves `PlannedQuantity` null.

### Material data remains unavailable

No material lot or supplier fields are collected in the current project. Step 3 does not infer material root causes.

### Environmental data fields remain null

The Step 2 AI table has environmental fields, but the current base project does not yet include an environmental event ingestion model/table. Step 3 leaves:

- average ambient temperature,
- average ambient humidity,
- average dough temperature,
- average water temperature

as null until a later approved sensor-ingestion step is added.

### Shift code uses UTC until plant timezone is configured

The project has configurable shift calendars, but the snapshot endpoint does not receive a timezone. Step 3 resolves shift by UTC clock time consistently. A later refinement can add `Advisor:PlantTimeZone`.

### Line ID uses configured default

The project currently behaves as a single-line system. Step 3 uses `Advisor:DefaultLineId`, defaulting to `LINE-1`.

## Files changed

### Backend

- `backend/Services/AIRunFeatureSnapshotService.cs`
- `backend/Program.cs`
- `backend/Controllers/AIAdvisorController.cs`
- `backend/appsettings.json`

### Frontend

- `frontend/src/pages/aiAdvisor.tsx`

### Environment/configuration

- `.env.example`

### Documentation

- `docs/AI_ADVISOR_STEP3_REPORT.md`
- `docs/AI_ADVISOR_IMPLEMENTATION_PLAN.md`

## What Step 3 does not do

Step 3 does not:

- compute product benchmarks,
- monitor live production,
- detect deviations,
- score root causes,
- generate recommendations,
- call an LLM,
- change machine settings.

## Recommended local validation

```bash
cd backend
dotnet restore
dotnet build
```

```bash
cd frontend
npm ci
npm run typecheck
npm run build
```

Then, as an admin user:

```text
POST /ai-advisor/recalculate/features
```

with body:

```json
{
  "force": false,
  "maxRuns": 250
}
```
