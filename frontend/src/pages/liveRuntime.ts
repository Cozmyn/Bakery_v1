export const LEGACY_LIVE_POLLING_INTERVALS_MS = {
  currentRun: 3_000,
  telemetry: 3_000,
  points: 60_000,
  p3VolumeTrend: 15_000,
  streamUiThrottle: 300,
} as const

export const LEGACY_LIVE_STREAM_DESCRIPTION = 'Phase 1 legacy live transport uses REST polling plus SSE-over-fetch. Phase 2 replaces this with snapshot plus replayable live events.'
