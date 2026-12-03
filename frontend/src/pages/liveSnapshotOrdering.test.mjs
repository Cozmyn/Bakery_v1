import test from 'node:test'
import assert from 'node:assert/strict'
import { isNewerLiveSnapshot } from './liveRealtime.ts'

const snap = (generatedAtUtc, lastEventId) => ({ running: true, generatedAtUtc, lastEventId })
test('late replay cannot replace a newer live snapshot', () => {
  const latest = snap('2026-12-03T19:50:01Z', '1001-0')
  assert.equal(isNewerLiveSnapshot(snap('2026-12-03T19:50:00Z', '1000-0'), latest), false)
  assert.equal(isNewerLiveSnapshot(latest, latest), false)
  assert.equal(isNewerLiveSnapshot(snap('2026-12-03T19:50:02Z', '1002-0'), latest), true)
})
test('Redis IDs resolve equal snapshot timestamps', () => {
  const latest = snap('2026-12-03T19:50:01Z', '1001-2')
  assert.equal(isNewerLiveSnapshot(snap(latest.generatedAtUtc, '1001-1'), latest), false)
  assert.equal(isNewerLiveSnapshot(snap(latest.generatedAtUtc, '1001-3'), latest), true)
})
