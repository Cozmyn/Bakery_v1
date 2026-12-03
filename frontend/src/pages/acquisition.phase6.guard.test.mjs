import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { test } from 'node:test'

const page = readFileSync(new URL('./acquisition.tsx', import.meta.url), 'utf8')
const api = readFileSync(new URL('../components/api.ts', import.meta.url), 'utf8')

// Phase 6 must surface pilot readiness as evidence, not as a fake hardware completion claim.
test('phase 6 acquisition page surfaces pilot readiness gates from backend evidence', () => {
  assert.match(api, /IndustrialAcquisitionPilotReadinessDto/)
  assert.match(api, /getIndustrialPilotReadiness/)
  assert.match(api, /\/acquisition\/pilot-readiness/)
  assert.match(page, /PilotReadinessPanel/)
  assert.match(page, /READY_FOR_INDUSTRIAL_PILOT/)
  assert.match(page, /Simulator allowed in production/)
  assert.match(page, /SAT evidence/)
  assert.match(page, /This panel never substitutes simulator evidence for real hardware/)
})
