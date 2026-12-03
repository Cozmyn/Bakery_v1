export type Product = { id: string, code: string, name: string, publishedAtUtc?: string | null }

export type CurrentRunResp =
  | { running: false }
  | { running: true, run: { runId: string, startUtc: string, status: string, productionEndUtc?: string | null, greyZoneStartUtc?: string | null, greyZoneEndUtc?: string | null, product: { productId: string, code: string, name: string }, batches: any[] } }

export type PointResp = { running: boolean, runId?: string, point: string, pieces: any[] }

export type StreamSnapshot = {
  running: boolean
  runId?: string
  status?: string
  productionEndUtc?: string | null
  vis?: { total: number, defects: number, good: number, defectRate: number }
  defects: any[]
  prompts: any[]
  alerts?: any[]
}


export type ProcessTelemetry = {
  id?: string
  tsUtc?: string
  prooferTemperatureC?: number | null
  prooferTimeMinutes?: number | null
  lineSpeedMps?: number | null
  productsPerHour?: number | null
  ovenZone1TemperatureC?: number | null
  ovenZone2TemperatureC?: number | null
  ovenZone3TemperatureC?: number | null
  ovenZone4TemperatureC?: number | null
  coolerTemperatureC?: number | null
  freezerTemperatureC?: number | null
  ambientTemperatureC?: number | null
  ambientHumidityPct?: number | null
  sourceDeviceId?: string | null
}

export type PackagingSnapshot = {
  lastLoad?: { id?: string, tsUtc?: string, productsInBox?: number, targetProductsInBox?: number, sourceDeviceId?: string | null } | null
  avgProductsLast20?: number | null
  loadSampleCount?: number
  avgWeightLast20G?: number | null
  weightSampleCount?: number
}

export type TelemetrySnapshot =
  | { running: false }
  | { running: true, runId: string, product: { productId: string, code: string, name: string }, telemetry?: ProcessTelemetry | null, packaging?: PackagingSnapshot }

export type Reason = { code: string, label: string, category: string, isOneTap: boolean }

export function fmtLocal(utc?: string | null){
  if(!utc) return '—'
  return new Date(utc).toLocaleString()
}

export function toUtcISOString(d: Date){
  return d.toISOString()
}

export function clamp(n:number, a:number, b:number){ return Math.max(a, Math.min(b, n)) }

export function elapsedSince(utc?: string | null){
  if(!utc) return '—'
  const ms = Math.max(0, Date.now() - new Date(utc).getTime())
  const h = Math.floor(ms / 3_600_000)
  const m = Math.floor((ms % 3_600_000) / 60_000)
  return h > 0 ? `${h}h ${m}m` : `${m}m`
}

export function promptLabel(type?: string){
  if(type === 'DOWNTIME_REQUIRED') return 'Downtime reason required'
  if(type === 'BELT_EMPTY_REQUIRED') return 'Belt empty reason required'
  if(type === 'CHANGEOVER_QUESTION') return 'Changeover confirmation required'
  return 'Operator action required'
}

export function alertTone(severity?: string): 'bad'|'warn'|'info' {
  if(severity === 'Critical') return 'bad'
  if(severity === 'Warning') return 'warn'
  return 'info'
}

export function proofTone(minutes?: number | null): 'warn'|'good'|'neutral' {
  if(minutes == null) return 'neutral'
  if(minutes < 40 || minutes > 70) return 'warn'
  return 'good'
}
