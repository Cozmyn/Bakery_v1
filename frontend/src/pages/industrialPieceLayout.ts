// Display-only measurements and geometry; no production calculation or control.
import type { PointResp } from './live.types'
export type PointName = 'P1'|'P2'|'P3'
export type IndustrialPiece = {
  pieceUid?: string | null
  rowIndex?: number | null
  posInRow?: number | null
  pieceSeqIndex?: number | null
  widthMm?: number | null
  lengthMm?: number | null
  heightMm?: number | null
  volumeMm3?: number | null
  estimatedWeightG?: number | null
  weightConfidence?: string | number | null
  doughTemperatureC?: number | null
  cohortId?: string | null
  tsUtc?: string | null
}

export function finiteMeasurement(value: unknown): number | null {
  if(typeof value !== 'number' && typeof value !== 'string') return null
  if(typeof value === 'string' && !value.trim()) return null
  const n = Number(value)
  return Number.isFinite(n) ? n : null
}
export function measurementText(value: unknown, digits = 1): string {
  const n = finiteMeasurement(value)
  return n === null ? '—' : n.toFixed(digits)
}
export function snapshotStats(items: IndustrialPiece[], key: 'widthMm'|'lengthMm'|'heightMm'|'volumeMm3'|'estimatedWeightG', divisor = 1) {
  const values = items.map(item => finiteMeasurement(item[key])).filter((n): n is number => n !== null).map(n => n / divisor)
  if(!values.length) return null
  return { min: Math.min(...values), mean: values.reduce((a,b) => a+b, 0) / values.length, max: Math.max(...values), count: values.length }
}
export function measuredDimensions(piece: IndustrialPiece) {
  const w = finiteMeasurement(piece.widthMm), l = finiteMeasurement(piece.lengthMm)
  return w !== null && l !== null && w > 0 && l > 0 ? { widthMm:w, lengthMm:l } : null
}
// One common isotropic scale across P1/P2/P3, not a separate stretch per point.
// The horizontal illustration uses length on X and width on Y.
export function measurementScale(items: IndustrialPiece[]): number {
  const dims = items.map(measuredDimensions).filter((d): d is NonNullable<ReturnType<typeof measuredDimensions>> => d !== null)
  return dims.length ? Math.min(128 / Math.max(...dims.map(d=>d.lengthMm)), 56 / Math.max(...dims.map(d=>d.widthMm))) : 1
}
export function measuredFootprint(piece: IndustrialPiece, scale: number) {
  const dims = measuredDimensions(piece)
  if(!dims || !Number.isFinite(scale) || scale <= 0) return null
  return { length:dims.lengthMm*scale, width:dims.widthMm*scale }
}
export function pieceLabel(piece: IndustrialPiece, mode:'row'|'flow', index:number) {
  return mode==='row' ? (piece.posInRow == null ? 'Position —' : 'L→R #' + piece.posInRow) : 'Sample ' + (index + 1)
}
export function activePointPieces(point: PointResp | null, runId: string | null): IndustrialPiece[] {
  return runId && point?.running && point.runId===runId && Array.isArray(point.pieces) ? point.pieces : []
}
export function latestPieceTime(items: IndustrialPiece[]): number | null {
  const times = items.map(x=>Date.parse(x.tsUtc ?? '')).filter(Number.isFinite)
  return times.length ? Math.max(...times) : null
}
export function pointNeedsRead(point: PointResp | null, runId: string, connected: boolean, now: number): boolean {
  const pieces = activePointPieces(point,runId)
  const ts = latestPieceTime(pieces)
  return !connected || !pieces.length || ts===null || now-ts>120000
}
// A delayed REST read or sparse realtime point must not replace newer samples.
// Retain same-run last known data; activePointPieces excludes all earlier runs.
export function reconcilePoint(previous: PointResp | null, incoming: PointResp): PointResp {
  if(!previous || previous.runId!==incoming.runId || !previous.pieces?.length) return incoming
  const next = Array.isArray(incoming.pieces) ? incoming.pieces : []
  if(!next.length) return previous
  const oldTime = latestPieceTime(previous.pieces), newTime = latestPieceTime(next)
  if(oldTime!==null && (newTime===null || newTime<oldTime)) return previous
  // At equal timestamps prefer the complete row/sample set, not a partial replay.
  if(oldTime!==null && newTime===oldTime && next.length<previous.pieces.length) return previous
  return incoming
}

// Balance rows using the actual available content width, not viewport width.
// Every row consumes the full width; no reserved empty columns or orphan card.
// Preserve input order and use every measurement exactly once.
export const PIECE_CARD_MIN_WIDTH = 156
export const PIECE_CARD_GAP = 8
export function balancedPieceRows<T>(items: readonly T[], availableWidth: number): T[][] {
  if(!items.length) return []
  if(!Number.isFinite(availableWidth) || availableWidth <= 0) return [[...items]]
  const capacity = Math.max(1, Math.floor((availableWidth + PIECE_CARD_GAP) / (PIECE_CARD_MIN_WIDTH + PIECE_CARD_GAP)))
  const rowCount = Math.ceil(items.length / capacity)
  const base = Math.floor(items.length / rowCount)
  const extra = items.length % rowCount
  let offset = 0
  return Array.from({length:rowCount}, (_,i)=>{
    const size = base + (i < extra ? 1 : 0)
    const row = items.slice(offset,offset+size)
    offset += size
    return row
  })
}
