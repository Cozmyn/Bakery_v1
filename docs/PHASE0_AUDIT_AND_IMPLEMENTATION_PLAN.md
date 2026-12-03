# Phase 0 Audit and Implementation Plan

Project: Bakery AI Advisor / Live / 20-minute bucket flow modernization  
Date: 2026-06-02  
Scope: Phase 0 only. No production code changes were made. This document records the verified audit and proposed modernization plan.
Revision 1: Updated on user request to assume TimescaleDB as the preferred long-term time-series database direction, while preserving approval gates and data-safety checks before implementation.

## 1. Phase 0 status

Phase 0 is complete as an audit and planning phase only. The attached project was inspected at source level across backend, frontend, database scripts, Docker/infra, Redis usage, background workers, auth/session handling, tests, logging, live endpoints, analytics/report endpoints, AI Advisor endpoints, bucket implementation, and simulator implementation.

The only file added in this Phase 0 ZIP is this audit/plan document. No backend, frontend, database, infrastructure, or test implementation code was modified.

## 2. Verification limits

The audit was performed from the ZIP contents. The container environment did not include the .NET SDK, so backend compilation and backend tests could not be run here. Node.js and npm were available. Frontend source-level tests that do not require installed node_modules were run successfully with `npm test`: 31 passed, 0 failed.

`frontend/node_modules` was not present, so frontend typecheck/build commands that rely on installed dependencies were not run in this environment. Docker Compose startup was inspected from configuration but not executed here.

## 3. Project map

### Backend

The backend is an ASP.NET Core / .NET 8 application in `backend/Bakery.Api.csproj`.

Important packages verified in the project file include:

- ASP.NET Core JWT bearer authentication and OpenID Connect integration.
- Entity Framework Core 8 and Npgsql provider.
- StackExchange.Redis.
- Serilog.
- OpenTelemetry.
- prometheus-net.AspNetCore.
- Swagger/Swashbuckle.

Important backend areas:

- `backend/Program.cs`: dependency injection, Redis registration, database registration, health checks, logging, OpenTelemetry, Prometheus, CORS, rate limiting, JWT auth, CSRF, Swagger, controller mapping, worker-mode selection.
- `backend/Controllers`: API surface for live, analytics, reports, AI Advisor, auth, alerts, OEE, products, users, sessions, audit, recipes, simulator, and related masterdata.
- `backend/Services`: simulator, analytics bucket service, alerting, AI Advisor services, OEE service, JWT/session services, Redis-backed auth/security services, background workers, health tracking.
- `backend/Data/AppDbContext.cs`: EF Core model and indexes.
- `backend/Database/Migrations`: canonical versioned SQL migrations.
- `backend/Database/Rollbacks`: rollback scripts for versioned migrations.
- `backend/Middleware`: CSRF, correlation ID, audit, API version prefix, and other request pipeline concerns.

### Frontend

The frontend is a React/Vite application in `frontend`.

Routes verified in `frontend/src/app.tsx`:

- `/live` -> `LivePage`
- `/dashboard` -> `DashboardPage`
- `/alerts` -> `AlertsPage`
- `/ai-advisor` -> `AIAdvisorPage`
- `/analytics` -> `AnalyticsPage`
- `/oee` -> `OeePage`
- `/reports` -> `ReportsPage`
- `/sessions` -> `SessionsPage`
- `/products` -> `ProductsPage` admin-only
- `/users` -> `AdminUsersPage` admin-only
- `/audit` -> `AuditPage` admin-only
- `/login` -> login page

The frontend API client in `frontend/src/components/api.ts` uses in-memory access tokens, refresh-token cookie flow, CSRF token fetching, credentialed refresh requests, and 401 retry. Startup removes legacy localStorage token fields.

### Database

Database scripts exist in two main locations:

- `backend/Database/Migrations` and `backend/Database/Rollbacks`: canonical migration system.
- `db/init`: PostgreSQL initialization scripts for local/demo database setup.

The schema includes operational event tables, masterdata tables, user/auth/audit tables, alert/prompt tables, analytics bucket tables, and AI Advisor tables.

Raw event tables verified in EF and SQL include:

- `MeasurementEvents`
- `VisualDefectEvents`
- `EncoderEvents`
- `OperatorEvents`
- `LineTelemetryEvents`
- `PackagingLoadEvents`
- `PackagingWeightEvents`

