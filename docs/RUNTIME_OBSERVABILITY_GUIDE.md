# Runtime and Observability Guide

Project: Bakery AI Advisor / industrial live platform modernization
Phase: 5 - Industrial acquisition abstraction
Date: 2026-06-03

## Purpose

This guide documents the runtime modes, health endpoints, metrics endpoints, key environment variables, and Phase 5 operational expectations. Phase 2 introduced live snapshot/replay infrastructure, Phase 3 moved persisted 20-minute bucket generation into a worker, Phase 4 moves high-volume time-series storage to TimescaleDB hypertables, and Phase 5 adds a formal acquisition-source abstraction for simulator and future hardware adapters.

## Runtime modes

The backend supports split API and worker deployment through `BackgroundWorkers:Mode`.

| Mode | API controllers | Hosted workers | Intended use |
|---|---:|---:|---|
| `ApiAndWorkers` | yes | yes | Local development/demo only. Production startup rejects this mode. |
| `ApiOnly` | yes | no | Production API/web replicas. |
| `WorkerOnly` | no | yes | Dedicated production background-worker process. Health and metrics remain available. |

Production should run at least one `ApiOnly` backend and one `WorkerOnly` backend. Redis-backed worker leases remain enabled by default to reduce duplicate worker execution risk.

## Health endpoints

Configured by `Observability` settings:

| Endpoint | Default | Meaning | Expected production check |
|---|---|---|---|
| Liveness | `/health/live` | Process is up. | Container/platform liveness probe. |
| Readiness | `/health/ready` | PostgreSQL/TimescaleDB, Redis, and background-worker readiness. | Load-balancer / deployment readiness. |
| Metrics | `/metrics` | Prometheus metrics when enabled. | Prometheus scrape target. |

Readiness can return degraded when background workers are stale or not started after the startup grace period. API-only processes intentionally have no expected workers when `BackgroundWorkers:Mode=ApiOnly`.

## Important configuration keys

| Key | Purpose | Production expectation |
|---|---|---|
| `ConnectionStrings__Db` | PostgreSQL-compatible TimescaleDB connection string. | Strong password, TLS/network controls according to deployment. |
| `Redis__ConnectionString` | Redis connection string. | Must include `password=`; production startup refuses passwordless Redis. |
| `Jwt__Secret` | JWT signing secret. | Strong value, at least 32 bytes, not a placeholder. |
| `Jwt__RequireSecureRefreshCookie` | Secure refresh cookie. | `true`. |
| `Csrf__Enabled` | Double-submit CSRF protection. | `true` unless a documented non-browser deployment says otherwise. |
| `Csrf__RequireSecureCookie` | Secure CSRF cookie. | `true`. |
| `ALLOWED_ORIGINS` | Browser CORS allow-list. | Explicit HTTPS frontend origin(s). Empty production list fails closed. |
| `DatabaseMigrations__RunOnStartup` | Apply migrations at API startup. | `false`; use migrator/apply-and-exit path. |
| `DatabaseMigrations__Mode` | Startup/migrate-only behavior. | Use migrator container or `--migrate-only` for controlled migration. |
| `Observability__MetricsEnabled` | Expose Prometheus metrics. | `true`. |
| `Observability__TracingEnabled` | Enable OpenTelemetry tracing. | `true` when collector is available. |
| `Observability__OtlpEndpoint` | OTLP collector endpoint. | Set when tracing export is required. |
| `BackgroundWorkers__Mode` | API/worker runtime split. | `ApiOnly` for API replicas, `WorkerOnly` for worker. |
| `BackgroundWorkers__DistributedLeasesEnabled` | Redis lease guard for workers. | `true`. |
| `BackgroundWorkers__AnalyticsBucketRollup__Enabled` | Enables the 20-minute bucket rollup worker. | `true` for worker process. |
| `BackgroundWorkers__AnalyticsBucketRollup__IntervalSeconds` | Bucket rollup worker cadence. | Start with `30`; tune from metrics. |
| `BackgroundWorkers__AnalyticsBucketRollup__MaxRunsPerCycle` | Caps per-cycle bucket workload. | Start with `5`; tune by line/run count. |
| `Acquisition__ActiveSourceId` | Active acquisition source abstraction. | `simulator` until a real hardware adapter is implemented and validated. |
| `Acquisition__RequireRunningForReadiness` | Whether readiness degrades when the source is stopped. | Usually `false`; set `true` only when production operations require acquisition to be running. |
| `Acquisition__StaleAfterSeconds` | Staleness threshold for acquisition health. | Start with `30`; tune by actual acquisition cadence. |
| `Acquisition__SimulatorBufferCapacity` | Documented simulator pending-event buffer capacity. | Start with `1000`; simulator still keeps pending downstream events in memory. |

