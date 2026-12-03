import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { test } from 'node:test'

const page = readFileSync(new URL('./acquisition.tsx', import.meta.url), 'utf8')
const api = readFileSync(new URL('../components/api.ts', import.meta.url), 'utf8')
const css = readFileSync(new URL('../styles/app.css', import.meta.url), 'utf8')

test('phase 7 adds admin-only 3D calibration preview without browser camera access', () => {
  assert.match(page, /Admin 3D calibration preview/)
  assert.match(page, /role !== 'Admin'/)
  assert.match(page, /Calibration3DPanel/)
  assert.match(page, /P1_RULER/)
  assert.match(page, /P2_RULER/)
  assert.match(page, /P3_RULER/)
  assert.doesNotMatch(page, /navigator\.mediaDevices|getUserMedia|GVSP|GenICam|new\s+WebSocket\(['"](?:ws|wss):\/\/192\./)
})

test('phase 7 preview is disabled controllable and non-live full-line refresh', () => {
  assert.match(api, /getCalibration3DPreviewState/)
  assert.match(api, /getCalibration3DPreviewSnapshot/)
  assert.match(api, /sendCalibration3DPreviewCommand/)
  for (const required of ['Enable', 'Disable preview', 'Pause current view', 'Resume', 'Take next full line', 'Refresh snapshot']){
    assert.match(page, new RegExp(required))
  }
  assert.match(page, /state\?\.enabled/)
  assert.match(page, /30_000/)
  assert.match(page, /full product-line window complete/)
})

test('phase 7 3D viewer supports zoom turn pitch and axes controls', () => {
  for (const required of ['Zoom out', 'Zoom in', 'Turn left', 'Turn right', 'Pitch down', 'Pitch up', 'Show all axes', 'Hide all axes']){
    assert.match(page, new RegExp(required))
  }
  assert.match(page, /cal3dSvg/)
  assert.match(page, /projectCalibrationPoint/)
  assert.match(page, /pieceCandidates/)
  assert.match(css, /cal3dPanel/)
  assert.match(css, /cal3dAxes/)
  assert.match(css, /cal3dPoints/)
})


test('phase 8 3D calibration preview shows per-piece frame and detail quality metrics', () => {
  for (const required of ['Frames / piece', 'Quality mm', 'Quality score', 'Requested detail', '<=0.5mm']){
    assert.match(page, new RegExp(required.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')))
  }
  for (const required of ['readFrameBufferCount', 'detailQualityMm', 'detailQualityScorePct', 'meetsRequestedDetail']){
    assert.match(api, new RegExp(required))
  }
})
