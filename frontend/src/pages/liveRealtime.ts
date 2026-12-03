import type { CurrentRunResp, PointResp, StreamSnapshot, TelemetrySnapshot } from './live.types'

export type LiveRealtimeSnapshot = StreamSnapshot & {
  lineId?: string | null
  generatedAtUtc?: string
  lastOperationalEventUtc?: string | null
  lastEventId?: string | null
  replayAvailable?: boolean
  source?: string
  run?: Extract<CurrentRunResp, { running: true }>['run'] | null
  points?: Record<string, PointResp | undefined>
  telemetrySnapshot?: TelemetrySnapshot | null
}

const STORAGE_PREFIX = 'bakery.live.lastEventId'

export function liveRealtimeLastEventStorageKey(lineId?: string | null){
  const normalized = lineId && lineId.trim() ? lineId.trim() : 'default'
  return `${STORAGE_PREFIX}.${normalized}`
}

export function snapshotToCurrentRun(snapshot: LiveRealtimeSnapshot): CurrentRunResp | null{
  if(!snapshot.running) return { running: false }
  if(!snapshot.run || !snapshot.run.runId) return null
  return { running: true, run: snapshot.run }
}

export function snapshotToTelemetry(snapshot: LiveRealtimeSnapshot): TelemetrySnapshot | null{
  const telemetry = snapshot.telemetrySnapshot
  if(!telemetry) return null
  return telemetry
}

export function snapshotToPoint(snapshot: LiveRealtimeSnapshot, point: 'P1'|'P2'|'P3'): PointResp | null{
  const fromMap = snapshot.points?.[point]
  if(!fromMap) return null
  return {
    running: Boolean(fromMap.running),
    runId: fromMap.runId,
    point: fromMap.point || point,
    pieces: Array.isArray(fromMap.pieces) ? fromMap.pieces : []
  }
}

export function trimRealtimeSnapshot(snapshot: LiveRealtimeSnapshot): LiveRealtimeSnapshot{
  const next = { ...snapshot }
  next.defects = Array.isArray(next.defects) ? next.defects.slice(0, 16) : []
  next.prompts = Array.isArray(next.prompts) ? next.prompts.slice(0, 20) : []
  next.alerts = Array.isArray(next.alerts) ? next.alerts.slice(0, 20) : []
  return next
}
