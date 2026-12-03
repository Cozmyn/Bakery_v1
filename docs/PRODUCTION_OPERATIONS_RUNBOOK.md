# Production operations runbook

This runbook is for release owners and on-call engineers operating the Bakery AI Advisor industrial application after the Phase 1-5 modernization work.

## Production stance

The application is an advisory and visibility platform. It must not be treated as machine-control, PLC, SCADA, HMI, legal-metrology, or automatic recipe-control software. AI Advisor output remains advisory-only and requires human review.

## Critical runtime dependencies

| Dependency | Required for | Failure impact |
|---|---|---|
| TimescaleDB/PostgreSQL | durable events, users, products, reports, AI Advisor, buckets | API readiness unhealthy; historical and admin pages unavailable |
| Redis | live snapshot/replay, worker leases, VIS image TTL cache | Live realtime may degrade; worker coordination degraded |
| Backend API | all API routes, auth, workers when combined mode | frontend cannot load authenticated data |
| Backend worker | bucket rollups, monitoring workers, background processing in production split mode | analytics rollups may become stale |
| Frontend | operator/admin UI | API may remain healthy but browser UI unavailable |
| TLS/proxy | secure cookies, CSRF, browser trust | auth/session risk if disabled in production |

## Normal deployment sequence

1. Confirm a change ticket exists and names the release version.
2. Confirm the production `.env.production` file has no placeholders.
3. Run the read-only preflight:

```bash
ENV_FILE=.env.production bash scripts/ops/production_preflight.sh
```

4. Take a database backup and keep the manifest/checksum:

```bash
BACKUP_DIR=/secure/backups/bakery RELEASE_VERSION=<version> CHANGE_TICKET=<ticket> bash scripts/db/backup_production.sh
```

5. Rehearse restore in a clone before a high-risk database release.
6. Start the production stack with the migrator overlay:

```bash
docker compose --env-file .env.production -f docker-compose.yml -f docker-compose.prod.yml -f docker-compose.tls.yml --profile tls up -d --build
```

7. Verify runtime health:

```bash
BACKEND_URL=https://<host> FRONTEND_URL=https://<host> bash scripts/ops/production_preflight.sh
```

8. Confirm `/health/ready` is healthy after the worker startup grace window.
9. Confirm the Live page shows realtime connected, not degraded.
10. Confirm Analytics 20-minute buckets show persisted rollup metadata.
11. Attach CI evidence, preflight output, migration output, smoke-check output, and backup manifest to the release ticket.

## Daily operational checks

| Check | Expected state | Action if abnormal |
|---|---|---|
| Backend `/health/live` | healthy | restart API container only after checking logs |
| Backend `/health/ready` | healthy | identify failing dependency in readiness payload/logs |
| Frontend `/healthz` | HTTP 200 | check frontend container/proxy |
| Redis health | healthy | check Redis memory, connectivity, password |
| TimescaleDB readiness | extension and hypertables present | stop deployment and investigate migration state |
| Analytics bucket worker | recent heartbeat and no repeated failures | check `backend-worker` logs and worker lease |
| Acquisition health | simulator or future source status clear | validate source status before trusting live data |
| Live page status | connected or explicitly degraded | use realtime probe and backend logs |

## Live/realtime checks

The Live page should prefer Phase 2 realtime snapshot/replay. Use this authenticated probe when investigating refresh/reconnect issues:

```bash
python3 scripts/ops/live_realtime_probe.py \
  --base-url https://<backend-host> \
  --bearer-token "$ACCESS_TOKEN" \
  --output artifacts/live-realtime-probe.json
```

If the realtime probe fails but legacy REST polling still works, the UI may remain partially usable in degraded mode. Treat this as an incident for industrial operations because refresh/reconnect behavior is no longer at the intended reliability level.

## Analytics and bucket checks

Phase 3 moved bucket generation to `AnalyticsBucketRollupWorker`. Analytics and Reports should read persisted `AnalyticsBuckets20` rows and should not recompute buckets on page load.

When bucket data looks stale:

1. Check `backend-worker` readiness and logs.
2. Check Redis worker lease health.
3. Confirm the relevant run is running, draining, recently closed, or has non-final buckets.
4. Confirm database connectivity and TimescaleDB readiness.
5. Do not manually edit bucket rows unless a DBA-approved repair plan exists.

## TimescaleDB checks

Before and after a TimescaleDB-related release, run:

```bash
psql "$DATABASE_URL" -f scripts/db/timescale/phase4_preflight.sql
psql "$DATABASE_URL" -f scripts/db/timescale/phase4_validate.sql
```

Retention and compression policies are not enabled by default. Do not enable data-dropping retention until production retention requirements are approved in writing.

## Evidence to keep per release

- CI run URL and status.
- Rendered Docker Compose config evidence.
- Backend/frontend test evidence.
- Migration inventory and migration runner output.
- Database backup manifest and checksum.
- Restore rehearsal evidence for database-changing releases.
- Production preflight output.
- Runtime smoke-check output.
- Known limitations and explicit go/no-go decision.

## Known production limitations after Phase 6

- Backend build/tests could not be executed in the ChatGPT container because the .NET SDK is not installed there; CI must execute them.
- Real SICK/GenICam hardware integration is not implemented or validated.
- TimescaleDB retention/compression policies are planned but intentionally not enabled without retention approval.
- Live page still has a DB-backed P3 volume trend query every 15 seconds while running.
- Simulator delayed downstream events can still be lost if the process terminates before flush; Phase 5 exposes this as acquisition health but does not make the simulator queue durable.