The `db/init` scripts partition `MeasurementEvents`, `VisualDefectEvents`, `EncoderEvents`, and `OperatorEvents` by `TsUtc` with quarterly partitions and default partitions. `LineTelemetryEvents`, `PackagingLoadEvents`, and `PackagingWeightEvents` are not currently partitioned in the same way.

### Runtime and infrastructure

Docker files and compose configurations were inspected:

- `docker-compose.yml`: local/demo stack with PostgreSQL, Redis, backend, and frontend.
- `docker-compose.demo.yml`: demo stack with database migrator, backend API mode, backend worker mode, frontend, and Caddy.
- `docker-compose.prod.yml`: production-style split between API, worker, migrator, and frontend.
- `infra/prometheus` and `infra/grafana`: observability configuration.
- `infra/caddy`: reverse-proxy configuration.

The application supports separate API and worker runtime modes through `App:Mode`.

## 4. Backend API map

Verified controller groups:

- `LiveController` route `live`: live summary, current run, point snapshots, VIS defects, telemetry snapshot, VIS image by token, SSE stream, telemetry/packaging ingestion endpoints.
- `AnalyticsController` route `analytics`: per-bread analytics, 20-minute bucket analytics, P3 volume, heatmap/line analytics.
- `ReportsController` / `IndustrialReportsController`: run reports, bucket reports, CSV/PDF exports, shift summaries, giveaway, recipe compliance, product benchmark reports.
- `AIAdvisorController` route `ai-advisor`: readiness, cohorts, learning, recommendations, governance, baselines, drift/deviation, root-cause, fine-tune, and BI summary endpoints.
- `AlertsController` route `alerts`: active/history alerts and acknowledgement/snooze/close actions.
- `OeeController`: live and run OEE endpoints.
- `AuthController`: CSRF, login, MFA, refresh, logout, sessions, password reset, OIDC.
- `AdminUsersController`, `AuditController`, products, ingredients, defect types, downtime reasons, prompts, simulator, runs, batches, recipes.

## 5. Current frontend route and data-flow classification

| Route/page | Current API calls and refresh behavior | Current source | Target classification | Recommended source/mechanism | Risk |
|---|---|---|---|---|---|
| `/live` Live page | `/live/current-run` every 3s, `/live/points/P1/P2/P3` every 60s, `/live/telemetry` every 3s, `/analytics/p3-volume` every 15s, `/live/stream` SSE, masterdata on load | Mostly database queries plus DB-polled SSE | A: must use live snapshot + event stream/replay for high-frequency operational data | Bootstrap from live snapshot, subscribe to SignalR/WebSocket, replay missed events from Redis Stream or equivalent, persist asynchronously | High |
| `/dashboard` | `/live/summary` every 30s | Database summary, OEE window computation, active alerts, latest telemetry | B: database/cached summary acceptable if bounded | Prefer cached summary or low-rate DB summary; avoid per-client heavy computation | Medium |
| `/alerts` | `/alerts/active` every 4s plus alert actions | Database | B: database durable source with optional push | Keep DB as durable source; add SignalR push for active alert changes later | Medium |
| `/analytics` | `/analytics/per-bread` every 15s on per tab, `/analytics/buckets20` every 15s on bucket tab | Database and bucket service | C: database/rollups | Read persisted rollups; current/open bucket preview can be worker-updated | High for buckets due synchronous recompute |
| `/oee` | `/oee/live` every 5s | Database/OEE service | B/C depending on window | Low-frequency cached DB summary or worker-maintained current OEE summary | Medium |
| `/reports` | Loads report endpoints on user selections; CSV/PDF exports | Database/report queries | C: database/rollups | Continue DB/rollup source; avoid recomputing heavy buckets on each load | Medium |
| `/ai-advisor` | Manual/dashboard AI endpoint calls | Database, bucket/history/AI tables | C: database/historical/advisory | Continue DB/rollup source; advisory-only unless explicitly approved | Medium |
| `/sessions` | Auth session endpoints | Database/Redis-backed session state | C: auth/session data | Continue current auth/session source; security review in hardening | Low/Medium |
| `/products` | Product/masterdata endpoints | Database | C: masterdata DB | Continue DB source | Low |
| `/users` | Admin users endpoints | Database | C: admin DB | Continue DB source | Low |
| `/audit` | Audit and integrity endpoints | Database | C: audit DB | Continue DB source, preserve append-only behavior | Low/Medium |

