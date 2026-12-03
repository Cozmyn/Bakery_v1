import { test } from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import path from 'node:path'

test('market phase 3 frontend exposes market readiness API and panel', () => {
  const api = fs.readFileSync(path.resolve('src/components/api.ts'), 'utf8')
  const page = fs.readFileSync(path.resolve('src/pages/acquisition.tsx'), 'utf8')
  assert.match(api, /getIndustrialMarketReadiness/)
  assert.match(api, /IndustrialAcquisitionMarketReadinessDto/)
  assert.match(page, /MarketReadinessPanel/)
  assert.match(page, /MARKET_DEPLOYABLE/)
})

test('market phase 3 acquisition localization keys exist in English and Romanian', () => {
  const en = JSON.parse(fs.readFileSync(path.resolve('src/locales/en.json'), 'utf8'))
  const ro = JSON.parse(fs.readFileSync(path.resolve('src/locales/ro.json'), 'utf8'))
  const keys = ['acq.title','acq.subtitle','acq.calibration3d.adminTitle','acq.captureEmptyBeltBaseline','acq.evidenceBoundDashboard']
  for (const key of keys) {
    assert.ok(en[key], `missing en ${key}`)
    assert.ok(ro[key], `missing ro ${key}`)
  }
})
