import { test } from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'

const page = fs.readFileSync(new URL('./acquisition.tsx', import.meta.url), 'utf8')
const api = fs.readFileSync(new URL('../components/api.ts', import.meta.url), 'utf8')

test('market phase 2 exposes empty-belt baseline capture in admin 3D calibration UI', () => {
  assert.match(api, /captureCalibration3DBeltBaseline/)
  assert.match(page, /Capture empty belt baseline/)
  assert.match(page, /height-above-belt/)
})

test('market phase 2 displays calibrated segmentation evidence and rejected blobs', () => {
  assert.match(api, /Calibration3DRejectedBlob/)
  assert.match(api, /Calibration3DBeltBaseline/)
  assert.match(page, /Rejected blobs/)
  assert.match(page, /Segmentation confidence/)
  assert.match(page, /Empty confidence/)
})