## 6. Current live architecture findings

The current Live page does not yet implement the target production live architecture.

Verified behavior:

- Frontend uses periodic REST polling for current run, point snapshots, telemetry, and P3 volume trend.
- Frontend starts an SSE stream from `/live/stream`.
- The SSE helper is implemented using `fetch` so it can send the Authorization header.
- The SSE stream has no durable last-event-id mechanism, no replay, no Redis Stream, and no verified reconnect lifecycle.
- The Live page catches stream failure silently and does not expose a clear live/stale/reconnecting/degraded state to the operator.
- `LiveController.Stream` loops every second and queries the database for active run, VIS counts, recent defects, active prompts, and active alerts per connected browser.
- Point snapshot and telemetry endpoints also query the database.
- Redis is currently used for auth/security/session-related features, distributed worker lease, health, and VIS image cache. It is not used for live operational stream replay.
- There is no SignalR hub, no `AddSignalR`, no `MapHub`, and no live WebSocket hub found.

Impact:

- Each connected Live page can add repeated database load.
- Browser refresh can obtain latest database snapshots, but cannot replay missed live events.
- Network disconnect/reconnect behavior is not deterministic enough for industrial live operation.
- The current system can still function as a demo or low-load system, but it is not yet a robust production-grade live operational layer.

## 7. Simulator and industrial-device findings

`SimulatorManager` generates operational measurements, visual defect events, encoder events, telemetry, packaging load, and packaging weight events. It writes these to the database and stores VIS image bytes in Redis with TTL.

Verified limitations:

- Simulator pending P2/VIS/P3 events are held in memory before flush; process failure can lose unflushed pending simulated events.
- There is no clean `IAcquisitionSource` abstraction currently verified.
- There is no real SICK Ruler3120, GenICam, camera SDK, PLC, or industrial device adapter verified in the codebase.
- Current device identifiers such as `sim-P1`, `sim-P2`, `sim-P3`, `sim-vis-01`, and `sim-process-plc` indicate simulator-only source naming.

Conclusion:

The project should not claim real industrial hardware integration is complete. It can be prepared for hardware integration by introducing acquisition interfaces, simulator adapters, bounded queues, sequence handling, timestamps, health reporting, and clear future adapter points.

## 8. 20-minute bucket findings

`AnalyticsBucketService` already persists 20-minute buckets in `AnalyticsBuckets20` and uses a unique index on `(RunId, BucketStartUtc)`. It maps P1/P2/VIS/P3 using run/cohort/sequence logic and uses UTC bucket boundaries.

Positive findings:

- Buckets are persisted, not purely transient UI calculations.
- There is a unique constraint to prevent duplicate buckets per run and bucket start.
- Final buckets are distinguished from open/non-final buckets through `IsFinal`.
- The bucket service contains idempotency-oriented update logic.

Production gap:

- `GetLastBuckets20` and report bucket endpoints call `EnsureBuckets20` on request path.
- Analytics and report page loads can trigger synchronous bucket recomputation/update.
- There is no dedicated bucket background worker verified.

Conclusion:

The bucket system is a good foundation, but it should be hardened by moving normal bucket updates to a background worker, keeping request-time recompute as an admin/fallback path only, and adding tests for idempotency, duplicate prevention, UTC boundaries, open/final transitions, and stale/current-bucket behavior.

## 9. Background worker findings

Verified hosted services include:

- `LineMonitoringService`: operator prompt and line monitoring logic.
- `TrackingJobService`: cohort and piece-link tracking.
- `RunClosingService`: draining-run closure.
- `AlertingService`: active alert generation and lifecycle handling.
- `AIAdvisorLiveMonitorHostedService`: periodic AI Advisor live/deviation monitoring when enabled.

Positive findings:

- Workers use a Redis-backed distributed lease pattern where appropriate.
- Worker health is monitored through `BackgroundWorkerMonitor` and readiness checks.
- Worker/API split is supported by runtime mode.

Gaps:

