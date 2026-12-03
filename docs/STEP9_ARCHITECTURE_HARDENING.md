# Step 9 - Architecture Hardening

Date: 2026-05-14  
Package: `bakery_ai_advisor_step9_architecture_hardening.zip`

## Purpose

This step reduces the production risk called out in the reviews: background jobs were embedded in the API process, API routes were unversioned, `LINE-1` was the implicit line identity, and the live dashboard calculated shifts with hardcoded controller logic.

## What changed

### 1. API and worker process separation

The backend now supports three runtime modes through `BackgroundWorkers:Mode`:

| Mode | API controllers | Background jobs | Intended use |
|---|---:|---:|---|
| `ApiAndWorkers` | yes | yes | local development only |
| `ApiOnly` | yes | no | production API replicas |
| `WorkerOnly` | no | yes | dedicated production worker service |

Production validation rejects `ApiAndWorkers`. This prevents API replicas from accidentally duplicating background work when scaled horizontally.

### 2. Production `backend-worker` service

`docker-compose.prod.yml` now defines a dedicated `backend-worker` service with:

```text
BackgroundWorkers__Mode=WorkerOnly
```

The production `backend` service uses:

```text
BackgroundWorkers__Mode=ApiOnly
```

### 3. Redis-backed distributed worker leases

All five hosted workers now acquire a short Redis lease before executing a cycle:

- `LineMonitoringService`
- `TrackingJobService`
- `RunClosingService`
- `AlertingService`
- `AIAdvisorLiveMonitorHostedService`

This gives an extra safety layer if more than one worker process starts accidentally. The lease is released with a compare-and-delete Lua script and expires automatically if the worker crashes.

### 4. Versioned API prefix support

A lightweight middleware now supports `/v1/...` URLs without breaking existing clients. Example:

```text
/v1/live/summary -> /live/summary
/v1/ai-advisor/readiness -> /ai-advisor/readiness
```

The response includes:

```text
X-Api-Version: v1
```

Legacy unversioned routes remain available during migration.

### 5. First-class run line identity

`Run` now has:

```csharp
public string LineId { get; set; } = "LINE-1";
```

A new migration adds the column and index:

```text
20260514_000003_architecture_hardening.sql
```

`RunsController.Start` accepts an optional `LineId`, and only blocks another running run on the same line. This is the first practical step away from single-line assumptions.

### 6. AI features use run line identity

AI historical snapshots and live windows now use `run.LineId` before falling back to `Advisor:DefaultLineId`.

### 7. Live dashboard shift resolution

`LiveController.Summary` now uses `ShiftResolverService`, which reads active `ShiftCalendars` rows. The old hardcoded 06:00/14:00/22:00 controller calculation is now only a fallback if no configured calendar matches.

### 8. Safer request caps

AI root-cause scoring and recommendation generation now cap `MaxDeviations` at 50 instead of 250. High-volume list endpoints were also tightened to 100 rows per request in the controller.

## Files added

- `backend/Services/WorkerRuntimeOptions.cs`
- `backend/Services/DistributedWorkerLease.cs`
- `backend/Middleware/ApiVersionPrefixMiddleware.cs`
- `backend/Services/ShiftResolverService.cs`
- `backend/Services/LineIdentityService.cs`
- `backend/Database/Migrations/20260514_000003_architecture_hardening.sql`
- `backend/Database/Rollbacks/20260514_000003_architecture_hardening.rollback.sql`
- Canonical migration inventory remains under `backend/Database/Migrations` and `backend/Database/Rollbacks`; legacy `db/migrations` and `db/rollbacks` are deprecated audit snapshots only.
- `backend.Tests/ArchitectureHardeningTests.cs`

## Files modified

- `backend/Program.cs`
- `backend/Models/Run.cs`
- `backend/Data/AppDbContext.cs`
- `backend/Controllers/RunsController.cs`
- `backend/Controllers/LiveController.cs`
- `backend/Controllers/AIAdvisorController.cs`
- `backend/Services/BackgroundWorkerMonitor.cs`
- `backend/Services/ProductionConfigurationValidator.cs`
- `backend/Services/LineMonitoringService.cs`
- `backend/Services/TrackingJobService.cs`
- `backend/Services/RunClosingService.cs`
- `backend/Services/AlertingService.cs`
- `backend/Services/AIAdvisorLiveMonitorHostedService.cs`
- `backend/Services/AIRunFeatureSnapshotService.cs`
- `backend/Services/AILiveFeatureWindowService.cs`
- `backend/Services/AIRootCauseScoringService.cs`
- `backend/Services/AIRecommendationService.cs`
- `docker-compose.yml`
- `docker-compose.prod.yml`
- `.env.example`
- `.env.production.example`
- `README.md`

## Deployment notes

Production deployment order remains:

1. Start PostgreSQL and Redis.
2. Run `db-migrator`.
3. Start `backend` in `ApiOnly` mode.
4. Start `backend-worker` in `WorkerOnly` mode.
5. Start frontend and TLS proxy.

## Remaining architecture work

This step is not a full enterprise-scale architecture rewrite. Remaining work includes:

- message queue based ingestion and job dispatch
- full multi-site/tenant model
- per-line UI selector across all pages
- Kubernetes leader-election alternative if Redis is not approved
- formal API compatibility/deprecation policy
- deeper pagination/cursor contracts for every list endpoint
