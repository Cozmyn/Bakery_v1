# Bakery Line — ETAPA 6 (FINAL) • Industrial Platform (2026 UX)

Acest ZIP este livrabilul **FINAL (ETAPA 6/6)** pe stack-ul S1:
- Backend: **.NET 8 Web API**
- DB: **PostgreSQL** (raw events păstrate)
- Cache (VIS images TTL): **Redis (RAM only, no persistence)**
- Frontend: **React + TypeScript (Vite build served by production Nginx container)**

## Ce include (end-to-end)
- Login + RBAC (Admin / Operator)
- Admin: Products + Segments + Tolerances (incl. weight) + Densities + Recipes/Ingredients + publish gate
- Live Cockpit: P1 / P2 / VIS (defects cu imagini LIVE TTL) / P3 + Quick Actions (minimal typing)
- Multi-batch per run: MixedAt + AddedToLineAt + proofing actual minutes
- Mix Sheet (batch): operator vede rețeta standard, poate ajusta gramaje/adăuga ingrediente; total mixer kg vs standard
- Discard batch (mix aruncat) -> Waste event (MIX_SCRAP) cu D8/D9/D10
- Changeover + End production (Draining WIP) + Downtime/Belt-empty mandatory prompts
- Analytics: heatmap 10-min buckets pe **20 rânduri** (P1 vs P2 + VIS defects + P3 post-freeze)
- OEE per segment (Availability/Performance/Quality) + waterfall losses + monetizare speed loss
- Reports:
  - list runs + run report + CSV export (bucketed OEE)
  - **Trends** pe perioade (shift/day/week) overlap-aware (eveniment-time)
  - **Pareto** downtime (minute + cost) + pareto defecte (cu avg speed seg3)
  - **Explain why** (timeline drill-down: defecte, speed, stops, P2 growth delta, operator events)
  - **Batch & recipe insights** (proofing compliance + recipe variance + calibration stability)
  - **Changeover performance** report
- **Alert Center persistent** (severity/ACK/snooze) + spike detection (defect spike, P2 growth drift)
- Defect taxonomy extins (ars/necopt/fara scoring/deformata/crapata/etc.) ca master data + endpoints Admin pentru editare
- UX heavy-use (2026): **Ctrl+K** quick nav, **F1** downtime, **F2** batch, **Kiosk mode**, skeleton loaders
- Simulator (single instance)

## IMPORTANT (conform cerințelor tale)
- **NU stocăm imagini**: sunt doar în Redis cu TTL (default 120s). DB reține doar metadata + token.
- **NU ștergem date din DB**: evenimentele rămân în tabelele raw (pentru rapoarte ulterioare).
- Timp intern: UTC. UI afișează local (browser).

## DB partitioning (industrial, calendar-quarter)
Acest proiect pornește **direct** cu event tables partitioned în PostgreSQL, pe **trimestre calendaristice** (Ian–Mar, Apr–Iun, Iul–Sep, Oct–Dec).

- Scripturile din `db/init/` creează schema completă + tabelele de events ca `PARTITION BY RANGE (TsUtc)`.
- La inițializare se creează:
  - partiție `*_default` (safety net)
  - trimestrul anterior + următoarele **12 trimestre** (~3 ani)

Aplicația rulează și un **DbMigrationService** la startup (best-effort) care poate crea trimestrul următor dacă DB-ul e deja partitioned.

**IMPORTANT:** scripturile din `db/init/` rulează doar la prima inițializare a volumului Postgres.
Dacă ai rulat proiectul înainte, pornește de la 0 cu:

```bash
docker compose down -v
docker compose up --build
```

---

## Rulare pe Windows 11 (Docker Desktop)

### 1) Prerechizite
- Docker Desktop (cu WSL2)

### 2) Start
În folderul proiectului:
```bash
copy .env.example .env
# editează .env și pune un JWT_SECRET de minim 32 caractere
# pentru Production setează ALLOWED_ORIGINS la URL-ul frontend-ului, ex: https://bakery.example.com
# setează VITE_API_BASE_URL la URL-ul public al backend-ului folosit la build-ul frontend

docker compose up --build
```


