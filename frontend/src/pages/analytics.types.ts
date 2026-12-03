export type AnalyticsTab = 'per' | 'buckets'

export type Tol = {
  widthMinMm?: number | null
  widthMaxMm?: number | null
  lengthMinMm?: number | null
  lengthMaxMm?: number | null
  heightMinMm?: number | null
  heightMaxMm?: number | null
  volumeMinMm3?: number | null
  volumeMaxMm3?: number | null
  weightMinG?: number | null
  weightMaxG?: number | null
}

export type PieceMeasure = {
  widthMm: number
  lengthMm: number
  heightMm: number
  weightG: number
  volumeL: number
}

export type PerBreadCell = {
  pos: number
  pieceSeqIndex?: number
  p1?: PieceMeasure | null
  p2?: PieceMeasure | null
}

export type PerBreadInstance = {
  rowIndex: number
  p1TimeUtc: string
  p2TimeUtc?: string | null
  positions: number
  cells: PerBreadCell[]
}

export type PerBreadResp = {
  running: boolean
  runId: string
  positions: number
  tolerances: { p1: Tol | null, p2: Tol | null }
  instances: PerBreadInstance[]
}

export type BucketMeasure = PieceMeasure & {
  count?: number
  pos?: number
}

export type BucketParetoItem = {
  defectType: string
  count: number
}

export type BucketWindow = {
  p2FirstUtc?: string | null
  p2LastUtc?: string | null
}

export type VisWindow = {
  visFirstUtc?: string | null
  visLastUtc?: string | null
  pareto?: BucketParetoItem[]
}

export type P3Window = {
  p3WindowStartUtc?: string | null
  p3WindowEndUtc?: string | null
}

export type LiveBucketCounts = {
  bucketStartUtc: string
  bucketEndUtc: string
  productId: string
  runId: string
  p1Count: number
  p2Count: number
  visCount: number
  p3Count: number
  manualSortLossCount: number
  manualSortLossPct?: number | null
}

export type LiveBucketPiecesPerHour = {
  p1PiecesPerHour: number
  p2PiecesPerHour: number
  visPiecesPerHour: number
  p3PiecesPerHour: number
  packagedPiecesPerHour: number
  targetPiecesPerHour?: number | null
  p1DeltaVsTarget?: number | null
  p2DeltaVsTarget?: number | null
  visDeltaVsTarget?: number | null
  p3DeltaVsTarget?: number | null
  packagedDeltaVsTarget?: number | null
}

export type LiveBucketPackaging = {
  packagingStatus: 'Complete' | 'PartialMissingWeights' | 'NoP3Count' | 'MissingProductsPerBox' | 'MissingMinimumBoxWeight' | 'NoBoxWeightsAvailable' | string
  productsPerBox?: number | null
  minimumRequiredBoxWeightG?: number | null
  expectedFullBoxCount?: number | null
  remainingLooseProducts?: number | null
  packagedProductEquivalent?: number | null
  selectedBoxCount: number
  missingBoxWeights?: number | null
  averageBoxWeightG?: number | null
  minimumBoxWeightG?: number | null
  maximumBoxWeightG?: number | null
  boxWeightStdDevG?: number | null
  underweightBoxCount?: number | null
  underweightBoxPct?: number | null
  averageOverMinimumG?: number | null
  totalOverMinimumKg?: number | null
  giveawayKg?: number | null
  giveawayValue?: number | null
  metricsFinal?: boolean
  explanation?: string
}

export type LiveBucketSeriesStats = { average?: number | null, min?: number | null, max?: number | null, target?: number | null, deltaVsTarget?: number | null }

export type LiveBucketSummary = {
  bucketCount: number
  bucketMinutes: number
  piecesPerHour: {
    p1: LiveBucketSeriesStats
    p2: LiveBucketSeriesStats
    vis: LiveBucketSeriesStats
    p3: LiveBucketSeriesStats
    packaged: LiveBucketSeriesStats
  }
  totalManualSortLossCount?: number | null
  averageManualSortLossPct?: number | null
  totalOverMinimumKg?: number | null
  totalUnderweightBoxCount?: number | null
  partialPackagingBucketCount?: number | null
}

export type BucketRow = {
  id: string
  runId?: string
  productId?: string
  isFinal?: boolean
  positions: number
  p1StartPieceSeq: number
  p1EndPieceSeq: number
  p1PieceCount: number
  p2PieceCount: number
  bucketStartUtc: string
  bucketEndUtc: string
  counts?: LiveBucketCounts
  piecesPerHour?: LiveBucketPiecesPerHour
  packaging?: LiveBucketPackaging
  p1?: { perPos?: BucketMeasure[] } | null
  p2?: ({ perPos?: BucketMeasure[] } & BucketWindow) | null
  vis?: VisWindow | null
  p3?: ({ perPos?: BucketMeasure[] } & P3Window & { p3Count?: number, packaging?: LiveBucketPackaging, piecesPerHour?: LiveBucketPiecesPerHour }) | null
}

export type Bucket20Resp = {
  running: boolean
  runId: string
  bucketMinutes: number
  maxBuckets: number
  summary?: LiveBucketSummary
  tolerances?: { p1: Tol | null, p2: Tol | null, p3: Tol | null }
  buckets: BucketRow[]
}

export type AnalyticsPageState = {
  tab: AnalyticsTab
}

export const ANALYTICS_TAB_OPTIONS: AnalyticsTab[] = ['per', 'buckets']

export function parseAnalyticsState(search: string): AnalyticsPageState {
  const params = new URLSearchParams(search)
  const tab = params.get('view')
  return {
    tab: ANALYTICS_TAB_OPTIONS.includes(tab as AnalyticsTab) ? (tab as AnalyticsTab) : 'per',
  }
}

export function buildAnalyticsSearch(state: AnalyticsPageState) {
  const params = new URLSearchParams()
  if (state.tab !== 'per') params.set('view', state.tab)
  const query = params.toString()
  return query ? `?${query}` : ''
}

export function fmtTime(utc?: string | null) {
  if (!utc) return '—'
  return new Date(utc).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false })
}

export function outState(v: number, min?: number | null, max?: number | null): 'low' | 'high' | 'ok' {
  if (typeof min === 'number' && v < min) return 'low'
  if (typeof max === 'number' && v > max) return 'high'
  return 'ok'
}

export function arrow(state: 'low' | 'high' | 'ok') {
  if (state === 'low') return '↓'
  if (state === 'high') return '↑'
  return ''
}

export function hasBucketMeasure(v: BucketMeasure | null | undefined) {
  return !!v && Number(v.count ?? 0) > 0
}

export function fmtMetricValue(v: number | null | undefined, digits: number, ready = true) {
  if (!ready || v == null || Number.isNaN(Number(v))) return ''
  return Number(v).toFixed(digits)
}
