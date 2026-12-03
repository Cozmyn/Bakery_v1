export type Product = {
  id: string
  code: string
  name: string
  isActive: boolean
  publishedAtUtc?: string | null
  proofingMinMinutes?: number | null
  proofingMaxMinutes?: number | null
  nominalUnitWeightG_P3?: number | null
}

export type Readiness = {
  canPublish: boolean
  missing: string[]
}

export type Tolerance = {
  point: 'P1'|'P2'|'P3'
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

export type Segment = {
  segmentId: number
  lengthM: number
  targetSpeedMps: number
}


export type ProcessLimits = {
  prooferTemperatureTargetC?: number | null
  prooferTemperatureMinC?: number | null
  prooferTemperatureMaxC?: number | null
  prooferTimeTargetMinutes?: number | null
  prooferTimeMinMinutes?: number | null
  prooferTimeMaxMinutes?: number | null
  lineSpeedTargetMps?: number | null
  lineSpeedMinMps?: number | null
  lineSpeedMaxMps?: number | null
  productsPerHourTarget?: number | null
  productsPerHourMin?: number | null
  productsPerHourMax?: number | null
  ovenZone1TemperatureTargetC?: number | null
  ovenZone1TemperatureMinC?: number | null
  ovenZone1TemperatureMaxC?: number | null
  ovenZone2TemperatureTargetC?: number | null
  ovenZone2TemperatureMinC?: number | null
  ovenZone2TemperatureMaxC?: number | null
  ovenZone3TemperatureTargetC?: number | null
  ovenZone3TemperatureMinC?: number | null
  ovenZone3TemperatureMaxC?: number | null
  ovenZone4TemperatureTargetC?: number | null
  ovenZone4TemperatureMinC?: number | null
  ovenZone4TemperatureMaxC?: number | null
  coolerTemperatureTargetC?: number | null
  coolerTemperatureMinC?: number | null
  coolerTemperatureMaxC?: number | null
  freezerTemperatureTargetC?: number | null
  freezerTemperatureMinC?: number | null
  freezerTemperatureMaxC?: number | null
  packProductsPerBoxTarget?: number | null
  packProductsPerBoxMin?: number | null
  packProductsPerBoxMax?: number | null
  packAverageWeightTargetG?: number | null
  packAverageWeightMinG?: number | null
  packAverageWeightMaxG?: number | null
  visTtlOverrideSeconds?: number | null
}

export type Ingredient = {
  id: string
  itemNumber: number
  name: string
  defaultUnit?: string | null
}

export type RecipeLineEdit = {
  rowId: string
  ingredientId: string
  itemNumber: string
  ingredientName: string
  quantityKg: string
}

export type ProductsBusyState =
  | 'create'
  | 'basics'
  | 'dens'
  | 'tols'
  | 'recipe'
  | 'ingredient-create'
  | 'ingredient-delete'
  | 'segs'
  | 'process-limits'
  | 'publish'

export type ProductSection = 'overview' | 'quality' | 'process' | 'recipe' | 'segments'

export const PRODUCT_SECTION_OPTIONS: ProductSection[] = ['overview', 'quality', 'process', 'recipe', 'segments']

export type ProductEditState = {
  name?: string
  proofingMinMinutes?: string
  proofingMaxMinutes?: string
  nominalUnitWeightG_P3?: string
  costPerUnit?: string
  idealCycleTimeSec?: string
}

export type ProductsPageState = {
  section: ProductSection
  productId: string | null
}

export function defaultDensities(){
  return { densityP1: 0.75, densityP2: 0.60, densityP3: 0.55 }
}

export function defaultTolerances(): Tolerance[]{
  return [
    { point:'P1', widthMinMm:60, widthMaxMm:85, lengthMinMm:140, lengthMaxMm:180, heightMinMm:45, heightMaxMm:70, volumeMinMm3:250000, volumeMaxMm3:500000, weightMinG:470, weightMaxG:530 },
    { point:'P2', widthMinMm:60, widthMaxMm:85, lengthMinMm:140, lengthMaxMm:180, heightMinMm:50, heightMaxMm:80, volumeMinMm3:280000, volumeMaxMm3:560000, weightMinG:470, weightMaxG:530 },
    { point:'P3', widthMinMm:60, widthMaxMm:85, lengthMinMm:140, lengthMaxMm:180, heightMinMm:48, heightMaxMm:78, volumeMinMm3:270000, volumeMaxMm3:540000, weightMinG:470, weightMaxG:530 }
  ]
}

export function defaultSegments(): Segment[]{
  return [
    { segmentId: 1, lengthM: 12, targetSpeedMps: 0.8 },
    { segmentId: 2, lengthM: 8, targetSpeedMps: 0.8 },
    { segmentId: 3, lengthM: 15, targetSpeedMps: 0.8 },
    { segmentId: 4, lengthM: 10, targetSpeedMps: 0.8 }
  ]
}


export function defaultProcessLimits(): ProcessLimits {
  return {
    prooferTemperatureTargetC: 37,
    prooferTemperatureMinC: 35,
    prooferTemperatureMaxC: 39,
    prooferTimeTargetMinutes: 52,
    prooferTimeMinMinutes: 45,
    prooferTimeMaxMinutes: 60,
    lineSpeedTargetMps: 0.82,
    lineSpeedMinMps: 0.70,
    lineSpeedMaxMps: 0.95,
    productsPerHourTarget: 7000,
    productsPerHourMin: 6200,
    productsPerHourMax: 7800,
    ovenZone1TemperatureTargetC: 183,
    ovenZone1TemperatureMinC: 178,
    ovenZone1TemperatureMaxC: 188,
    ovenZone2TemperatureTargetC: 196,
    ovenZone2TemperatureMinC: 190,
    ovenZone2TemperatureMaxC: 202,
    ovenZone3TemperatureTargetC: 211,
    ovenZone3TemperatureMinC: 205,
    ovenZone3TemperatureMaxC: 218,
    ovenZone4TemperatureTargetC: 205,
    ovenZone4TemperatureMinC: 198,
    ovenZone4TemperatureMaxC: 212,
    coolerTemperatureTargetC: 5,
    coolerTemperatureMinC: 2,
    coolerTemperatureMaxC: 8,
    freezerTemperatureTargetC: -19,
    freezerTemperatureMinC: -22,
    freezerTemperatureMaxC: -16,
    packProductsPerBoxTarget: 24,
    packProductsPerBoxMin: 23,
    packProductsPerBoxMax: 25,
    packAverageWeightTargetG: 12000,
    packAverageWeightMinG: 11500,
    packAverageWeightMaxG: 12500,
    visTtlOverrideSeconds: null,
  }
}

export function parseProductsState(search: string): ProductsPageState {
  const params = new URLSearchParams(search)
  const sectionValue = params.get('section')
  const productId = params.get('product')

  return {
    section: PRODUCT_SECTION_OPTIONS.includes(sectionValue as ProductSection) ? (sectionValue as ProductSection) : 'overview',
    productId: productId || null,
  }
}

export function buildProductsSearch(state: ProductsPageState){
  const params = new URLSearchParams()
  if(state.section !== 'overview') params.set('section', state.section)
  if(state.productId) params.set('product', state.productId)
  const query = params.toString()
  return query ? `?${query}` : ''
}

export function uid(){
  try{
    const maybeCrypto = (globalThis as { crypto?: { randomUUID?: () => string } }).crypto
    return maybeCrypto?.randomUUID?.() ?? `${Math.random().toString(16).slice(2)}${Date.now().toString(16)}`
  }catch{
    return `${Math.random().toString(16).slice(2)}${Date.now().toString(16)}`
  }
}

export function parseKg(v: string | number | null | undefined): number {
  if(v === null || v === undefined) return 0
  const s = String(v).trim().replace(',', '.')
  const n = Number(s)
  return Number.isFinite(n) ? n : 0
}

export function onlyDigits(s: string){
  return (s || '').replace(/[^\d]/g, '')
}