- No live event writer worker was verified.
- No bucket rollup worker was verified.
- Worker loops still rely heavily on database reads, which is acceptable for background analytical/control workflows but should not be multiplied per Live browser client.

## 10. Authentication, sessions, and security findings

Positive findings:

- Access token is kept in frontend memory rather than localStorage.
- Refresh token is stored in an HTTP-only cookie.
- CSRF middleware protects unsafe methods using cookie/header match.
- Login, MFA, refresh rotation, logout, sessions, and password reset flows are present.
- Admin and operator/admin policies are defined.
- Rate limiting is configured.
- Audit middleware records mutating actions and redacts sensitive fields in request body previews.

Items for later security hardening:

- Review production CSP/security headers in reverse proxy and frontend hosting path.
- Verify refresh-cookie path/domain/SameSite/Secure configuration in deployed topology.
- Verify OpenID Connect provider configuration and failure modes.
- Verify audit retention and integrity monitoring under expected load.

## 11. Observability and reliability findings

Positive findings:

- Serilog structured logging is configured.
- Correlation ID middleware is present.
- Health checks include liveness, database readiness, Redis readiness, and background-worker readiness.
- Prometheus metrics and OpenTelemetry configuration are present.
- Separate readiness/liveness endpoints exist.

Gaps:

- Live connection state is not represented clearly in the frontend.
- Live stream health is not represented as a first-class backend health/degradation signal.
- Current live stream has no replay/backpressure/sequence guarantees.
- Some controller and service files are very large, increasing change risk and requiring carefully phased refactoring.

## 12. Database strategy and TimescaleDB assessment

PostgreSQL is already used with partitioning for several raw event tables. TimescaleDB is not currently verified in the runtime configuration.

User preference update: the modernization roadmap now assumes TimescaleDB as the preferred long-term database direction for time-series/event data, because future processing load, historical analytics cost, retention, and storage growth are valid industrial risks.

Important boundary: TimescaleDB is expected to help mainly with historical and analytical workloads, not with the high-frequency Live page problem by itself. The Live page must still move away from direct database polling and DB-backed per-browser streaming. Otherwise the database can still be overloaded even if it is TimescaleDB.

Expected TimescaleDB benefits if implemented correctly:

- Hypertables for raw time-series/event tables so range queries and chunk pruning are more predictable at scale.
- Better lifecycle management for old raw data through chunk-based retention instead of row-by-row cleanup.
- Compression/columnstore for older historical chunks to reduce disk and IO pressure.
- Continuous aggregates where they are a better fit than application-side repeated recalculation.
- Cleaner long-term separation between raw events, recent live state, persisted buckets, and historical summaries.

TimescaleDB must not be applied to every table. Proposed table treatment:

- Convert to TimescaleDB hypertables after migration design approval: `MeasurementEvents`, `VisualDefectEvents`, `EncoderEvents`, `OperatorEvents`, `LineTelemetryEvents`, `PackagingLoadEvents`, `PackagingWeightEvents`.
- Evaluate as hypertable or normal relational table during Phase 4 design: `AnalyticsBuckets20`. It may benefit from time partitioning by `BucketStartUtc`, but its uniqueness, finalization logic, and query patterns must be preserved.
- Keep as normal PostgreSQL relational tables: users, sessions, products, recipes, ingredients, defect/downtime masterdata, audit logs unless a proven time-series query need exists, AI Advisor governance/config tables, and authentication/security tables.
- Keep VIS image bytes/artifacts outside TimescaleDB unless a durable object-storage design is explicitly approved. Redis TTL remains suitable only for short-lived live image cache, not long-term image evidence.

Data that must be confirmed before migration implementation:

- Expected measurement rates per line and per point.
- Expected VIS event rate and image artifact strategy.
- Expected telemetry/packaging event rate.
- Retention requirements for raw events, compressed events, continuous aggregates, and rollups.
- Query patterns for analytics, reports, OEE, and AI Advisor.
- Backup/restore and deployment complexity.
- Compression and retention policy thresholds.
- Existing data migration size and acceptable maintenance window.
- Whether production will use self-hosted TimescaleDB, managed TimescaleDB, or another supported PostgreSQL-compatible deployment.

Updated recommendation:

