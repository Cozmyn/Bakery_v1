# Phase 3 Delivery - Analytics and 20-Minute Bucket Hardening

Date: 2026-06-02

## Scope completed

Phase 3 moves normal 20-minute bucket creation/update work out of Analytics and Reports request handlers and into a dedicated background worker. The intent is to reduce repeated heavy database range queries on page load, make bucket persistence/finalization explicit, and prepare the project for the later TimescaleDB migration.

No database schema migration was added in this phase. No TimescaleDB change was made in this phase.

## Backend changes

Added:

- `backend/Services/AnalyticsBucketRollupWorker.cs`

Updated:

- `backend/Program.cs`
- `backend/Services/AnalyticsBucketService.cs`
- `backend/Services/BackgroundWorkerMonitor.cs`
- `backend/Controllers/AnalyticsController.cs`
- `backend/Controllers/ReportsController.cs`
- `backend/appsettings.json`

### Worker behavior

`AnalyticsBucketRollupWorker` is the owner of persisted 20-minute bucket generation.

Each cycle:

1. Acquires the existing Redis-backed distributed worker lease using worker name `AnalyticsBucketRollupWorker`.
2. Selects active running/draining runs.
3. Selects recently closed runs so final buckets can be materialized.
4. Selects runs with non-final persisted buckets so they can be finalized after drain/close.
5. Calls `AnalyticsBucketService.EnsureBuckets20(runId, 20, ct)` for selected runs.
6. Finalizes buckets once their downstream P3 materialization window is safely in the past; this avoids recomputing old completed buckets during long running runs.
7. Reports success/failure through `BackgroundWorkerMonitor` and Prometheus worker metrics.

The existing unique constraint on `AnalyticsBuckets20 (RunId, BucketStartUtc)` remains the duplicate-protection mechanism. If a rare race still causes a `DbUpdateException`, the worker logs it and retries on the next cycle.

### Configuration

New appsettings section:

```json
"BackgroundWorkers": {
  "AnalyticsBucketRollup": {
    "Enabled": true,
    "InitialDelaySeconds": 5,
    "IntervalSeconds": 30,
    "MaxRunsPerCycle": 5,
    "RecentlyClosedLookbackMinutes": 180
  }
}
```

Production should run this in the dedicated `WorkerOnly` process together with the existing background workers. API replicas should remain `ApiOnly`.

### Request-path change

`AnalyticsBucketService.GetLastBuckets20(...)` and `GetAllBuckets20(...)` now read only from persisted `AnalyticsBuckets20`. They no longer call `EnsureBuckets20(...)` on every request.

Affected endpoints:

- `GET /analytics/buckets20`
- `GET /reports/run/{runId}/buckets20`

Both endpoints now return an additional non-breaking `rollup` object:

```json
{
  "rollup": {
    "source": "persisted",
    "generation": "background-worker",
    "hasBuckets": true
  }
}
```

Existing `summary` and `buckets` response fields are preserved.

## Reliability impact

Positive:

- Analytics/Reports page refreshes no longer trigger bucket recomputation.
- Bucket generation/finalization is centralized in one monitored worker.
- Historical buckets can become final during an active run once their downstream materialization window has passed, so the worker does not keep rewriting every old bucket forever.
- Worker uses distributed lease protection to reduce duplicate execution in multi-process deployments.
- The existing unique constraint continues to protect against duplicate bucket records.
- Cancellation tokens now flow through bucket generation and read paths.
- Readiness checks now include the bucket worker when it is enabled.

Trade-offs and known limitations:

- If the worker is disabled or unhealthy, Analytics/Reports bucket endpoints return the last persisted state and may show no new buckets until the worker recovers.
- There is still no admin recalculation endpoint; `EnsureBuckets20` remains the internal repair/generation method.
- The current bucket algorithm still uses existing PostgreSQL tables and EF queries; TimescaleDB optimization is still Phase 4.
- No schema changes were made, so there is no new bucket status column beyond the existing `IsFinal` flag.
- The worker is safer for load, but the algorithm itself can still be optimized further during TimescaleDB migration and query benchmarking.

## Data-source classification after Phase 3

| Page/API | Source after Phase 3 | Notes |
|---|---|---|
| Live page operational values | Live snapshot/replay from Phase 2 | Unchanged in Phase 3. |
| Live P3 trend chart | `/analytics/p3-volume` DB query | Still a known remaining optimization. |
| Analytics Per Bread | Database query | Unchanged. |
| Analytics 20-minute buckets | Persisted `AnalyticsBuckets20` | Normal page load no longer recomputes buckets. |
| Reports 20-minute buckets | Persisted `AnalyticsBuckets20` | Reads stable persisted rollups. |
| AI Advisor | Historical DB/cohort data | Unchanged. |

## Test results in this environment

Executed:

```bash
cd frontend && npm test
```

Result: 40 tests passed, 0 failed.

The test suite now includes Phase 3 guard tests verifying that:

- `GetLastBuckets20` and `GetAllBuckets20` read persisted buckets and do not call `EnsureBuckets20` on the request path.
- `AnalyticsBucketRollupWorker` is registered and owns calls to `EnsureBuckets20`.

Not executed here:

- Backend build/tests, because this container does not provide the .NET SDK.
- Full frontend typecheck/build, because the unpacked project does not include `node_modules`.

## Manual test plan

1. Start PostgreSQL, Redis, API, worker, and frontend.
2. Confirm `/health/ready` is healthy or inside the expected startup grace period.
3. Start a simulator run.
4. Wait at least one `AnalyticsBucketRollupWorker` interval.
5. Query `GET /analytics/buckets20` and confirm it returns persisted buckets and `rollup.generation = "background-worker"`.
6. Refresh Analytics repeatedly and confirm backend logs do not show request-triggered bucket generation.
7. Stop the worker process and confirm the endpoint still returns the last persisted buckets without recomputing.
8. Restart the worker and confirm bucket updates resume.
9. Close/drain a run and confirm non-final buckets become final after downstream windows are materialized.
10. Verify there are no duplicate rows for `(RunId, BucketStartUtc)`.

## Rollback

No database rollback is required.

Source rollback:

1. Remove `backend/Services/AnalyticsBucketRollupWorker.cs`.
2. Revert `backend/Program.cs` worker registration and options binding.
3. Revert `backend/Services/AnalyticsBucketService.cs` so `GetLastBuckets20` and `GetAllBuckets20` call `EnsureBuckets20` again.
4. Revert `backend/Services/BackgroundWorkerMonitor.cs` expected-worker change.
5. Revert the non-breaking `rollup` response additions in Analytics and Reports controllers if desired.
6. Revert `backend/appsettings.json` bucket worker configuration.
7. Remove the Phase 3 guard test if desired.

Because no schema changes were made, existing `AnalyticsBuckets20` data remains valid either way.

## Next proposed phase

Phase 4 should implement the approved TimescaleDB direction. It should still start with a migration dry run and backup/restore rehearsal because converting production time-series tables to hypertables is a database-operations change, not only an application-code change.