### Frontend production container

The frontend Docker image is now a production static image:

- build stage: `node:22-bookworm-slim`, public npm registry, pinned npm, frontend tests/typecheck, `npm run build`
- runtime stage: `nginx:1.27-alpine`, serving only the generated `dist/` files
- container port: `8080`; host port in Compose remains `5173`
- `/healthz` returns `200 ok` for container checks
- runtime uses the non-root `nginx` user
- security headers, gzip, SPA fallback, and long-lived asset cache headers are configured in `frontend/nginx.conf`

`VITE_API_BASE_URL` is a build-time value for Vite. Change it in `.env` and rebuild the frontend image when the public backend URL changes.

### Step 3 auth/session hardening

- The frontend no longer stores access tokens, refresh tokens, or roles in `localStorage`. Access tokens live in React memory only.
- Refresh tokens are issued as backend-managed `HttpOnly`, `SameSite=Strict` cookies scoped to `/auth`; Production cookies are always `Secure`.
- `/auth/refresh` rotates the refresh cookie and returns a new in-memory access token.
- Redis stores refresh sessions by `SHA-256(refreshToken)` key, not by the raw refresh token.
- Repeated failed login attempts are throttled via Redis.
- Admin-created or reset local passwords must satisfy the configured password policy.

See `docs/STEP3_SECURE_AUTH_SESSIONS.md` for the implementation notes and deferred enterprise-auth items.

### 3) Acces
- Frontend: http://localhost:5173
- API/Swagger in development: http://localhost:8081/swagger

### 4) Useri seed (DEV only)
- Demo users are created only in `Development` or when `SEED__ENABLEDEMOSEED=true` outside production.
- `Production` blocks demo seeding and refuses to start if demo accounts such as `admin@local` or `operator@local` are present.
- For the first production start with an empty `Users` table, configure `SEED__BOOTSTRAPADMINEMAIL` and `SEED__BOOTSTRAPADMINPASSWORD`, log in once, then remove the bootstrap password from the runtime environment.
- Seed logic never resets existing passwords and never deletes customer-created users.


## Calculation safety note

The project has two different bucket concepts:

- `AnalyticsBucket20` is the existing P1/P2/VIS/P3 20-minute visual bucket and should remain stable unless explicitly approved.
- OEE buckets are APQ/reporting time windows in `OeeService`.

See `docs/calculations.md` before modifying either calculation path.

Default OEE bucket mode is still `legacy`. A new optional diagnostic mode is available with `bucketMode=strict`.

---

## AI Advisor production release candidate - advisory-only production intelligence

This ZIP also includes the AI Advisor production release candidate through Step 10, with the updated AI Advisory UI layout.

The AI Advisor is a **read-only/advisory-only** production intelligence layer. It reads production data, creates benchmarks, detects deviations, scores likely root causes, generates text recommendations, and records human workflow decisions.

It does **not** control machines. It cannot modify oven/proofer/line-speed/packaging settings, start or stop equipment, write to PLC/SCADA/HMI, or change recipes automatically.

Main AI Advisor documents:

- `docs/START_HERE.md`
- `docs/AI_ADVISOR_UI_GUIDE.md`
- `docs/AI_ADVISOR_IMPLEMENTATION_PLAN.md`
- `docs/AI_ADVISOR_VALIDATION_CHECKLIST.md`
- `docs/AI_ADVISOR_OPERATOR_RUNBOOK.md`
- `docs/AI_ADVISOR_FINAL_PACKAGE_NOTES.md`
- `docs/AI_ADVISOR_PRODUCTION_STEP8_HUMAN_WORKFLOW_AUDIT_REPORT.md`
- `docs/AI_ADVISOR_PRODUCTION_STEP9_EXPERT_PILOT_REPORT.md`
- `docs/AI_ADVISOR_PRODUCTION_STEP10_RELEASE_GOVERNANCE_REPORT.md`
- `docs/compliance/LEGAL_METROLOGY_SCOPE.md`

