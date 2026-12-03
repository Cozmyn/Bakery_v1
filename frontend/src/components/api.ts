import { decodeApiResponse, requireApiArray } from './apiResponse'

const API_BASE = import.meta.env.VITE_API_BASE_URL || 'http://localhost:8080'

type AuthRefreshHandler = (token: string, role?: string) => void

let refreshHandler: AuthRefreshHandler | null = null
let refreshPromise: Promise<string | null> | null = null
let csrfPromise: Promise<string | null> | null = null
let csrfToken: string | null = null
let csrfHeaderName = 'X-CSRF-Token'

export function setAuthRefreshHandler(handler: AuthRefreshHandler | null){
  refreshHandler = handler
}

function hasJsonContentType(res: Response){
  const ct = res.headers.get('content-type') || ''
  return ct.includes('application/json') || ct.includes('+json')
}

async function isCsrfRejection(res: Response){
  if(res.status !== 400 || !hasJsonContentType(res)) return false
  try{
    const body = await res.clone().json()
    return body?.type === 'https://bakery-ai-advisor.local/problems/csrf-token-invalid'
  }catch{ return false }
}

async function readError(res: Response){
  const txt = await res.text()
  if(!txt) return `HTTP ${res.status}`

  if(hasJsonContentType(res)){
    try{
      const parsed = JSON.parse(txt)
      if(parsed?.detail) return parsed.detail
      if(parsed?.error) return parsed.error
      if(parsed?.title) return parsed.title
    }catch{
      // fall back to raw text
    }
  }
  return txt
}

function isUnsafeMethod(method?: string){
  const normalized = (method || 'GET').toUpperCase()
  return !['GET', 'HEAD', 'OPTIONS', 'TRACE'].includes(normalized)
}

