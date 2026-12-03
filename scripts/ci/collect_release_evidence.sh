#!/usr/bin/env bash
set -euo pipefail

release_version="${RELEASE_VERSION:-manual}"
release_environment="${RELEASE_ENVIRONMENT:-unknown}"
out="artifacts/release-evidence"
mkdir -p "$out"

now_utc="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
commit="$(git rev-parse HEAD 2>/dev/null || echo unknown)"
branch="$(git rev-parse --abbrev-ref HEAD 2>/dev/null || echo unknown)"
if git status --porcelain >/tmp/bakery_git_status.txt 2>/dev/null; then
  status="$(wc -l < /tmp/bakery_git_status.txt | tr -d ' ')"
else
  status="unknown"
fi

cat > "$out/release-manifest.md" <<EOF
# Bakery AI Advisor Release Evidence

| Field | Value |
|---|---|
| Release version | $release_version |
| Environment | $release_environment |
| Created UTC | $now_utc |
| Git commit | $commit |
| Git branch | $branch |
| Dirty files count | $status |
| Backend job | ${BACKEND_JOB_RESULT:-not-applicable} |
| Frontend job | ${FRONTEND_JOB_RESULT:-not-applicable} |
| Compose job | ${COMPOSE_JOB_RESULT:-not-applicable} |
| Docker job | ${DOCKER_JOB_RESULT:-not-applicable} |
| Backend URL | ${BACKEND_URL:-not-provided} |
| Frontend URL | ${FRONTEND_URL:-not-provided} |

## Mandatory evidence expected before production promotion

- Backend restore/build/test result.
- Backend coverage artifact.
- Frontend install/audit/typecheck/test/build result.
- Docker image build proof.
- Rendered Compose config.
- Production default static check result.
- Database migration dry-run evidence against a production clone.
- Backup/restore rehearsal evidence.
- Smoke test result against staging or production-candidate deployment.
- Test inventory and AI golden replay case manifest.
- Signed release checklist.
EOF

cat > "$out/release-checklist.md" <<'EOF'
# Release Checklist

Release version: ____________________
Date UTC: ___________________________
Release manager: ____________________

## Build and test evidence

- [ ] Backend restore completed from clean checkout.
- [ ] Backend build completed in Release configuration.
- [ ] Backend automated tests passed.
- [ ] Backend coverage artifact attached and coverage floor result recorded.
- [ ] AI Advisor golden replay cases passed.
- [ ] Frontend `npm install` completed from public npm registry.
- [ ] Frontend security audit completed.
- [ ] Frontend typecheck passed.
- [ ] Frontend automated/static tests passed.
- [ ] Frontend production build passed.
- [ ] Backend Docker image built from clean checkout.
- [ ] Frontend Docker image built from clean checkout.

## Database evidence

- [ ] Production backup completed before migration.
- [ ] Restore rehearsal completed from the backup.
- [ ] Migration dry-run completed against restored production clone.
- [ ] Rollback/forward-fix procedure reviewed by DBA.
- [ ] DBA approval recorded.

## Security and configuration evidence

- [ ] Production secrets are non-default and stored outside source control.
- [ ] HTTPS/TLS termination configured.
- [ ] Redis password configured.
- [ ] Demo seed disabled.
- [ ] Production startup validation passed.
- [ ] SSO/MFA/session policy confirmed for customer environment.

## Deployment evidence

- [ ] Rendered Compose/Kubernetes configuration archived.
- [ ] Smoke test passed against staging or production candidate.
- [ ] Rollback window and owner confirmed.
- [ ] Monitoring/alerting owner confirmed.
- [ ] `/health/live`, `/health/ready`, and `/metrics` smoke checks passed.
- [ ] Prometheus/Grafana or customer monitoring integration configured.
- [ ] JSON logs are shipped to the approved log platform.
- [ ] Support contact and incident procedure confirmed.

Approver name: ______________________
Approver role: ______________________
Approval timestamp UTC: _____________
Signature/change ticket: ____________
EOF

if [ -f frontend/package-lock.json ]; then
  cp frontend/package-lock.json "$out/frontend-package-lock.json"
fi
if [ -f backend/Bakery.Api.csproj ]; then
  cp backend/Bakery.Api.csproj "$out/backend-Bakery.Api.csproj"
fi
if [ -f backend.Tests/Bakery.Api.Tests.csproj ]; then
  cp backend.Tests/Bakery.Api.Tests.csproj "$out/backend-tests-Bakery.Api.Tests.csproj"
fi
if [ -f backend.Tests/TestData/ai_advisor_golden_cases.json ]; then
  cp backend.Tests/TestData/ai_advisor_golden_cases.json "$out/ai_advisor_golden_cases.json"
fi
{
  echo "# Test inventory"
  echo "Backend test files: $(find backend.Tests -maxdepth 1 -name '*Tests.cs' | wc -l | tr -d ' ')"
  echo "Frontend test files: $(find frontend/src -name '*.test.mjs' | wc -l | tr -d ' ')"
  if [ -f backend.Tests/TestData/ai_advisor_golden_cases.json ]; then
    python3 - <<'PYTEST'
import json
from pathlib import Path
cases = json.loads(Path('backend.Tests/TestData/ai_advisor_golden_cases.json').read_text()).get('cases', [])
print(f"AI golden replay cases: {len(cases)}")
for case in cases:
    print(f"- {case.get('caseId')}: {case.get('expectedReliabilityStatus')} / {case.get('expectedActionType')}")
PYTEST
  fi
} > "$out/test-inventory.md"

{
  echo "# File checksums"
  find backend frontend db scripts docs infra .github -type f \
    ! -path '*/node_modules/*' \
    ! -path '*/dist/*' \
    -print0 | sort -z | xargs -0 sha256sum
} > "$out/source-checksums.sha256"

{
  echo "# Git status"
  git status --short 2>/dev/null || true
  echo
  echo "# Recent commits"
  git log --oneline -n 20 2>/dev/null || true
} > "$out/git-status.txt"

echo "Release evidence written to $out"
