import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'

const liveSource = readFileSync(new URL('./live.tsx', import.meta.url), 'utf8')
const runtimeSource = readFileSync(new URL('./liveRuntime.ts', import.meta.url), 'utf8')
const backendLiveSource = readFileSync(new URL('../../../backend/Controllers/LiveController.cs', import.meta.url), 'utf8')

test('live page keeps legacy polling cadences explicit for Phase 1 auditability', () => {
  assert.match(runtimeSource, /LEGACY_LIVE_POLLING_INTERVALS_MS/)
  assert.match(runtimeSource, /currentRun:\s*3_000/)
  assert.match(runtimeSource, /telemetry:\s*3_000/)
  assert.match(runtimeSource, /points:\s*60_000/)
  assert.match(runtimeSource, /p3VolumeTrend:\s*15_000/)
  assert.match(liveSource, /LEGACY_LIVE_POLLING_INTERVALS_MS\.currentRun/)
  assert.match(liveSource, /LEGACY_LIVE_POLLING_INTERVALS_MS\.points/)
  assert.match(liveSource, /LEGACY_LIVE_POLLING_INTERVALS_MS\.telemetry/)
  assert.match(liveSource, /LEGACY_LIVE_POLLING_INTERVALS_MS\.p3VolumeTrend/)
})

test('live page surfaces SignalR degradation and falls back to legacy REST polling', () => {
  assert.match(liveSource, /streamStatus/)
  assert.match(liveSource, /Live realtime degraded/)
  assert.match(liveSource, /legacy REST polling remains active/)
  assert.match(liveSource, /buildLiveSignalRConnection/)
  assert.match(liveSource, /conn\.on\('liveEvent'/)
  assert.match(liveSource, /console\.warn\('SignalR live hub unavailable; legacy REST polling remains active\.'/)
})

test('backend live streams log connection lifecycle and emit bounded error events', () => {
  assert.match(backendLiveSource, /ILogger<LiveController>/)
  assert.match(backendLiveSource, /Live realtime SSE stream connected/)
  assert.match(backendLiveSource, /Live realtime SSE stream failed/)
  assert.match(backendLiveSource, /Legacy live SSE stream connected/)
  assert.match(backendLiveSource, /WriteSse\("error"/)
})