Default runtime setting:

```json
"Advisor": {
  "Enabled": false
}
```

Use the AI Advisor page manually as Admin first. Enable runtime monitoring only after completing the validation checklist.

Current AI Advisor UI layout:

- top readiness ribbon,
- main decision card,
- process-stage causal map,
- What the AI cannot see card,
- Operator / Engineer / Audit views,
- Step 8/9/10 governance panels in Audit view,
- raw JSON limited to Audit view.

## Step 3 extended enterprise authentication update

This package adds optional enterprise OIDC SSO scaffolding, TOTP MFA, session management UI, password-reset token workflow, double-submit CSRF protection, Redis AUTH, and an optional Caddy TLS reverse-proxy profile.

Important limitation: native SAML cannot be completed generically inside this zip because real SAML deployment requires customer IdP metadata, signing certificates, ACS URL registration, and usually a SAML-specific library or SAML-to-OIDC broker. The implemented enterprise path is OpenID Connect, with SAML recommended through the customer's IdP/broker when required.

## Step 4 production configuration hardening

This package adds a production fail-fast configuration gate. When `ASPNETCORE_ENVIRONMENT=Production`, the API now refuses to start if unsafe defaults are still present.

Production now requires, at minimum:

- `APP_PUBLIC_BASE_URL` / `App__PublicBaseUrl` set to a real HTTPS URL
- `APP_ALLOWED_HOSTS` / `AllowedHosts` set to the real production hostname(s), never `*`
- `ALLOWED_ORIGINS` set to HTTPS browser origin(s), never localhost or wildcard
- non-default PostgreSQL, Redis, and JWT secrets
- `JWT_REQUIRE_SECURE_REFRESH_COOKIE=true`
- `CSRF__REQUIRESECURECOOKIE=true`
- `PASSWORDRESET__EXPOSETOKENINDEVELOPMENTRESPONSE=false`
- `SEED__ENABLEDEMOSEED=false`

A production env template is included at `.env.production.example`, and a strict Compose overlay is included at `docker-compose.prod.yml`.

Example production-style startup with the TLS proxy:

```bash
cp .env.production.example .env.production
# edit .env.production and replace every placeholder secret/value

docker compose --env-file .env.production \
  -f docker-compose.yml \
  -f docker-compose.prod.yml \
  -f docker-compose.tls.yml \
  --profile tls up -d --build
```

See `docs/STEP4_PRODUCTION_CONFIG_HARDENING.md` for the full checklist.


## Step 5 production upgrade - versioned database migrations

The project now includes a versioned PostgreSQL migration runner. Schema changes live in ordered SQL files under `backend/Database/Migrations`, are recorded in `__BakerySchemaMigrations` with SHA-256 checksums, and are protected by a PostgreSQL advisory lock.

Development can still apply migrations on API startup. Production should run the dedicated migrator (`--migrate-only` or `DatabaseMigrations__Mode=ApplyAndExit`) before starting API replicas, with `DatabaseMigrations__RunOnStartup=false`. See `docs/STEP5_VERSIONED_DATABASE_MIGRATIONS.md`.

## Database operations evidence

Step 5 now includes operational database evidence tooling:

- `scripts/db/backup_production.sh` creates a checksummed PostgreSQL backup and manifest.
- `scripts/db/restore_rehearsal.sh` restores a backup into an isolated rehearsal database.
- `scripts/db/dry_run_migrations_against_clone.sh` restores a production backup clone and runs pending migrations against it.
- `scripts/db/rollback_migration.sh` executes only DBA-approved rollback SQL and records evidence.
- `docker-compose.db-dryrun.yml` provides the isolated clone database/Redis/migrator stack.

See:

- `docs/DB_BACKUP_RESTORE_REHEARSAL_RUNBOOK.md`
- `docs/MIGRATION_DRY_RUN_PRODUCTION_CLONE.md`
- `docs/BLUE_GREEN_DATABASE_DEPLOYMENT.md`
- `docs/DBA_ROLLBACK_PROCEDURE.md`
- `docs/DBA_ROLLBACK_APPROVAL_TEMPLATE.md`


