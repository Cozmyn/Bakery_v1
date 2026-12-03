import assert from 'node:assert/strict'
import { accessSync, constants, readFileSync } from 'node:fs'
import { test } from 'node:test'

const operationsRunbook = readFileSync(new URL('../../../docs/PRODUCTION_OPERATIONS_RUNBOOK.md', import.meta.url), 'utf8')
const incidentRunbook = readFileSync(new URL('../../../docs/INCIDENT_RESPONSE_RUNBOOK.md', import.meta.url), 'utf8')
const performancePlan = readFileSync(new URL('../../../docs/PERFORMANCE_AND_LOAD_TEST_PLAN.md', import.meta.url), 'utf8')
const securityChecklist = readFileSync(new URL('../../../docs/SECURITY_REVIEW_CHECKLIST.md', import.meta.url), 'utf8')
const deliveryDoc = readFileSync(new URL('../../../docs/PHASE6_PRODUCTION_READINESS_DELIVERY.md', import.meta.url), 'utf8')
const preflightScript = readFileSync(new URL('../../../scripts/ops/production_preflight.sh', import.meta.url), 'utf8')
const diagnosticsScript = readFileSync(new URL('../../../scripts/ops/collect_diagnostics.sh', import.meta.url), 'utf8')
const realtimeProbe = readFileSync(new URL('../../../scripts/ops/live_realtime_probe.py', import.meta.url), 'utf8')
const ciGuard = readFileSync(new URL('../../../scripts/ci/check_phase6_production_readiness.sh', import.meta.url), 'utf8')
const ciWorkflow = readFileSync(new URL('../../../.github/workflows/ci.yml', import.meta.url), 'utf8')
const startHere = readFileSync(new URL('../../../docs/START_HERE.md', import.meta.url), 'utf8')
const observabilityGuide = readFileSync(new URL('../../../docs/RUNTIME_OBSERVABILITY_GUIDE.md', import.meta.url), 'utf8')

function assertExecutable(relativePath) {
  accessSync(new URL(`../../../${relativePath}`, import.meta.url), constants.X_OK)
}

test('phase 6 adds operator-facing production readiness documentation', () => {
  assert.match(operationsRunbook, /Production operations runbook/)
  assert.match(operationsRunbook, /TimescaleDB/)
  assert.match(operationsRunbook, /Live page/)
  assert.match(operationsRunbook, /production_preflight\.sh/)

  assert.match(incidentRunbook, /Incident response runbook/)
  assert.match(incidentRunbook, /Sev 1/)
  assert.match(incidentRunbook, /Database migration incident/)

  assert.match(performancePlan, /snapshot \+ replay/)
  assert.match(performancePlan, /persisted rollups/)
  assert.match(performancePlan, /TimescaleDB/)

  assert.match(securityChecklist, /Jwt__Secret/)
  assert.match(securityChecklist, /CSRF/)
  assert.match(securityChecklist, /advisory-only/)
})

test('phase 6 adds executable operational scripts for preflight, diagnostics, and live realtime probing', () => {
  assertExecutable('scripts/ops/production_preflight.sh')
  assertExecutable('scripts/ops/collect_diagnostics.sh')
  assertExecutable('scripts/ops/live_realtime_probe.py')

  assert.match(preflightScript, /JWT_SECRET/)
  assert.match(preflightScript, /docker compose/)
  assert.match(preflightScript, /\/health\/ready/)

  assert.match(diagnosticsScript, /timescaledb_information\.hypertables/)
  assert.match(diagnosticsScript, /redis-cli/)
  assert.match(diagnosticsScript, /logs --no-color/)

  assert.match(realtimeProbe, /live\/realtime\/snapshot/)
  assert.match(realtimeProbe, /live\/realtime\/replay/)
  assert.match(realtimeProbe, /live\/realtime\/stream/)
})

test('phase 6 CI and navigation protect the readiness package', () => {
  assert.match(ciGuard, /PRODUCTION_OPERATIONS_RUNBOOK/)
  assert.match(ciGuard, /live_realtime_probe\.py/)
  assert.match(ciWorkflow, /check_phase6_production_readiness\.sh/)
  assert.match(startHere, /Production readiness entry points/)
  assert.match(observabilityGuide, /Phase 6 operational scripts/)
  assert.match(deliveryDoc, /Phase 6 - Production readiness/)
})