- Phase 1 remains stabilization/observability; no TimescaleDB migration yet.
- Phase 2 remains Live architecture refactor; this is still required to prevent live UI load from hitting the database.
- Phase 3 hardens persisted buckets and analytics so the application has clear rollup semantics before database migration.
- Phase 4 becomes TimescaleDB migration and time-series optimization, not a neutral PostgreSQL-vs-Timescale decision. The implementation still requires a migration design, backup/restore rehearsal, rollback strategy, and explicit written approval before execution.

Official design references to validate during Phase 4:

- TimescaleDB is a PostgreSQL extension, so existing SQL/client compatibility can largely remain while adding hypertables, rollups, compression, and retention capabilities.
- Hypertables/chunks should be used for time-series tables with a clear time dimension and appropriate chunk intervals.
- Continuous aggregates should be considered for analytics that repeatedly aggregate raw time-series data.
- Retention policies should drop old chunks rather than deleting millions of rows one by one.
- Compression/columnstore policy choice depends on the exact TimescaleDB version and deployment model.

## 13. Target architecture

### Live operational layer

Target flow:

```text
Acquisition/simulator/device adapter
  -> processing/live-event publisher
  -> LiveStateService updates current in-memory snapshot
  -> Redis stores latest snapshot and short-term replay stream
  -> SignalR hub pushes live events to browsers
  -> bounded async database writer persists durable events
  -> frontend Live page bootstraps snapshot, replays missed events, then subscribes
```

Core requirements:

- Every live event has a monotonic sequence or stream ID, UTC timestamp, event type, line ID, run ID if applicable, schema version, and source identifier.
- Frontend Live page requests latest snapshot first.
- Frontend then connects to SignalR/WebSocket.
- Frontend provides last seen event ID and receives missed events through Redis Stream replay or equivalent.
- Redis Stream is trimmed by time/length according to retention policy.
- Database writer persists to existing typed event tables asynchronously.
- Queue is bounded; overload behavior is explicit and logged.
- UI exposes `live`, `reconnecting`, `stale`, `degraded`, and `offline` states.
- Fallback to bounded recent DB query is allowed only for degraded bootstrap, not as the normal live mechanism.

### Historical/analytical layer

Database remains the source for:

- Analytics.
- Reports.
- AI Advisor.
- 20-minute buckets.
- OEE history.
- Audit.
- Users, products, sessions, recipes, ingredients, defect types, downtime reasons.
- CSV/PDF exports.
- Run history and masterdata.

### 20-minute bucket layer

Target flow:

```text
Persisted raw events
  -> BucketRollupWorker updates current open bucket idempotently
  -> Worker finalizes completed buckets
  -> Analytics/Reports read persisted buckets
  -> Admin-safe recalculation endpoint/script exists for repair
```

Required properties:

- Unique bucket per run/start time.
- UTC-only internal boundary handling.
- Open/current bucket clearly distinguished from finalized bucket.
- Idempotent recomputation.
- Request-time heavy recomputation removed from normal page loads.
- Safe recalculation path documented.

## 14. Data availability and consistency model

| Data type | Source of truth | Live representation | Durable representation | Refresh/replay behavior | Failure behavior |
|---|---|---|---|---|---|
| P1/P2/P3 measurements | Acquisition/processing pipeline | Live snapshot + live event stream | `MeasurementEvents` | Snapshot on refresh; replay from Redis Stream using last event ID | Degraded DB bootstrap if stream unavailable; no silent loss |
| VIS defects/counters | Vision/acquisition pipeline | Live stream + current snapshot; image token cache | `VisualDefectEvents` and image metadata/TTL cache | Snapshot + replay recent defects/counters | Missing image token shown as degraded artifact, not fake data |
| Telemetry | PLC/simulator/acquisition | Live snapshot + event stream | `LineTelemetryEvents` | Snapshot + replay recent telemetry | Stale indicator if no fresh sample |
| Packaging load/weight | Packaging scale/load source | Live snapshot + event stream | `PackagingLoadEvents`, `PackagingWeightEvents` | Snapshot + replay recent samples | Stale/degraded state if source unhealthy |
| Alerts | Alerting service/operator actions | SignalR push + active snapshot | `Alerts` | Snapshot active alerts; replay changes | DB remains durable source; UI shows stale if push disconnected |
| Operator prompts | Line monitoring/operator actions | SignalR push + active snapshot | `OperatorPrompts` | Snapshot active prompts; replay changes | DB remains durable source |
| 20-minute buckets | Persisted raw events | Optional current open preview | `AnalyticsBuckets20` | Read persisted current/final buckets | Worker retry; admin recalculation if needed |
| AI recommendations | Historical DB/rollups/AI services | Not required for live operation | AI Advisor tables | Manual/periodic DB reads | Advisory-only; no automatic industrial action without approval |
| Masterdata/users/audit | Database | Not live | Database | Normal request/response | Standard API errors and audit trail |