## Step 6 CI/CD and release evidence

This package adds GitHub Actions workflows and CI scripts so build/test/security evidence can be generated from a clean checkout. It also corrects the frontend dependency layout and package lock so the production dependency audit is clean at moderate level.

Added workflows:

- `.github/workflows/ci.yml` - frontend install/audit/typecheck/build, backend restore/build/test/coverage, Compose validation, Docker image build proof, release-evidence artifact.
- `.github/workflows/release-evidence.yml` - manual release evidence and optional deployed smoke checks.
- `.github/dependabot.yml` - weekly dependency update PRs for npm, NuGet, and GitHub Actions.

Added CI scripts:

- `scripts/ci/check_no_production_defaults.sh`
- `scripts/ci/collect_release_evidence.sh`
- `scripts/ci/smoke_check.sh`
- `scripts/ci/verify_ci_gate_results.sh`

See `docs/STEP6_CICD_RELEASE_EVIDENCE.md` and `docs/RELEASE_CHECKLIST_TEMPLATE.md`.

## Step 7 observability and health

The backend now exposes:

- `/health/live` for process liveness
- `/health/ready` for PostgreSQL, Redis, and background-worker readiness
- `/metrics` for Prometheus scraping

Structured JSON request logging, correlation IDs, OpenTelemetry tracing scaffolding, and background-worker heartbeat metrics are included. Optional Prometheus/Grafana support is provided with:

```bash
docker compose -f docker-compose.yml -f docker-compose.observability.yml up -d --build
```

See `docs/STEP7_OBSERVABILITY_HEALTH.md` for the full runbook.


## Step 8 testing foundation

The package now includes a broader automated-test foundation for the highest-risk areas identified in the production reviews:

- AI Advisor recommendation reliability tests.
- AI Advisor advisory-only workflow/audit tests.
- Live deviation detection and cooldown tests.
- AI golden replay fixture manifest.
- Frontend auth/session/CSRF static tests.
- CI test inventory and initial coverage-floor scripts.

Run locally:

```bash
# Frontend static tests
cd frontend
npm run test:ci

# Backend tests, requires .NET 8 SDK
cd ..
dotnet test backend.Tests/Bakery.Api.Tests.csproj --collect:"XPlat Code Coverage"
```

See `docs/STEP8_TESTING_FOUNDATION.md` for current scope and remaining production test gaps.

## Step 9 architecture hardening

Step 9 adds production API/worker process separation, Redis-backed distributed worker leases, `/v1` API prefix support, first-class `Run.LineId`, ShiftCalendar-based live shift resolution, and tighter AI request caps.

See `docs/STEP9_ARCHITECTURE_HARDENING.md`.

## Step 10 enterprise readiness package

The package now includes enterprise-sale readiness artifacts:

- database-backed AI Advisor governance sign-offs (`AIGovernanceSignoffs`)
- audit hash-chain integrity fields and `/audit/integrity`
- LLM recommendation system prompt and strict JSON schema under `backend/Prompts/`
- English/Romanian i18n foundation under `frontend/src/locales/`
- GDPR/DPIA template, food-safety validation package, audit tamper-evidence design, enterprise user manual, and support/SLA template

Production approval must be recorded by named customer/project approvers through the governance sign-off API. Configuration sign-off flags remain emergency override evidence only.

## Client demo environment

This package includes a separate client-demo stack for presentations and realistic testing without touching production data.

```bash
./scripts/demo/demo_up.sh
./scripts/demo/start_demo_simulator.sh
```

Open `https://localhost:6443`.

The demo uses separate Docker volumes, ports, cookies, database, Redis, and environment settings. See `DEMO_README.md` and `docs/CLIENT_DEMO_ENVIRONMENT.md`.

### Frontend Docker build note

The demo frontend image is a proper multi-stage build again. The previous generated lock file used private registry tarball URLs and was removed from the demo package. See `docs/DEMO_FRONTEND_DOCKER_BUILD_FIX.md` for the root-cause fix and optional public lock-file generation.
