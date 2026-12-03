# Phase 4 Delivery - TimescaleDB Migration and Time-Series Optimization

Date: 2026-06-03

## Scope completed

Phase 4 implements the approved direction to move high-volume time-series storage to TimescaleDB. The goal is to reduce future database CPU/IO pressure for time-window queries, historical scans, rollups, and retention/compression operations while keeping the Phase 2 live architecture and Phase 3 bucket worker behavior intact.

This phase does not add retention/drop policies and does not enable compression/columnstore automatically. Those features can save storage and processing, but they also change lifecycle, backup/restore, and historical-query behavior, so they require separate approval after this migration is validated.

## Deployment changes

Updated database runtime images:

- `docker-compose.yml`: `db` now uses `timescale/timescaledb:latest-pg16`.
- `docker-compose.demo.yml`: demo `db` now uses `timescale/timescaledb:latest-pg16`.
- `docker-compose.db-dryrun.yml`: dry-run `dryrun-db` now uses `timescale/timescaledb:latest-pg16`.
- `.github/workflows/ci.yml`: CI PostgreSQL service now uses `timescale/timescaledb:latest-pg16`.

The SQL migrator containers still use `postgres:16` because they only need `psql`; the server is the component that must provide the TimescaleDB extension.

## Database migration added

Added:

- `backend/Database/Migrations/20260518_000018_timescaledb_hypertables.sql`
- `backend/Database/Rollbacks/20260518_000018_timescaledb_hypertables.rollback.sql`

The migration:

1. Enables `uuid-ossp` and `timescaledb` extensions.
2. Creates `TimescaleMigrationAudit` for migration traceability.
3. Converts these PostgreSQL-partitioned event tables into TimescaleDB hypertables by creating new hypertables, copying data, renaming the original partitioned parents to legacy names, and keeping the old data available for controlled rollback/reconciliation:
   - `MeasurementEvents`
   - `VisualDefectEvents`
   - `EncoderEvents`
   - `OperatorEvents`
4. Converts these previously plain PostgreSQL tables into hypertables:
   - `LineTelemetryEvents`
   - `PackagingLoadEvents`
   - `PackagingWeightEvents`
   - `AnalyticsBuckets20`
5. Recreates query-critical indexes used by Live fallback, Analytics, Reports, AI Advisor, and bucket workflows.
6. Does not drop old partitioned data.
7. Does not add data retention/drop policies.
8. Does not add compression/columnstore policies.
9. Does not wire application reads to a continuous aggregate yet.

## Hypertable chunk policy in this phase

| Table | Time column | Chunk interval | Reason |
|---|---|---:|---|
| `MeasurementEvents` | `TsUtc` | 1 day | Highest-volume measurement stream; keeps hot chunks bounded. |
| `VisualDefectEvents` | `TsUtc` | 1 day | Defect/image metadata can grow quickly and is queried by time/run. |
| `EncoderEvents` | `TsUtc` | 1 day | Operational speed/stoppage stream. |
| `OperatorEvents` | `TsUtc` | 7 days | Lower-volume event stream. |
| `LineTelemetryEvents` | `TsUtc` | 1 day | Live process telemetry and historical process context. |
| `PackagingLoadEvents` | `TsUtc` | 1 day | Packaging count stream. |
| `PackagingWeightEvents` | `TsUtc` | 1 day | Packaging weight stream. |
| `AnalyticsBuckets20` | `BucketStartUtc` | 30 days | Persisted rollups are lower volume; larger chunks reduce management overhead. |

These intervals are conservative starting points. They should be revisited after measuring actual row rates, chunk sizes, and query plans in the pilot environment.

## Health/readiness changes

Updated:

- `backend/Services/HealthChecks.cs`
- `backend/Program.cs`

Added `TimescaleDbReadinessHealthCheck` to `/health/ready`. It verifies:

- `timescaledb` extension exists.
- All expected hypertables exist:
  - `MeasurementEvents`
  - `VisualDefectEvents`
  - `EncoderEvents`
  - `OperatorEvents`
  - `LineTelemetryEvents`
  - `PackagingLoadEvents`
  - `PackagingWeightEvents`
  - `AnalyticsBuckets20`

If the extension or any required hypertable is missing, readiness becomes unhealthy instead of silently running against the wrong storage model.

## Operational scripts added

Added:

- `scripts/db/timescale/phase4_preflight.sql`
- `scripts/db/timescale/phase4_validate.sql`

Use preflight before migration to check extension availability, table sizes, estimated row counts, and current partition counts.

Use validate after migration to confirm extension version, expected hypertables, and `TimescaleMigrationAudit` entries.

## Data safety and rollback strategy

This migration changes physical storage, so rollback is not a simple source-code revert.

Safe rollback strategy:

1. Stop API and worker writers.
2. Restore the tested pre-migration database backup/snapshot, or fail back to a blue/green source database kept read-only during cutover validation.
3. Point application connection strings back to the restored source.
4. Re-run validation before returning traffic.

The rollback SQL intentionally raises an exception instead of attempting a blind destructive rollback. A blind `DROP`/`RENAME` after the application has written new rows into Timescale hypertables could lose post-migration data or duplicate rows.

The migration keeps old PostgreSQL-partitioned tables with suffix `_pg_partitioned_before_timescale_20260518`, but they are not a substitute for a tested backup/restore plan.

## Reliability and performance impact

Expected benefits:

- Historical time-window queries can use TimescaleDB chunk exclusion instead of large monolithic or manually managed ranges.
- Future compression/columnstore and retention policies can operate at chunk level once approved.
- Operational table partition management moves from custom quarterly scripts toward TimescaleDB-managed chunks.
- Readiness now detects accidental deployment against plain PostgreSQL or incomplete hypertable conversion.

Important limits:

- TimescaleDB does not replace the Phase 2 live architecture. The Live page still needs live snapshot/replay for operational state and should not rely on database polling as the primary live path.
- `/analytics/p3-volume` still uses direct database queries; it should be optimized in a later phase using either live trend state, persisted rollups, or an approved continuous aggregate.
- Compression/columnstore is not enabled yet.
- Retention/drop policies are not enabled yet.
- The migration was not executed in this container because no PostgreSQL/TimescaleDB server is available here.

## Manual deployment sequence

For a production-like environment:

1. Stop writes or move traffic away from the database being migrated.
2. Take a verified database backup/snapshot.
3. Restore the backup into the dry-run environment.
4. Run `scripts/db/timescale/phase4_preflight.sql`.
5. Run the migrator/apply-and-exit path against the dry-run database.
6. Run `scripts/db/timescale/phase4_validate.sql`.
7. Run backend integration tests and representative Analytics/Reports queries against dry-run.
8. Measure query plans and table/chunk sizes.
9. Repeat in production maintenance window or use blue/green cutover.
10. Confirm `/health/ready` includes healthy `timescaledb` status.

## Test results in this environment

Executed:

```bash
cd frontend && npm test
```

Result: 44 tests passed, 0 failed.

New Phase 4 guard tests verify that:

- Docker/runtime DB services use the TimescaleDB image.
- The new canonical migration enables the extension and targets all required hypertables.
- Rollback documentation refuses blind destructive rollback.
- Readiness includes a TimescaleDB health check.

Not executed here:

- Backend build/tests, because this container does not provide the .NET SDK.
- Actual database migration, because this container does not provide a running PostgreSQL/TimescaleDB server.
- Full frontend typecheck/build, because the unpacked project does not include `node_modules`.

## Next proposed phase

Phase 5 should introduce the industrial acquisition abstraction so real device integration can be added without faking hardware support. A smaller approved sub-phase may also be useful before Phase 5 to benchmark TimescaleDB query plans and decide whether to add compression/columnstore, retention policies, or continuous aggregates.