## 15. Proposed phased implementation

### Phase 1 — Stabilization and observability foundation

Goal: make the current project safer and easier to change without major behavior changes.

Planned work:

- Document environment variables and runtime modes.
- Add or improve baseline tests around existing API/client behavior where safe.
- Make current polling behavior explicit in documentation.
- Add frontend error/degraded-state handling where low risk.
- Verify and document health endpoints and worker readiness.
- Add logging around current live stream failures rather than silent frontend failure where safe.
- Avoid schema changes unless a blocking bug is found and approved.

Expected effect:

- Lower change risk before the live refactor.
- Better ability to diagnose failures.
- No intentional major behavior change.

Rollback:

- Revert documentation/test/error-handling changes.
- No data migration expected.

### Phase 2 — Live architecture refactor

Goal: move high-frequency Live page behavior away from repeated DB polling.

Planned work:

- Introduce live event contract and sequence/stream ID model.
- Introduce `LiveStateService` for current state.
- Store live snapshot in memory and optionally Redis.
- Add Redis Stream replay for bounded recent live events.
- Add SignalR hub for `/live` operational updates.
- Add bounded async DB writer path for durable event persistence.
- Update simulator/ingestion paths to publish live events instead of only writing DB directly.
- Update Live page to snapshot + connect + replay + render state.
- Add reconnect/stale/degraded/offline UI states.
- Keep existing REST endpoints as temporary fallback/compatibility until stable.

Expected effect:

- Browser refresh becomes snapshot + replay safe.
- Database is protected from per-client high-frequency live polling.
- Operators get predictable connection/degradation indicators.

Rollback:

- Feature flag back to legacy polling/SSE.
- Keep old endpoints during transition.
- Disable live event publisher/hub if needed.

### Phase 3 — Analytics and 20-minute bucket hardening

Goal: make 20-minute buckets reliable, idempotent, and not recomputed heavily on every page load.

Planned work:

- Add BucketRollupWorker.
- Update current/open bucket periodically.
- Finalize completed buckets.
- Keep admin-safe recalculation path.
- Ensure no duplicate bucket records.
- Add tests for UTC boundaries, duplicate prevention, open/final states, and idempotency.
- Update Analytics/Reports endpoints to read persisted rollups during normal operation.

Expected effect:

- Analytics and Reports become more predictable.
- Page loads stop doing normal heavy bucket computation.
- Bucket correctness becomes testable and repairable.

Rollback:

- Disable bucket worker.
- Temporarily re-enable existing request-time `EnsureBuckets20` fallback.
- Preserve all raw events and existing bucket data.

### Phase 4 — TimescaleDB migration and time-series optimization

Goal: migrate eligible historical/time-series event storage to TimescaleDB so future analytics, reporting, retention, and long-range queries use less CPU/IO than repeatedly scanning ordinary relational event tables.

This phase assumes TimescaleDB is the preferred target for time-series data, but it still must be implemented safely. The phase must start with migration design and dry-run validation before any production-like database is converted.

Planned work:

- Pin the exact TimescaleDB deployment target and version: self-hosted TimescaleDB image, managed TimescaleDB, or another approved option.
- Update Docker/deployment configuration to support TimescaleDB while keeping Redis and backend/worker separation unchanged.
- Add a guarded migration that enables the TimescaleDB extension only in approved environments.
- Convert eligible event tables to hypertables after verifying `TsUtc`/time-column nullability, constraints, indexes, and foreign keys:
  - `MeasurementEvents`
  - `VisualDefectEvents`
  - `EncoderEvents`
  - `OperatorEvents`
  - `LineTelemetryEvents`
  - `PackagingLoadEvents`
  - `PackagingWeightEvents`