function contentDispositionFilename(header: string | null){
  if(!header) return null

  const utf8Match = header.match(/filename\*=UTF-8''([^;]+)/i)
  if(utf8Match?.[1]){
    try{ return decodeURIComponent(utf8Match[1].replace(/"/g, '').trim()) }catch{ return utf8Match[1].trim() }
  }

  const fallbackMatch = header.match(/filename="?([^";]+)"?/i)
  return fallbackMatch?.[1]?.trim() || null
}

export async function getCsrfToken(force = false){
  if(csrfToken && !force) return csrfToken

  if(!csrfPromise){
    csrfPromise = (async () => {
      const res = await fetch(`${API_BASE}/auth/csrf`, { credentials: 'include' })
      if(!res.ok) return null
      const body = await res.json() as { token?: string, headerName?: string }
      csrfToken = body.token ?? null
      csrfHeaderName = body.headerName || csrfHeaderName
      return csrfToken
    })().finally(() => {
      csrfPromise = null
    })
  }

  return csrfPromise
}

export async function getCsrfRequestHeaders(force = false): Promise<Record<string, string>>{
  const token = await getCsrfToken(force)
  return token ? { [csrfHeaderName]: token } : {}
}

export async function refreshAccessToken(): Promise<string | null>{
  if(!refreshPromise){
    refreshPromise = (async () => {
      const send = async (force = false) => {
        const token = await getCsrfToken(force)
        return fetch(`${API_BASE}/auth/refresh`, {
          method: 'POST',
          credentials: 'include',
          headers: token ? { [csrfHeaderName]: token } : undefined,
        })
      }
      let res = await send()
      if(await isCsrfRejection(res)){
        csrfToken = null
        res = await send(true)
      }

      if(!res.ok){
        window.dispatchEvent(new CustomEvent('auth-expired'))
        return null
      }

      const body = await res.json() as { token: string, role?: string }
      refreshHandler?.(body.token, body.role)
      return body.token
    })().finally(() => {
      refreshPromise = null
    })
  }

  return refreshPromise
}

async function fetchJson<T>(path: string, token: string | null, init?: RequestInit): Promise<{ res: Response, value?: T }>{
  const method = init?.method || 'GET'
  const csrf = isUnsafeMethod(method) ? await getCsrfToken() : null
  const headers = {
    'Accept': 'application/json',
    'Content-Type': 'application/json',
    ...(token ? { 'Authorization': `Bearer ${token}` } : {}),
    ...(csrf ? { [csrfHeaderName]: csrf } : {}),
    ...(init?.headers || {})
  }

  const res = await fetch(`${API_BASE}${path}`, {
    ...init,
    credentials: 'include',
    headers
  })

  if(!res.ok) return { res }
  return { res, value: await decodeApiResponse<T>(path, res) }
}

export async function api<T>(path: string, token: string | null, init?: RequestInit): Promise<T> {
  let activeToken = token
  let csrfRetried = false
  let authRetried = false
  let result = await fetchJson<T>(path, activeToken, init)
  while(!result.res.ok){
    if(!csrfRetried && isUnsafeMethod(init?.method) && await isCsrfRejection(result.res)){
      csrfRetried = true
      csrfToken = null
      if(!await getCsrfToken(true)) break
      result = await fetchJson<T>(path, activeToken, init)
      continue
    }
    if(!authRetried && result.res.status === 401 && activeToken && path !== '/auth/refresh'){
      authRetried = true
      const nextToken = await refreshAccessToken()
      if(!nextToken) break
      activeToken = nextToken
      result = await fetchJson<T>(path, activeToken, init)
      continue
    }
    break
  }
  if(result.res.ok) return result.value as T
  throw new Error(await readError(result.res))
}

export async function apiArray<T>(path: string, token: string | null, init?: RequestInit): Promise<T[]> {
  return requireApiArray<T>(path, await api<unknown>(path, token, init))
}

async function fetchDownload(path: string, token: string | null, init?: RequestInit){
  const method = init?.method || 'GET'
  const csrf = isUnsafeMethod(method) ? await getCsrfToken() : null
  const headers = {
    ...(token ? { 'Authorization': `Bearer ${token}` } : {}),
    ...(csrf ? { [csrfHeaderName]: csrf } : {}),
    ...(init?.headers || {})
  }

  return fetch(`${API_BASE}${path}`, {
    ...init,
    credentials: 'include',
    headers,
  })
}

export async function apiDownload(path: string, token: string | null, fallbackFilename: string, init?: RequestInit){
  let res = await fetchDownload(path, token, init)

  if(isUnsafeMethod(init?.method) && await isCsrfRejection(res)){
    csrfToken = null
    if(await getCsrfToken(true)) res = await fetchDownload(path, token, init)
  }

  if(res.status === 401 && token){
    const nextToken = await refreshAccessToken()
    if(nextToken) res = await fetchDownload(path, nextToken, init)
  }

  if(!res.ok) throw new Error(await readError(res))

  const blob = await res.blob()
  const filename = contentDispositionFilename(res.headers.get('content-disposition')) || fallbackFilename
  const link = document.createElement('a')
  link.href = URL.createObjectURL(blob)
  link.download = filename
  document.body.appendChild(link)
  link.click()
  link.remove()
  URL.revokeObjectURL(link.href)
}

export async function revokeRefreshToken(){
  try{
    const token = await getCsrfToken()
    await fetch(`${API_BASE}/auth/logout`, {
      method: 'POST',
      credentials: 'include',
      headers: token ? { [csrfHeaderName]: token } : undefined,
    })
  }catch{
    // best effort only
  }
}

export function apiBase(){
  return API_BASE
}


export type AcquisitionSourceState = 'Unknown' | 'Stopped' | 'Starting' | 'Running' | 'Degraded' | 'Faulted' | 'Stopping' | string

export type IndustrialDeviceSnapshot = {
  deviceKey: string
  role: string
  vendor: string
  model: string
  serialNumber?: string | null
  macAddress?: string | null
  ipAddress: string
  hostNic?: string | null
  protocol: string
  healthState: string
  isEnabled: boolean
  lastSeenUtc?: string | null
  firmwareVersion?: string | null
  configHash?: string | null
  sourceState: AcquisitionSourceState
  isRealHardware: boolean
  readFrameBufferCount: number
  readProfileCount: number
  validProfileCount: number
  droppedFrameCount: number
  missedTriggerCount: number
  profileRateHz?: number | null
  lastPieceFidelityPct?: number | null
  detailFidelityGrade?: string | null
}

export type IndustrialEncoderSnapshot = {
  encoderKey: string
  deviceKey: string
  signalType: string
  pulsesPerMm?: number | null
  maxFrequencyHz?: number | null
  lastTicks?: number | null
  lastPositionMm?: number | null
  frequencyHz?: number | null
  direction: string
  quality: string
  lastSeenUtc?: string | null
}

export type CameraHealthEventDto = {
  deviceKey: string
  tsUtc: string
  state: string
  linkSpeedMbps?: number | null
  profileRateHz?: number | null
  frameRateHz?: number | null
  droppedFrameCount: number
  missedTriggerCount: number
  resendCount: number
  bufferFillPct?: number | null
  temperatureC?: number | null
  edgeBacklogCount?: number | null
  lastFrameId?: number | null
  lastProfileIndex?: number | null
  qualityFlagsJson: string
}

export type CameraConfigurationSnapshotDto = {
  id: string
  deviceKey: string
  configHash: string
  appliedAtUtc: string
  appliedBy?: string | null
  profilesPerImage?: number | null
  xStepMm?: number | null
  yStepMm?: number | null
  pixelFormat?: string | null
  rectifiedWidthPx?: number | null
  calibrationVersion?: string | null
  roiJson: string
  rawGenicamJson: string
}

export type EncoderHealthEventDto = {
  encoderId: string
  deviceKey?: string | null
  tsUtc: string
  rawTicks?: number | null
  deltaTicks?: number | null
  positionMm?: number | null
  direction: string
  frequencyHz?: number | null
  quality: string
  sequence?: number | null
  speedMps: number
  isStopped: boolean
}

export type PieceAcquisitionMetricDto = {
  runId: string
  pieceUid: string
  pieceSeqIndex: number
  deviceKey: string
  cameraId?: string | null
  encoderId?: string | null
  measuredLengthMm?: number | null
  targetYStepMm: number
  readFrameBufferCount: number
  readProfileCount: number
  expectedProfileCount: number
  validProfileCount: number
  invalidProfileCount: number
  missingProfileCount: number
  profileFidelityPct: number
  actualOverExpectedPct: number
  effectiveYStepMm?: number | null
  detailFidelityGrade: string
  droppedFrameCount: number
  missedTriggerCount: number
  qualityFlagsJson: string
  tsUtc: string
}

export type AcquisitionFidelitySummaryDto = {
  runId: string
  pieceCount: number
  averageProfileFidelityPct?: number | null
  minimumProfileFidelityPct?: number | null
  lowFidelityPieceCount: number
  droppedFramePieceCount: number
  missedTriggerPieceCount: number
  fromUtc?: string | null
  toUtc?: string | null
}

export type EdgeDeviceCommandResponse = {
  accepted: boolean
  command: string
  deviceKey: string
  message?: string | null
  correlationId?: string | null
}

export type IndustrialPilotReadinessGateDto = {
  key: string
  status: string
  message: string
}

export type IndustrialReadinessMetricSummaryDto = {
  metricRowCount: number
  pieceCount: number
  minimumProfileFidelityPct?: number | null
  droppedFrameCount: number
  missedTriggerCount: number
}

export type IndustrialReadinessDeviceHealthDto = {
  deviceKey: string
  state: string
  lastSeenUtc?: string | null
  profileRateHz?: number | null
  droppedFrameCount: number
  missedTriggerCount: number
  edgeBacklogCount?: number | null
  qualityFlagsJson?: string | null
}

export type IndustrialSatEvidenceDto = {
  id: string
  runId?: string | null
  evidenceType: string
  deviceKey?: string | null
  status: string
  startedAtUtc: string
  completedAtUtc?: string | null
  durationHours?: number | null
  beltSpeedMps?: number | null
  allDevicesActive?: boolean | null
  minimumProfileFidelityPct?: number | null
  acceptedPieceCount?: number | null
  rejectedPieceCount?: number | null
  droppedFrameCount?: number | null
  missedTriggerCount?: number | null
  edgeBacklogMaxCount?: number | null
  rawRingBufferMaxFillPct?: number | null
  blockerKey?: string | null
  evidenceUri?: string | null
  evidenceHash?: string | null
  notes?: string | null
  createdBy?: string | null
  createdAtUtc: string
}

export type IndustrialAcquisitionPilotReadinessDto = {
  evaluatedAtUtc: string
  runId?: string | null
  status: string
  productionMode: boolean
  allowSimulatorInProduction: boolean
  enabledDeviceKeys: string[]
  deviceHealth: IndustrialReadinessDeviceHealthDto[]
  metricSummary: IndustrialReadinessMetricSummaryDto
  latestSatEvidence?: IndustrialSatEvidenceDto | null
  recentEvidence: IndustrialSatEvidenceDto[]
  gates: IndustrialPilotReadinessGateDto[]
}



export type IndustrialMarketStorageLifecycleDto = {
  isReady: boolean
  foundHypertables: string[]
  missingHypertables: string[]
  message: string
}

export type IndustrialMarketMetricSummaryDto = {
  metricRowCount: number
  pieceCount: number
  minimumProfileFidelityPct?: number | null
  droppedFrameCount: number
  missedTriggerCount: number
}

export type IndustrialAcquisitionMarketReadinessDto = {
  evaluatedAtUtc: string
  runId?: string | null
  status: string
  enabledDeviceKeys: string[]
  activeRulerBaselineDeviceKeys: string[]
  storageLifecycle: IndustrialMarketStorageLifecycleDto
  metricSummary: IndustrialMarketMetricSummaryDto
  recentEvidence: IndustrialSatEvidenceDto[]
  gates: IndustrialPilotReadinessGateDto[]
}

export type Calibration3DPoint = {
  profileIndex: number
  xMm: number
  yMm: number
  heightMm: number
  reflectance?: number | null
  isValid: boolean
}

export type Calibration3DBounds = {
  minX: number
  maxX: number
  minY: number
  maxY: number
  minZ: number
  maxZ: number
}

export type Calibration3DPieceCandidate = {
  pieceLocalId: string
  deviceKey: string
  profileStartIndex: number
  profileEndIndex: number
  minXmm: number
  maxXmm: number
  minYmm: number
  maxYmm: number
  maxHeightMm: number
  pointCount: number
  readFrameBufferCount: number
  readProfileCount: number
  requestedDetailMm: number
  detailQualityMm?: number | null
  detailQualityScorePct: number
  detailQualityGrade: string
  meetsRequestedDetail: boolean
  detectionRule: string
  maxHeightAboveBeltMm?: number | null
  widthMm?: number | null
  lengthMm?: number | null
  approxAreaMm2?: number | null
  validProfileCount?: number | null
  segmentationConfidencePct?: number | null
  beltBaselineStatus?: string | null
  beltBaselineVersion?: string | null
}

export type Calibration3DRejectedBlob = {
  deviceKey: string
  profileStartIndex: number
  profileEndIndex: number
  minXmm: number
  maxXmm: number
  minYmm: number
  maxYmm: number
  maxHeightAboveBeltMm: number
  pointCount: number
  reason: string
}

export type Calibration3DBeltBaseline = {
  deviceKey: string
  status: string
  calibrationVersion?: string | null
  capturedAtUtc?: string | null
  capturedBy?: string | null
  sampleCount: number
  planeA: number
  planeB: number
  planeC: number
  minHeightMm?: number | null
  maxHeightMm?: number | null
  stdDevMm?: number | null
  maxAbsResidualMm?: number | null
  quality: string
  message: string
}

export type Calibration3DThresholds = {
  minPieceHeightAboveBeltMm: number
  maxInactiveGapProfiles: number
  xClusterGapMm: number
  minCandidatePointCount: number
  minCandidateAreaMm2: number
  minCandidateWidthMm: number
  minCandidateLengthMm: number
  minValidProfileCount: number
  emptyBeltMaxNoiseHeightMm: number
}

export type Calibration3DDevicePreviewSummary = {
  deviceKey: string
  status: string
  lastSnapshotUtc?: string | null
  lastLineId?: string | null
  lastProfileStartIndex?: number | null
  lastProfileEndIndex?: number | null
  pointCount: number
  pieceCandidateCount: number
  rejectedBlobCount?: number | null
  worstPieceDetailQualityMm?: number | null
  lowestPieceDetailQualityScorePct?: number | null
  emptyBeltConfidencePct?: number | null
  beltBaselineStatus?: string | null
  beltBaselineVersion?: string | null
  segmentationMode?: string | null
  message: string
}

export type Calibration3DPreviewState = {
  enabled: boolean
  paused: boolean
  refreshMode: string
  lastCommandAtUtc?: string | null
  lastCommandBy?: string | null
  lastCommandReason?: string | null
  supportedDeviceKeys: string[]
  baselines?: Calibration3DBeltBaseline[]
  devices: Calibration3DDevicePreviewSummary[]
}

export type Calibration3DPreviewSnapshot = {
  deviceKey: string
  status: string
  message: string
  generatedAtUtc: string
  refreshMode: string
  enabled: boolean
  paused: boolean
  lineId?: string | null
  profileStartIndex?: number | null
  profileEndIndex?: number | null
  targetYStepMm: number
  sourceFrameBufferCount: number
  sourceSampleCount: number
  decimatedPointCount: number
  bounds?: Calibration3DBounds | null
  points: Calibration3DPoint[]
  pieceCandidates: Calibration3DPieceCandidate[]
  rejectedBlobs?: Calibration3DRejectedBlob[]
  beltBaseline?: Calibration3DBeltBaseline | null
  thresholds?: Calibration3DThresholds | null
  emptyBeltConfidencePct?: number | null
  segmentationMode?: string | null
}

export function getIndustrialDevices(token: string | null){
  return apiArray<IndustrialDeviceSnapshot>('/acquisition/devices', token)
}

export function getIndustrialDevice(token: string | null, deviceKey: string){
  return api<IndustrialDeviceSnapshot>(`/acquisition/devices/${encodeURIComponent(deviceKey)}`, token)
}

export function getIndustrialDeviceHealth(token: string | null, deviceKey: string, take = 50){
  return apiArray<CameraHealthEventDto>(`/acquisition/devices/${encodeURIComponent(deviceKey)}/health?take=${take}`, token)
}

export function getIndustrialDeviceConfig(token: string | null, deviceKey: string, take = 10){
  return apiArray<CameraConfigurationSnapshotDto>(`/acquisition/devices/${encodeURIComponent(deviceKey)}/config?take=${take}`, token)
}

export function getIndustrialEncoders(token: string | null){
  return apiArray<IndustrialEncoderSnapshot>('/acquisition/encoders', token)
}

export function getIndustrialEncoderHealth(token: string | null, encoderKey: string, take = 50){
  return apiArray<EncoderHealthEventDto>(`/acquisition/encoders/${encodeURIComponent(encoderKey)}/health?take=${take}`, token)
}

export function getPieceAcquisitionMetrics(token: string | null, pieceUid: string, runId?: string | null){
  const qs = runId ? `?runId=${encodeURIComponent(runId)}` : ''
  return apiArray<PieceAcquisitionMetricDto>(`/pieces/${encodeURIComponent(pieceUid)}/acquisition-metrics${qs}`, token)
}

export function getRunAcquisitionFidelitySummary(token: string | null, runId: string){
  return api<AcquisitionFidelitySummaryDto>(`/runs/${encodeURIComponent(runId)}/acquisition-fidelity-summary`, token)
}

export function getIndustrialPilotReadiness(token: string | null, runId?: string | null){
  const qs = runId ? `?runId=${encodeURIComponent(runId)}` : ''
  return api<IndustrialAcquisitionPilotReadinessDto>(`/acquisition/pilot-readiness${qs}`, token)
}


export function getIndustrialMarketReadiness(token: string | null, runId?: string | null){
  const qs = runId ? `?runId=${encodeURIComponent(runId)}` : ''
  return api<IndustrialAcquisitionMarketReadinessDto>(`/acquisition/market-readiness${qs}`, token)
}

export function sendIndustrialDeviceCommand(token: string | null, deviceKey: string, command: 'connect'|'disconnect'|'start'|'stop'|'apply-config', reason?: string){
  return api<EdgeDeviceCommandResponse>(`/acquisition/devices/${encodeURIComponent(deviceKey)}/${command}`, token, {
    method: 'POST',
    body: JSON.stringify({ reason: reason || 'Operator UI admin request' })
  })
}


export function getCalibration3DPreviewState(token: string | null){
  return api<Calibration3DPreviewState>('/acquisition/calibration-3d', token)
}

export function getCalibration3DPreviewSnapshot(token: string | null, deviceKey: string){
  return api<Calibration3DPreviewSnapshot>(`/acquisition/calibration-3d/${encodeURIComponent(deviceKey)}/snapshot`, token)
}

export function sendCalibration3DPreviewCommand(token: string | null, command: 'enable'|'disable'|'pause'|'resume'|'request-next-line', reason?: string, deviceKey?: string | null){
  return api<Calibration3DPreviewState>(`/acquisition/calibration-3d/${command}`, token, {
    method: 'POST',
    body: JSON.stringify({ reason: reason || 'Admin calibration 3D preview request', deviceKey: deviceKey || null })
  })
}

export function captureCalibration3DBeltBaseline(token: string | null, deviceKey: string, reason?: string, requiredSampleCount?: number | null){
  return api<Calibration3DBeltBaseline>('/acquisition/calibration-3d/baseline/capture', token, {
    method: 'POST',
    body: JSON.stringify({ reason: reason || 'Admin empty-belt baseline calibration request', deviceKey, requiredSampleCount: requiredSampleCount || null })
  })
}
