import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { test } from 'node:test'

const contracts = readFileSync(new URL('../../../backend/Services/Acquisition/AcquisitionContracts.cs', import.meta.url), 'utf8')
const simulatorAdapter = readFileSync(new URL('../../../backend/Services/Acquisition/SimulatorAcquisitionSource.cs', import.meta.url), 'utf8')
const futureDescriptors = readFileSync(new URL('../../../backend/Services/Acquisition/FutureIndustrialAcquisitionDescriptors.cs', import.meta.url), 'utf8')
const controller = readFileSync(new URL('../../../backend/Controllers/AcquisitionController.cs', import.meta.url), 'utf8')
const program = readFileSync(new URL('../../../backend/Program.cs', import.meta.url), 'utf8')
const healthChecks = readFileSync(new URL('../../../backend/Services/HealthChecks.cs', import.meta.url), 'utf8')
const simulatorManager = readFileSync(new URL('../../../backend/Services/SimulatorManager.cs', import.meta.url), 'utf8')
const deliveryDoc = readFileSync(new URL('../../../docs/PHASE5_INDUSTRIAL_ACQUISITION_ABSTRACTION_DELIVERY.md', import.meta.url), 'utf8')

test('phase 5 defines an acquisition source contract with health, sequence and buffering fields', () => {
  assert.match(contracts, /public interface IAcquisitionSource/)
  assert.match(contracts, /AcquisitionSourceHealth/)
  assert.match(contracts, /LastSequence/)
  assert.match(contracts, /DroppedFrameCount/)
  assert.match(contracts, /BufferedItemCount/)
  assert.match(contracts, /BufferCapacity/)
})

test('phase 5 registers only the simulator as an implemented acquisition source', () => {
  assert.match(simulatorAdapter, /class SimulatorAcquisitionSource : IAcquisitionSource/)
  assert.match(program, /AddSingleton<IAcquisitionSource, SimulatorAcquisitionSource>/)
  assert.match(program, /AddSingleton<AcquisitionSourceCatalog>/)
  assert.match(simulatorAdapter, /IsImplemented:\s*true/)
})

test('phase 5 documents future industrial adapters without claiming implementation', () => {
  assert.match(futureDescriptors, /sick-ruler3120/)
  assert.match(futureDescriptors, /generic-genicam/)
  assert.match(futureDescriptors, /IsImplemented:\s*false/)
  assert.match(futureDescriptors, /Requires real SICK\/GenICam SDK/)
  assert.match(deliveryDoc, /No real SICK Ruler3120 SDK integration is implemented/)
  assert.match(deliveryDoc, /No GenICam SDK integration is implemented/)
})

test('phase 5 exposes authenticated acquisition source and health endpoints', () => {
  assert.match(controller, /\[Route\("acquisition"\)\]/)
  assert.match(controller, /\[Authorize\]/)
  assert.match(controller, /HttpGet\("sources"\)/)
  assert.match(controller, /HttpGet\("health"\)/)
  assert.match(controller, /HttpGet\("sources\/\{sourceId\}\/health"\)/)
})

test('phase 5 readiness includes acquisition source health without requiring simulator to run by default', () => {
  assert.match(healthChecks, /AcquisitionReadinessHealthCheck/)
  assert.match(program, /AddCheck<AcquisitionReadinessHealthCheck>\("acquisition"/)
  assert.match(contracts, /RequireRunningForReadiness.*false/)
})

test('phase 5 simulator manager exposes acquisition metadata but keeps the existing simulator path', () => {
  assert.match(simulatorManager, /GetAcquisitionHealth/)
  assert.match(simulatorManager, /_lastSequence/)
  assert.match(simulatorManager, /_pendingMeasurementCount/)
  assert.match(simulatorManager, /_pendingVisualCount/)
  assert.match(simulatorManager, /RecordAcquisitionEvent/)
})
