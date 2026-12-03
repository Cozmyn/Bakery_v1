import assert from 'node:assert/strict'
import test from 'node:test'

function liveRealtimeLastEventStorageKey(lineId){
  const normalized = lineId && lineId.trim() ? lineId.trim() : 'default'
  return `bakery.live.lastEventId.${normalized}`
}

function snapshotToCurrentRun(snapshot){
  if(!snapshot.running) return { running: false }
  if(!snapshot.run || !snapshot.run.runId) return null
  return { running: true, run: snapshot.run }
}

function snapshotToPoint(snapshot, point){
  const fromMap = snapshot.points?.[point]
  if(!fromMap) return null
  return {
    running: Boolean(fromMap.running),
    runId: fromMap.runId,
    point: fromMap.point || point,
    pieces: Array.isArray(fromMap.pieces) ? fromMap.pieces : []
  }
}

function trimRealtimeSnapshot(snapshot){
  const next = { ...snapshot }
  next.defects = Array.isArray(next.defects) ? next.defects.slice(0, 16) : []
  next.prompts = Array.isArray(next.prompts) ? next.prompts.slice(0, 20) : []
  next.alerts = Array.isArray(next.alerts) ? next.alerts.slice(0, 20) : []
  return next
}

test('last event storage key defaults to line default', () => {
  assert.equal(liveRealtimeLastEventStorageKey(), 'bakery.live.lastEventId.default')
  assert.equal(liveRealtimeLastEventStorageKey('   '), 'bakery.live.lastEventId.default')
  assert.equal(liveRealtimeLastEventStorageKey('LINE-1'), 'bakery.live.lastEventId.LINE-1')
})

test('snapshotToCurrentRun returns null until run details are available', () => {
  assert.deepEqual(snapshotToCurrentRun({ running: false }), { running: false })
  assert.equal(snapshotToCurrentRun({ running: true }), null)
  assert.deepEqual(snapshotToCurrentRun({ running: true, run: { runId: 'r1', batches: [] } }), { running: true, run: { runId: 'r1', batches: [] } })
})

test('snapshotToPoint normalizes point payloads', () => {
  const point = snapshotToPoint({ points: { P1: { running: true, runId: 'r1', point: 'P1', pieces: [{ id: 1 }] } } }, 'P1')
  assert.equal(point.running, true)
  assert.equal(point.point, 'P1')
  assert.equal(point.pieces.length, 1)
  assert.equal(snapshotToPoint({ points: {} }, 'P2'), null)
})

test('trimRealtimeSnapshot caps high churn arrays', () => {
  const snap = trimRealtimeSnapshot({ defects: Array.from({ length: 30 }), prompts: Array.from({ length: 25 }), alerts: Array.from({ length: 24 }) })
  assert.equal(snap.defects.length, 16)
  assert.equal(snap.prompts.length, 20)
  assert.equal(snap.alerts.length, 20)
})
