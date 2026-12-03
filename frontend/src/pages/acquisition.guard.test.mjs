import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { test } from 'node:test'

const app = readFileSync(new URL('../app.tsx', import.meta.url), 'utf8')
const page = readFileSync(new URL('./acquisition.tsx', import.meta.url), 'utf8')
const api = readFileSync(new URL('../components/api.ts', import.meta.url), 'utf8')
const live = readFileSync(new URL('./live.tsx', import.meta.url), 'utf8')
const liveSections = readFileSync(new URL('./liveSections.tsx', import.meta.url), 'utf8')
const css = readFileSync(new URL('../styles/app.css', import.meta.url), 'utf8')

test('phase 4 adds a routed /acquisition operator page', () => {
  assert.match(app, /path:'\/acquisition'/)
  assert.match(app, /AcquisitionPage/)
  assert.match(app, /nav\.acquisition/)
})

test('phase 4 frontend uses typed backend acquisition APIs, not direct camera access', () => {
  assert.match(api, /getIndustrialDevices/)
  assert.match(api, /getIndustrialDeviceHealth/)
  assert.match(api, /getIndustrialEncoders/)
  assert.match(api, /getPieceAcquisitionMetrics/)
  assert.doesNotMatch(page + live + liveSections, /navigator\.mediaDevices|GVSP|WebRTC|getUserMedia|new\s+WebSocket\(['"](?:ws|wss):\/\/192\./)
})

test('phase 4 device cards surface required industrial telemetry fields', () => {
  for (const required of [
    'P1_RULER', 'P2_RULER', 'P3_RULER', 'VIS_INSPECTOR',
    'healthState', 'ipAddress', 'macAddress', 'serialNumber', 'protocol',
    'linkSpeedMbps', 'profileRateHz', 'frameRateHz', 'lastPositionMm',
    'droppedFrameCount', 'missedTriggerCount', 'lastPieceFidelityPct', 'configHash'
  ]){
    assert.match(page, new RegExp(required))
  }
})

test('phase 4 implements alarms for required acquisition quality flags', () => {
  for (const flag of ['LOW_PROFILE_FIDELITY', 'MISSED_TRIGGERS', 'CAMERA_DISCONNECTED', 'VIS_RESULT_MISSING', 'EDGE_BACKLOG_HIGH']){
    assert.match(page, new RegExp(flag))
  }
})

test('phase 4 implements live hardware source indicators and per-piece fidelity drawer', () => {
  assert.match(liveSections, /AcquisitionSourceStrip/)
  assert.match(live, /getIndustrialDevices/)
  assert.match(liveSections, /CameraId/)
  assert.match(liveSections, /EncoderId/)
  assert.match(liveSections, /readProfileCount/)
  assert.match(liveSections, /expectedProfileCount/)
  assert.match(page, /Piece detail drawer/)
  assert.match(page, /validProfileCount/)
  assert.match(page, /invalidProfileCount/)
  assert.match(page, /missingProfileCount/)
  assert.match(page, /effectiveYStepMm/)
})

test('phase 4 includes operator dashboard styles', () => {
  assert.match(css, /acqDeviceGrid/)
  assert.match(css, /acqLiveStrip/)
  assert.match(css, /pieceDetailDrawer/)
})
