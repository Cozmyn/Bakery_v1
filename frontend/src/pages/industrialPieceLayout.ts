// Presentation only: build a schematic from the existing point snapshot.
export type IndustrialPiece = {
  pieceUid?: string | null
  rowIndex?: number | null
  posInRow?: number | null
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

export function industrialPieceLayout(items: IndustrialPiece[], mode: 'row'|'flow') {
  // For P3 the columns are layout slots, never physical lanes or P1/P2 matches.
  // Keep the API's sample order. Do not generate IDs, lane observations or measurements.
  const columns = Math.max(1, mode === 'row' ? items.length : Math.min(items.length, 7))
  const rows = Math.max(1, Math.ceil(items.length / columns))
  const cellWidth = 100, cellHeight = 154
  const dimensions = items.map(piece => {
    const w = finiteMeasurement(piece.widthMm), l = finiteMeasurement(piece.lengthMm)
    return w !== null && l !== null && w > 0 && l > 0 ? { width: w, length: l } : null
  })
  const valid = dimensions.filter((d): d is {width:number,length:number} => d !== null)
  // One common scale across the snapshot preserves aspect and relative sizes.
  const scale = valid.length ? Math.min(72 / Math.max(...valid.map(d => d.width)), 106 / Math.max(...valid.map(d => d.length))) : 1
  const entries = items.map((piece, index) => {
    const d = dimensions[index]
    return { piece, index, x: (index % columns + .5) * cellWidth, y: Math.floor(index / columns) * cellHeight + 78,
      width: d ? d.width * scale : null, length: d ? d.length * scale : null,
      label: mode === 'row' ? (piece.posInRow == null ? 'Position —' : 'L→R #' + piece.posInRow) : 'Sample ' + (index + 1) }
  })
  return { entries, width: columns * cellWidth, height: rows * cellHeight, columns, rows, cellWidth, cellHeight }
}
