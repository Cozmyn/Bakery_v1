export function fmtLocal(utc?: string | null){
  if(!utc) return '—'
  return new Date(utc).toLocaleString()
}

export type RunList = {
  fromUtc: string
  toUtc: string
  runs: {
    id: string
    status: string
    startUtc: string
    productionEndUtc: string | null
    endUtc: string | null
    product: { productId: string, code: string, name: string }
    kpi: { p3Count: number, visTotal?: number, defects: number, visGood?: number, visDefectRate?: number, mixScrapUnits: number }
  }[]
}

export type RunReport = {
  run: { id: string, status: string, startUtc: string, productionEndUtc: string | null, endUtc: string | null, product: { productId: string, code: string, name: string } }
  counts: { p1Count: number, p2Count: number, p3Count: number, visTotal?: number, defects: number, visGood?: number, visDefectRate?: number }
  oot: { p1: number, p2: number, p3: number }
  waste: { mixScrapUnits: number, mixScrapValue: number, mixScrapKg: number, manualSortLossUnits?: number, manualSortLossValue?: number, packagingGiveawayKg?: number, packagingGiveawayValue?: number, underweightBoxCount?: number, underweightFullBoxLossUnits?: number }
  batches: any[]
  oee: any
}

export type Buckets20Report = { runId: string, bucketMinutes: number, buckets: any[] }

export type PeriodResp = {
  tz: string
  group: string
  fromUtc: string
  toUtc: string
  buckets: {
    key: string
    label: string
    bucketStartUtc: string
    runCount: number
    oeeAvg: number
    defectTotal: number
    visTotal?: number
    defectRate: number
    mixScrapUnits: number
    manualSortLossUnits?: number
    giveawayKg: number
    underweightBoxCount?: number
    underweightFullBoxLossUnits?: number
    topDowntime: { code: string, minutes: number }[]
    topDefects: { code: string, meta: any, count: number }[]
  }[]
}

export type ParetoDowntime = { fromUtc: string, toUtc: string, items: { code: string, minutes: number, cost: number }[] }

export type ParetoDefects = { fromUtc: string, toUtc: string, bucketMinutes: number, items: { code: string, label: string, category: string, severity: number, count: number, avgSpeedSeg3: number, likelyCauses?: { reasonCode: string, matches: number, avgMinutesBefore: number, confidence: string }[] }[] }

export type TimelineResp = {
  run: any
  bucketMinutes: number
  buckets: { bucketStartUtc: string, bucketEndUtc: string, seg3AvgSpeed: number, defects: number, p2GrowthDeltaHeightMm: number, stopMin: { s1:number, s2:number, s3:number, s4:number } }[]
  operatorEvents: { tsUtc: string, type: string, reasonCode?: string|null, comment?: string|null }[]
}

export type InsightsResp = {
  run: any
  proofing: { min: number, max: number, batches: any[] }
  recipeVariance: any[]
  weightCalibration: { sampleCount: number, meanK: number, stdK: number }
  changeover: any
}

export type ChangeoversResp = { fromUtc: string, toUtc: string, items: any[] }

export type ShiftsResp = {
  tz: string
  fromUtc: string
  toUtc: string
  shifts: {
    key: string
    shiftCode: string
    shiftName: string
    shiftStartUtc: string
    shiftEndUtc: string
    runCount: number
    plannedMinutes: number
    oee: number
    availability: number
    performance: number
    quality: number
    defectTotal: number
    visTotal: number
    defectRate: number
    p3Count: number
    giveawayKg: number
    mixScrapUnits: number
    downtimeMinutes: number
    topDowntime: { code: string, minutes: number }[]
    topDefect?: { code: string, count: number } | null
    prior7SameShiftOee?: number | null
    oeeDeltaVsPrior7?: number | null
    trend: string
  }[]
}

export type ReportsView = 'runs'|'shifts'|'trends'|'pareto'|'explain'|'insights'|'changeovers'|'improvement'
export type ReportsGroup = 'shift'|'day'|'week'

export const REPORT_DAY_OPTIONS = [1, 7, 30, 90] as const
export const REPORT_VIEW_OPTIONS: ReportsView[] = ['runs','shifts','trends','pareto','explain','insights','changeovers','improvement']
export const REPORT_GROUP_OPTIONS: ReportsGroup[] = ['shift','day','week']


export type GiveawayResp = { fromUtc: string, toUtc: string, productId?: string | null, items: any[] }
export type RecipeComplianceResp = { fromUtc: string, toUtc: string, productId?: string | null, items: any[] }
export type ProductBenchmarkResp = { fromUtc: string, toUtc: string, product: { id: string, code: string, name: string }, items: any[] }