- Evaluate `AnalyticsBuckets20` as either a hypertable keyed by `BucketStartUtc` or a normal table with improved indexes. Preserve the existing uniqueness semantics and bucket finalization behavior.
- Keep masterdata, users, sessions, auth/security, products, recipes, and governance tables as normal relational PostgreSQL tables.
- Define chunk intervals per table based on expected ingest rate and query windows.
- Add/adjust indexes for common filters: `RunId`, `Point`, `TsUtc`, product/bread identifiers, event type, and report windows.
- Add compression/columnstore policy for older immutable event chunks after validating the exact TimescaleDB version API.
- Add retention policies only after written approval of raw-data retention windows and legal/audit requirements.
- Evaluate TimescaleDB continuous aggregates for repeated historical analytics, while preserving the application-managed 20-minute bucket semantics from Phase 3 unless a replacement is explicitly approved.
- Add migration smoke tests and data validation checks: row counts before/after, min/max timestamps, sample event equality, bucket query equality, and representative report equality.
- Add performance comparison scripts for key queries before and after migration.
- Document backup/restore, rollback, and disaster recovery for the TimescaleDB deployment.

Expected effect:

- Historical range queries should scan fewer irrelevant rows because hypertables can prune chunks by time.
- Old raw-event storage can become cheaper through compression/columnstore policies.
- Data lifecycle management should become safer because retention can drop chunks rather than deleting individual rows.
- Repeated analytics may use continuous aggregates or persisted rollups instead of recalculating from raw events on every request.
- The benefit must be verified with measurements; TimescaleDB improves the database layer but does not replace the Live snapshot/replay architecture from Phase 2.

Rollback:

- Take a tested logical and/or physical backup before migration.
- Rehearse restore into a clean PostgreSQL/TimescaleDB environment before production use.
- Treat rollback as database restore or blue/green cutover back to the previous PostgreSQL database, not as a trivial `DROP EXTENSION` operation.
- Keep application code compatible with existing SQL shapes wherever possible to reduce rollback risk.
- Do not enable destructive retention policies until backup/restore and compliance retention requirements are approved.

### Phase 5 — Industrial acquisition abstraction

Goal: prepare for real industrial devices without faking hardware support.

Planned work:

- Add clean acquisition interfaces such as `IAcquisitionSource`.
- Implement simulator through the same interface.
- Define event contracts for measurements, visual defects, telemetry, packaging, health, and dropped-frame indicators.
- Add bounded buffers/backpressure handling.
- Add acquisition health/status endpoint.
- Add future SICK/GenICam adapter skeleton only if approved, clearly marked as requiring real SDK/hardware validation.

Expected effect:

- Hardware integration can be added safely later.
- Simulator and real devices share contracts.

Rollback:

- Simulator can remain active.
- Real adapter code can remain disabled until validated.

### Phase 6 — Production readiness, QA, and deployment hardening

Goal: prepare the system for reliable industrial deployment.

Planned work:

- Finalize Docker/deployment documentation.
- Add operational runbook.
- Add backup/restore guide.
- Add incident/debug guide.
- Add performance/load test scenarios.
- Expand security review.
- Verify auth/session behavior in production topology.
- Remove dead code and obsolete patch artifacts only with approval.
- Finalize test suite and release checklist.

Expected effect:

- System becomes easier to operate, audit, troubleshoot, and recover.

Rollback:

- Documentation and test changes are low risk.
- Any cleanup/removal requires explicit approval and can be reverted from source control.

## 16. Test strategy

Required across later phases:

- Backend unit tests for live state, event contracts, bucket logic, and acquisition abstractions.
- Backend integration tests for Redis snapshot/stream replay, SignalR connection lifecycle, database writer persistence, and health checks.
- Migration tests where possible.
- Frontend tests for Live page snapshot loading, reconnecting, stale/degraded/offline states, and error states.
- Frontend tests for protected routes and authentication/session behavior.
- Bucket tests for no duplicates, UTC boundaries, open/final status, and idempotent recomputation.
- Simulator-to-live-to-database flow tests.
- Fallback behavior tests for Redis unavailable, database writer failure, SignalR reconnect, and degraded DB bootstrap.

Commands to run in a complete dev/build environment:

```bash
dotnet test backend.Tests
cd frontend && npm test
cd frontend && npm run typecheck
cd frontend && npm run build
docker compose up --build
```

## 17. Deployment strategy

Recommended deployment flow:

1. Run database migrator explicitly before backend API/worker rollout.
2. Start backend API in `ApiOnly` mode.
3. Start backend worker in `WorkerOnly` mode.
4. Verify `/health/live` and `/health/ready`.
5. Verify Redis and database readiness.
6. Verify worker readiness.
7. Verify Prometheus metrics and logs.
8. Verify frontend can refresh, authenticate, and reach APIs.
9. For live architecture phases, verify snapshot, replay, live push, and degraded fallback.

Use feature flags for Phase 2 live refactor so legacy polling fallback can remain available during controlled rollout.

## 18. Rollback strategy

General rules:

- No raw production data should be deleted by these phases.
- Every schema change requires a forward migration and a documented rollback or recovery strategy.
- Major behavior changes must be gated or reversible where possible.
- Existing endpoints should remain during transition until replacement behavior is verified.

Phase-specific rollback:

- Phase 0: remove this document or restore original ZIP.
- Phase 1: revert documentation/test/error-handling changes.
- Phase 2: disable new live feature flag and return Live page to legacy polling/SSE while preserving new code for investigation.
- Phase 3: disable bucket worker and use existing request-time bucket generation temporarily.
- Phase 4: TimescaleDB migration rollback must be designed before implementation; rollback should be based on tested backup/restore or blue/green database cutover, not a trivial extension removal.
- Phase 5: keep simulator as active adapter; keep hardware adapters disabled until validated.
- Phase 6: operational documentation changes are reversible; code cleanup requires source-control rollback.

## 19. Risks and unknowns

High-risk verified areas:

- Live page currently creates repeated DB load and has no replay-safe reconnect model.
- `/live/stream` queries the DB every second per connected client.
- Stream failure is not clearly surfaced to users.
- Simulator pending events are in-memory before flush.
- 20-minute bucket service persists data but is called on analytics/report request paths.
- Very large AI Advisor and analytics service files increase refactor risk.

Unknowns requiring confirmation before later phases:

- Expected event rates and number of simultaneous operator displays.
- Required retention for raw measurements, images, Redis replay stream, and rollups.
- Real hardware protocol/SDK availability for SICK/GenICam or other vision systems.
- Production topology for Redis, PostgreSQL, reverse proxy, TLS, domains, and auth provider.
- Required RPO/RTO, backup frequency, restore validation, and audit retention.
- Whether images need durable object storage beyond Redis TTL.

## 20. Items requiring written approval before implementation

Approval is required before Phase 1 begins.

Specific decisions that require written approval in later phases:

1. Proceed with Phase 1 stabilization and observability foundation.
2. Introduce SignalR and Redis Stream replay in Phase 2.
3. Keep legacy polling/SSE as a temporary fallback during the live refactor.
4. Add bounded async database writer for live events.
5. Add BucketRollupWorker and change normal bucket endpoint behavior in Phase 3.
6. Add or alter database schema/indexes for bucket hardening if needed.
7. Proceed with the TimescaleDB migration design in Phase 4, including exact deployment target, hypertable list, chunk intervals, compression, retention, backup/restore, and rollback plan.
8. Add acquisition abstraction and simulator adapter in Phase 5.
9. Add any future SICK/GenICam adapter skeleton; real hardware support must not be claimed without hardware/SDK validation.
10. Remove obsolete patch scripts or generated notes in Phase 6.

## 21. Phase 0 conclusion

The project already contains useful foundations: .NET 8 backend, React frontend, PostgreSQL schema and migration discipline, Redis, Dockerized runtime, authentication/session handling, health checks, Prometheus/OpenTelemetry hooks, background workers, persisted bucket data, and simulator support.

The largest production-readiness gap is the live operational layer. It currently depends on database polling and DB-polled SSE rather than a replay-safe live state/event architecture. The 20-minute bucket layer is partially mature because buckets are persisted and uniquely keyed, but it should be moved out of normal request-time recomputation and into a background rollup model.

Recommended next step: approve Phase 1 only. Phase 1 should stabilize observability, documentation, and baseline tests without changing the major data architecture yet.