## Phase 3 analytics bucket worker

`AnalyticsBucketRollupWorker` is registered as a hosted worker when `BackgroundWorkers:Mode` includes workers and `BackgroundWorkers:AnalyticsBucketRollup:Enabled` is true. It uses the same Redis-backed distributed lease pattern as other workers.

The worker owns calls to `AnalyticsBucketService.EnsureBuckets20(...)`. Normal Analytics and Reports requests now call read-only persisted bucket methods, so page refreshes do not trigger recomputation.

Operational checks:

1. Confirm `AnalyticsBucketRollupWorker` appears in `/health/ready` worker data after startup grace.
2. Confirm worker cycle metrics include `worker=AnalyticsBucketRollupWorker`.
3. Confirm `/analytics/buckets20` returns `rollup.generation = background-worker`.
4. Stop the worker process in a non-production environment and confirm bucket endpoints return the last persisted state without recomputing.

## Current Phase 2 live behavior

The Live page now prefers the Phase 2 realtime path:

- Authenticated SSE-over-fetch stream at `/live/realtime/stream`.
- Snapshot endpoint at `/live/realtime/snapshot`.
- Replay endpoint at `/live/realtime/replay?afterEventId=...&count=...`.
- SignalR hub endpoint at `/live/hub` for future clients.
- Redis snapshot key `bakery:live:v1:snapshot`.
- Redis Stream key `bakery:live:v1:events`.

When realtime is connected, the browser disables legacy current-run, telemetry, and point polling. The P3 trend chart still calls `/analytics/p3-volume` every 15 seconds while a run is active; that remains a future optimization.

Legacy endpoints remain available as fallback:

- `GET /live/current-run`
- `GET /live/telemetry`
- `GET /live/points/P1`, `P2`, `P3`
- Legacy `/live/stream` remains available but is no longer the primary Live page stream.

## Stream degradation behavior

The frontend now surfaces realtime stream failure with a visible `Live realtime degraded` warning and re-enables legacy REST polling. Operators can still see current run, point, and telemetry data through fallback polling, but realtime VIS/prompt/alert freshness is degraded until the stream reconnects.

The backend logs both realtime and legacy SSE lifecycle events:

- connected
- client disconnected
- failed
- closed

If a server-side stream exception happens and the response can still be written, the backend emits a bounded SSE `error` event containing a safe message and trace id.

## Operational checks after deployment

1. Confirm `/health/live` returns healthy.
2. Confirm `/health/ready` returns healthy or explainable degraded status during worker startup grace period.
3. Confirm `/metrics` is reachable when metrics are enabled.
4. Start a simulated run and open `/live`.
5. Confirm `/live/realtime/stream` connects and emits snapshot events.
6. Confirm current run, telemetry, P1/P2/P3, VIS, prompts, and alerts update through realtime when the simulator is running.
7. Temporarily interrupt `/live/realtime/stream` or Redis in a non-production environment and confirm the Live page shows `Live realtime degraded` and fallback polling resumes.
8. Confirm backend logs include the request trace id for realtime and legacy stream lifecycle events.

## Rollback

Phase 2 contains no schema changes and no data migrations. Rollback is source-code rollback of:

- `backend/Services/LiveRealtimeService.cs`
- `backend/Hubs/LiveHub.cs`
- `backend/Program.cs`
- `backend/Controllers/LiveController.cs`
- `backend/Controllers/RunsController.cs`
- `backend/Controllers/PromptsController.cs`
- `backend/Controllers/AlertsController.cs`
- `backend/Services/SimulatorManager.cs`
- `backend/Services/LineMonitoringService.cs`
- `backend/Services/AlertingService.cs`
- `frontend/src/pages/live.tsx`
- `frontend/src/pages/liveRealtime.ts`
- `frontend/src/pages/liveRealtime.test.mjs`
- `frontend/src/pages/liveRuntime.test.mjs`
- Phase 1/2 documentation files

## Phase 4 TimescaleDB readiness

Phase 4 changes the database server image from plain PostgreSQL to TimescaleDB-on-PostgreSQL and adds migration `20260518_000018_timescaledb_hypertables.sql`.

Readiness now includes a `timescaledb` check. It verifies that the extension is installed and that the expected time-series tables are hypertables. If this check fails, the system should be treated as not ready because the deployment is running against the wrong physical storage model or an incomplete migration.

Expected hypertables:

- `MeasurementEvents`
- `VisualDefectEvents`
- `EncoderEvents`
- `OperatorEvents`
- `LineTelemetryEvents`
- `PackagingLoadEvents`
- `PackagingWeightEvents`
- `AnalyticsBuckets20`

Retention policies, compression/columnstore policies, and continuous aggregates are intentionally not enabled automatically in Phase 4. They require benchmark evidence and written approval because they change data lifecycle or query semantics.

Operational checks after TimescaleDB migration:

1. Run `scripts/db/timescale/phase4_preflight.sql` before migration in a dry-run clone.
2. Apply canonical SQL migrations.
3. Run `scripts/db/timescale/phase4_validate.sql` after migration.
4. Confirm `/health/ready` reports healthy `timescaledb`.
5. Confirm Analytics and Reports pages can read persisted `AnalyticsBuckets20` data.
6. Confirm new simulator data writes to measurement, visual defect, telemetry, packaging, and bucket tables after migration.
7. Capture query plans for high-volume Analytics/Reports queries before approving compression, retention, or continuous aggregates.

## Phase 5 acquisition source abstraction

Phase 5 adds an explicit acquisition-source layer. The only implemented source is the existing built-in simulator, now exposed through `IAcquisitionSource` and `SimulatorAcquisitionSource`. The abstraction provides:

- stable source descriptors
- source health and current state
- last event timestamp and sequence visibility
- buffered pending-item visibility for simulator downstream events
- dropped-frame counter field for future hardware sources
- explicit implemented/not-implemented separation for future SICK Ruler3120 and generic GenICam adapters

New authenticated endpoints:

| Endpoint | Purpose |
|---|---|
| `GET /acquisition/sources` | Lists implemented acquisition sources and planned, non-implemented industrial adapter descriptors. |
| `GET /acquisition/health` | Returns source health snapshots. |
| `GET /acquisition/sources/{sourceId}/health` | Returns health for one source. |

Readiness now includes an `acquisition` check. By default a stopped simulator does not make the API unready because stopped acquisition can be an intentional operational state. If `Acquisition__RequireRunningForReadiness=true`, readiness degrades when the active source is not running.

No real SICK Ruler3120, GenICam, PLC, or scale driver is implemented in Phase 5. The descriptors are deliberately marked non-implemented and must not be treated as production hardware support. Real hardware integration still requires vendor SDK installation, camera/PLC configuration, timestamp/trigger validation, calibration, dropped-frame validation, bounded buffering/backpressure validation, and site acceptance testing.


## Phase 6 operational scripts

Phase 6 adds read-only operational scripts for release validation and incident response:

| Script | Purpose |
|---|---|
| `scripts/ops/production_preflight.sh` | Validates production environment values, renders Docker Compose, and optionally checks backend/frontend runtime health. |
| `scripts/ops/collect_diagnostics.sh` | Collects Compose status, bounded logs, health payloads, TimescaleDB status, table sizes, and Redis info into an evidence directory. |
| `scripts/ops/live_realtime_probe.py` | Authenticated probe for `/live/realtime/snapshot`, `/live/realtime/replay`, and `/live/realtime/stream`. |

Diagnostics bundles may contain sensitive operational metadata. Review them before sharing outside the internal engineering/operations group.
