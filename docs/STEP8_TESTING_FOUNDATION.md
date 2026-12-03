# Step 8 - Testing Foundation

Date: 2026-05-14  
Package: `bakery_ai_advisor_step8_testing_foundation.zip`

## Objective

Build the first serious test foundation around the areas that can most directly create enterprise production risk:

1. AI Advisor recommendation reliability.
2. Advisory-only workflow and audit behavior.
3. Deviation detection thresholds and duplicate cooldown behavior.
4. Frontend auth/session/CSRF safety regressions.
5. Release evidence that proves the tests exist and run in CI.

This step does not claim full production coverage. It creates the base that future steps can expand toward the review target of 70%+ AI service line coverage.

## Backend tests added

### `AIRecommendationServiceTests.cs`

Covers:

- Skipping recommendation generation when no root-cause candidate exists.
- Falling back to `InspectOnly` / `NeedsMoreEvidence` when evidence is weak.
- Requiring human review for medium-risk line-speed guidance.
- Blocking unconfirmed material-lot advice until traceability evidence exists.
- Verifying generated action text remains advisory-only and does not include PLC write instructions.

### `AIRecommendationWorkflowServiceTests.cs`

Covers:

- Blocking approval for `NeedsMoreEvidence` recommendations.
- Writing blocked workflow audit rows.
- Requiring a result note before implementation can be recorded.
- Recording implementation only as external/manual human action.
- Verifying audit rows have `AdvisoryOnly=true` and `MachineControlAllowed=false`.

### `AILiveDeviationMonitorServiceTests.cs`

Covers:

- Creating a deviation when a live metric exceeds the historical benchmark band.
- Persisting deviation evidence with detection-threshold metadata.
- Suppressing duplicate open deviations within cooldown.

### `AIAdvisorGoldenReplayTests.cs`

Adds a golden-case fixture at:

```text
backend.Tests/TestData/ai_advisor_golden_cases.json
```

The fixture currently defines expected safety/reliability outcomes for:

- weak defect evidence
- medium-risk line-speed review
- unconfirmed material-lot signal

Future work should convert these into full simulator replay tests that execute complete production runs from event ingestion to recommendation feedback.

### `TestDbFactory.cs`

Adds a shared in-memory EF Core test helper.

## Frontend tests added

Node built-in test runner files:

- `frontend/src/components/api.test.mjs`
- `frontend/src/pages/sessions.test.mjs`

These static tests check that:

- auth/refresh tokens are not stored in `localStorage`
- API calls include cookie credentials
- unsafe requests attach the CSRF header
- the sessions page keeps MFA and session-revoke endpoints wired

Run:

```bash
cd frontend
npm run test:ci
```

## CI changes

Updated `.github/workflows/ci.yml`:

- frontend job now runs `npm run test:ci`
- backend job now enforces an initial Cobertura line coverage floor through `scripts/ci/enforce_coverage_floor.py`
- compose/config validation job now runs `scripts/ci/check_test_inventory.sh`

Added scripts:

- `scripts/ci/check_test_inventory.sh`
- `scripts/ci/enforce_coverage_floor.py`

Updated release evidence collection to include:

- test inventory summary
- AI golden replay fixture
- coverage-floor checklist language

## Current acceptance criteria

Step 8 is considered complete when:

- frontend static tests pass
- backend test files are present and included in the test project
- CI runs frontend tests
- CI runs backend tests with coverage collection
- CI checks test inventory
- release evidence includes the test inventory and golden-case manifest

## Validation performed in this environment

Validated here:

- frontend Node tests pass
- JSON files parse successfully
- YAML workflow files parse successfully
- shell scripts pass `bash -n`
- frontend `npm run typecheck` and build are expected to work without changes to production source behavior

Not validated here:

- `dotnet build`
- `dotnet test`

Reason: this environment does not include the .NET SDK.

## Remaining production test gaps

Still required before enterprise sale:

- real PostgreSQL/Redis integration tests
- API contract tests through a running backend
- migration idempotency tests against PostgreSQL, not only file-level tests
- frontend component tests with Vitest/Testing Library
- Playwright E2E tests for login, live cockpit, AI Advisor, reports, and session security
- simulator-driven golden replay from raw production events to recommendation outcomes
- load/performance tests with k6/NBomber
- accessibility audit automation with axe-core
- coverage target raised toward at least 70% on AI service classes

## Notes

The initial coverage floor in CI is intentionally low. This prevents the new gate from pretending the project already meets production-grade coverage. Raise the `MIN_LINE_COVERAGE` value in `.github/workflows/ci.yml` as more tests are added.
