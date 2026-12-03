# Step 6 - CI/CD and Release Evidence

## Purpose

This step adds a repeatable delivery pipeline so the Bakery AI Advisor can prove build, test, security-audit, Docker, and deployment-readiness evidence from a clean checkout.

This addresses the production-readiness review finding that there was no CI/CD pipeline, no backend build evidence, no automated frontend audit gate, and no structured release artifact trail.

## Files added

- `.github/workflows/ci.yml`
- `.github/workflows/release-evidence.yml`
- `.github/dependabot.yml`
- `scripts/ci/check_no_production_defaults.sh`
- `scripts/ci/collect_release_evidence.sh`
- `scripts/ci/smoke_check.sh`
- `scripts/ci/verify_ci_gate_results.sh`
- `docs/RELEASE_CHECKLIST_TEMPLATE.md`
- `docs/STEP6_CICD_RELEASE_EVIDENCE.md`


## Dependency audit remediation included

During Step 6, the frontend dependency layout was also corrected so build tooling is no longer treated as production runtime dependency. The package lock now audits cleanly at moderate level.

Changes:

- moved Vite, TypeScript, Vite React plugin, PostCSS, esbuild, and type packages into `devDependencies`;
- added/upgraded patched dependency versions in `package-lock.json`;
- `npm audit --omit=dev --audit-level=moderate` now reports zero vulnerabilities in this package.

## CI workflow

The main workflow is `.github/workflows/ci.yml`.

It runs on:

- `push` to `main`, `master`, or `develop`
- pull requests to `main`, `master`, or `develop`
- manual dispatch

### Frontend gate

The frontend job runs:

```bash
npm install --no-fund
npm audit --omit=dev --audit-level=moderate
npm run typecheck
npm run build
```

It uploads the built `frontend/dist` folder as a build artifact.

### Backend gate

The backend job runs with PostgreSQL and Redis services available in CI.

It runs:

```bash
dotnet restore backend/Bakery.Api.csproj
dotnet restore backend.Tests/Bakery.Api.Tests.csproj
dotnet build backend/Bakery.Api.csproj --configuration Release --no-restore
dotnet test backend.Tests/Bakery.Api.Tests.csproj --configuration Release --no-restore --collect:"XPlat Code Coverage"
```

It uploads `.trx` test results and Cobertura coverage artifacts.

### Compose and production-default gate

The config-validation job renders:

```bash
docker compose -f docker-compose.yml config
docker compose -f docker-compose.yml -f docker-compose.prod.yml config
docker compose -f docker-compose.yml -f docker-compose.tls.yml config
docker compose -f docker-compose.db-dryrun.yml config
```

It also runs:

```bash
bash scripts/ci/check_no_production_defaults.sh
```

That static check blocks obvious release mistakes such as reintroducing demo credentials, destructive seed deletion, missing Redis password wiring, or a frontend Docker runtime that is not Nginx.

### Docker build proof

The Docker job builds both production images from the clean checkout:

```bash
docker build -t bakery-ai-advisor-backend:<commit> ./backend
docker build --build-arg VITE_API_BASE_URL=https://bakery.example.invalid \
  --build-arg VITE_ENABLE_ENTERPRISE_SSO=true \
  -t bakery-ai-advisor-frontend:<commit> ./frontend
```

### Release evidence artifact

The final job runs:

```bash
bash scripts/ci/collect_release_evidence.sh
```

It uploads `artifacts/release-evidence`, including:

- release manifest
- release checklist
- source checksums
- dependency file copies
- Git status metadata
- static production-default check output when available

The job fails if mandatory CI gates did not pass.

## Manual release evidence workflow

The manual workflow is `.github/workflows/release-evidence.yml`.

Use it after a staging or production-candidate deployment to attach evidence to a release/change ticket.

Inputs:

- `release_version`
- `backend_url`
- `frontend_url`
- `enforce_smoke`

If smoke URLs are provided, it checks:

- backend: `/auth/csrf`
- frontend: `/healthz`

If `enforce_smoke=true`, missing or failed smoke checks fail the workflow.

## Dependabot

`.github/dependabot.yml` enables weekly update PRs for:

- frontend npm packages
- backend NuGet packages
- backend test NuGet packages
- GitHub Actions

## What this step does not claim

This step does not claim that the existing automated test suite is sufficient for enterprise production. It makes build/test/audit evidence repeatable and visible. The project still needs the later dedicated testing step to expand coverage across AI Advisor services, integration flows, frontend components, and simulator-driven E2E scenarios.

## Operator checklist

Before production promotion, attach the following to the release/change ticket:

1. CI run URL.
2. Uploaded release-evidence artifact.
3. Backend test result artifact.
4. Coverage artifact.
5. Frontend build artifact.
6. Rendered Compose/Kubernetes configuration.
7. Database backup/restore rehearsal evidence.
8. Migration dry-run evidence against production clone.
9. Smoke test evidence.
10. Signed release checklist.
