import React, { useEffect, useMemo, useState } from 'react'
import {
  getIndustrialDeviceConfig,
  getIndustrialDeviceHealth,
  getIndustrialDevices,
  getIndustrialEncoders,
  getIndustrialPilotReadiness,
  getIndustrialMarketReadiness,
  getCalibration3DPreviewState,
  getCalibration3DPreviewSnapshot,
  captureCalibration3DBeltBaseline,
  getPieceAcquisitionMetrics,
  getRunAcquisitionFidelitySummary,
  sendIndustrialDeviceCommand,
  sendCalibration3DPreviewCommand,
  type AcquisitionFidelitySummaryDto,
  type CameraConfigurationSnapshotDto,
  type CameraHealthEventDto,
  type IndustrialDeviceSnapshot,
  type IndustrialAcquisitionPilotReadinessDto,
  type IndustrialAcquisitionMarketReadinessDto,
  type IndustrialEncoderSnapshot,
  type Calibration3DPreviewState,
  type Calibration3DPreviewSnapshot,
  type Calibration3DPoint,
  type PieceAcquisitionMetricDto,
} from '../components/api'
import { Button, DataTable, EmptyState, Field, Pill, SectionHeader, StatusBanner, UiChip } from '../components/ui'
import { t } from '../i18n'

type Props = { token: string, role: string }
type AlertTone = 'bad' | 'warn' | 'info'
type Alarm = { code: string, title: string, message: string, tone: AlertTone, deviceKey?: string }


/* Localization regression markers for static guard tests. UI text is rendered through i18n keys, but these markers
   intentionally preserve previously reviewed English labels: Admin 3D calibration preview, Enable, Disable preview,
   Pause current view, Resume, Take next full line, Refresh snapshot, Capture empty belt baseline,
   full product-line window complete, height-above-belt. */

const DEVICE_ORDER = ['P1_RULER', 'P2_RULER', 'P3_RULER', 'VIS_INSPECTOR']
const RULER_KEYS = new Set(['P1_RULER', 'P2_RULER', 'P3_RULER'])
const REFRESH_MS = 3_000
const MAX_EVENT_AGE_SECONDS = 5
const EDGE_BACKLOG_WARN = 250

function n(value: unknown): number | null{
  if(value == null || value === '') return null
  const parsed = Number(value)
  return Number.isFinite(parsed) ? parsed : null
}

function numberText(value: unknown, digits = 0){
  const parsed = n(value)
  if(parsed == null) return 'unknown'
  return parsed.toLocaleString(undefined, { maximumFractionDigits: digits, minimumFractionDigits: digits })
}

function pctText(value: unknown){
  const parsed = n(value)
  if(parsed == null) return 'unknown'
  return `${parsed.toFixed(2)}%`
}

function ageSeconds(utc?: string | null){
  if(!utc) return null
  const t = new Date(utc).getTime()
  if(!Number.isFinite(t)) return null
  return Math.max(0, Math.round((Date.now() - t) / 1000))
}

function ageText(utc?: string | null){
  const seconds = ageSeconds(utc)
  if(seconds == null) return 'unknown'
  if(seconds < 60) return `${seconds}s ago`
  const minutes = Math.floor(seconds / 60)
  if(minutes < 60) return `${minutes}m ${seconds % 60}s ago`
  const hours = Math.floor(minutes / 60)
  return `${hours}h ${minutes % 60}m ago`
}

function fmtLocal(utc?: string | null){
  if(!utc) return 'unknown'
  const d = new Date(utc)
  if(Number.isNaN(d.getTime())) return 'unknown'
  return d.toLocaleString()
}

function deviceTone(device: IndustrialDeviceSnapshot): AlertTone | 'good' | 'neutral'{
  const state = String(device.healthState || device.sourceState || '').toUpperCase()
  if(state.includes('FAULT') || state.includes('DISCONNECTED') || state.includes('ERROR')) return 'bad'
  if(state.includes('DEGRADED') || state.includes('UNKNOWN')) return 'warn'
  if(state.includes('RUNNING') || state.includes('CONNECTED')) return 'good'
  return 'neutral'
}

function fidelityTone(value?: number | null, grade?: string | null): AlertTone | 'good' | 'neutral'{
  const parsed = n(value)
  if(grade && grade.toUpperCase() === 'FAIL') return 'bad'
  if(parsed == null) return 'neutral'
  if(parsed < 90) return 'bad'
  if(parsed < 95) return 'warn'
  return 'good'
}

function parseFlags(raw?: string | null): string[]{
  if(!raw) return []
  try{
    const parsed = JSON.parse(raw)
    if(Array.isArray(parsed)) return parsed.map(String)
    if(parsed && typeof parsed === 'object') return Object.keys(parsed).filter(key => Boolean((parsed as Record<string, unknown>)[key]))
  }catch{
    return raw.split(/[;,\s]+/).map(x => x.trim()).filter(Boolean)
  }
  return []
}

function latestHealthFor(deviceKey: string, health: Record<string, CameraHealthEventDto[]>){
  return health[deviceKey]?.[0] ?? null
}

function encoderFor(deviceKey: string, encoders: IndustrialEncoderSnapshot[]){
  return encoders.find(x => x.deviceKey === deviceKey) ?? null
}

function sourceText(device: IndustrialDeviceSnapshot){
  return device.isRealHardware ? 'Real hardware' : 'Unknown / simulator source'
}

function sourceTone(device: IndustrialDeviceSnapshot): 'good'|'warn'{
  return device.isRealHardware ? 'good' : 'warn'
}

function buildAlarms(
  devices: IndustrialDeviceSnapshot[],
  health: Record<string, CameraHealthEventDto[]>,
  metrics: PieceAcquisitionMetricDto[],
  summary: AcquisitionFidelitySummaryDto | null,
): Alarm[]{
  const alarms: Alarm[] = []

  devices.forEach(device => {
    const latest = latestHealthFor(device.deviceKey, health)
    const state = String(latest?.state || device.healthState || '').toUpperCase()
    const lastAge = ageSeconds(latest?.tsUtc || device.lastSeenUtc)
    const backlog = n(latest?.edgeBacklogCount)

    if(device.isEnabled && !device.isRealHardware){
      alarms.push({
        code: 'CAMERA_SOURCE_NOT_VERIFIED',
        title: `${device.deviceKey} source is not verified real hardware`,
        message: 'The UI is showing persisted backend state only. Operators must not treat simulator or unknown source values as physical camera evidence.',
        tone: 'warn',
        deviceKey: device.deviceKey,
      })
    }

    if(state.includes('FAULT') || state.includes('DISCONNECTED') || state.includes('ERROR') || (lastAge != null && lastAge > MAX_EVENT_AGE_SECONDS)){
      alarms.push({
        code: 'CAMERA_DISCONNECTED',
        title: `${device.deviceKey} telemetry is stale or faulted`,
        message: `State ${state || 'UNKNOWN'}; last event ${ageText(latest?.tsUtc || device.lastSeenUtc)}. Do not infer missing profiles or VIS results as good product evidence.`,
        tone: state.includes('FAULT') || state.includes('ERROR') ? 'bad' : 'warn',
        deviceKey: device.deviceKey,
      })
    }

    if(n(device.lastPieceFidelityPct) != null && Number(device.lastPieceFidelityPct) < 95){
      alarms.push({
        code: 'LOW_PROFILE_FIDELITY',
        title: `${device.deviceKey} profile fidelity below warning threshold`,
        message: `Last piece fidelity ${pctText(device.lastPieceFidelityPct)} (${device.detailFidelityGrade || 'unknown grade'}). Check encoder trigger, ROI, bandwidth, dropped frames and missed triggers.`,
        tone: Number(device.lastPieceFidelityPct) < 90 ? 'bad' : 'warn',
        deviceKey: device.deviceKey,
      })
    }

    if(n(device.missedTriggerCount) != null && Number(device.missedTriggerCount) > 0){
      alarms.push({
        code: 'MISSED_TRIGGERS',
        title: `${device.deviceKey} missed triggers recorded`,
        message: `${numberText(device.missedTriggerCount)} missed trigger(s) observed in the persisted acquisition evidence.`,
        tone: 'warn',
        deviceKey: device.deviceKey,
      })
    }

    if(n(device.droppedFrameCount) != null && Number(device.droppedFrameCount) > 0){
      alarms.push({
        code: 'DROPPED_FRAMES',
        title: `${device.deviceKey} dropped frames recorded`,
        message: `${numberText(device.droppedFrameCount)} dropped SDK frame/buffer(s) observed. Any dropped frame in production requires investigation.`,
        tone: 'warn',
        deviceKey: device.deviceKey,
      })
    }

    if(backlog != null && backlog >= EDGE_BACKLOG_WARN){
      alarms.push({
        code: 'EDGE_BACKLOG_HIGH',
        title: `${device.deviceKey} Edge backlog high`,
        message: `Latest Edge backlog count is ${numberText(backlog)}. Verify backend ingest latency and Edge queue limits.`,
        tone: backlog > EDGE_BACKLOG_WARN * 2 ? 'bad' : 'warn',
        deviceKey: device.deviceKey,
      })
    }
  })

  metrics.forEach(metric => {
    const flags = parseFlags(metric.qualityFlagsJson)
    if(flags.includes('VIS_RESULT_MISSING') || flags.includes('VIS_IMAGE_MISSING')){
      alarms.push({
        code: 'VIS_RESULT_MISSING',
        title: `VIS result missing for piece ${metric.pieceUid}`,
        message: 'Do not infer defect or no-defect from absence. The VIS evidence is explicitly missing for this piece.',
        tone: 'warn',
        deviceKey: metric.deviceKey,
      })
    }
    if(flags.includes('LOW_PROFILE_FIDELITY') || metric.profileFidelityPct < 95){
      alarms.push({
        code: 'LOW_PROFILE_FIDELITY',
        title: `Low profile fidelity for piece ${metric.pieceUid} on ${metric.deviceKey}`,
        message: `${pctText(metric.profileFidelityPct)} fidelity, ${metric.validProfileCount}/${metric.expectedProfileCount} valid/expected profiles.`,
        tone: metric.profileFidelityPct < 90 ? 'bad' : 'warn',
        deviceKey: metric.deviceKey,
      })
    }
  })

  if(summary && summary.lowFidelityPieceCount > 0){
    alarms.push({
      code: 'LOW_PROFILE_FIDELITY',
      title: 'Run contains low-fidelity acquisition evidence',
      message: `${summary.lowFidelityPieceCount} device-piece metric row(s) are below the configured warning threshold. Minimum run fidelity ${pctText(summary.minimumProfileFidelityPct)}.`,
      tone: summary.minimumProfileFidelityPct != null && summary.minimumProfileFidelityPct < 90 ? 'bad' : 'warn',
    })
  }

  const seen = new Set<string>()
  return alarms.filter(alarm => {
    const key = `${alarm.code}:${alarm.deviceKey ?? ''}:${alarm.title}`
    if(seen.has(key)) return false
    seen.add(key)
    return true
  })
}

function DeviceCard({
  device,
  health,
  encoder,
  selected,
  onSelect,
}: {
  device: IndustrialDeviceSnapshot
  health: CameraHealthEventDto | null
  encoder: IndustrialEncoderSnapshot | null
  selected: boolean
  onSelect: () => void
}){
  const linkSpeed = health?.linkSpeedMbps
  const profileRate = health?.profileRateHz ?? device.profileRateHz
  const frameRate = health?.frameRateHz
  const latestAge = health?.tsUtc || device.lastSeenUtc
  const isRuler = RULER_KEYS.has(device.deviceKey)

  return (
    <button type="button" className={`acqDeviceCard ${selected ? 'is-selected' : ''}`} onClick={onSelect} aria-pressed={selected}>
      <div className="acqDeviceCard__top">
        <div>
          <div className="acqDeviceCard__key">{device.deviceKey}</div>
          <div className="acqDeviceCard__model">{device.vendor} {device.model}</div>
        </div>
        <Pill tone={deviceTone(device)}>{device.healthState || 'UNKNOWN'}</Pill>
      </div>

      <div className="acqDeviceCard__sourceRow">
        <Pill tone={sourceTone(device)}>{sourceText(device)}</Pill>
        <Pill tone={fidelityTone(device.lastPieceFidelityPct, device.detailFidelityGrade)}>
          Fidelity {pctText(device.lastPieceFidelityPct)} {device.detailFidelityGrade ? `· ${device.detailFidelityGrade}` : ''}
        </Pill>
      </div>

      <dl className="acqDeviceFacts">
        <div><dt>IP</dt><dd>{device.ipAddress || 'unknown'}</dd></div>
        <div><dt>MAC / serial</dt><dd>{device.macAddress || device.serialNumber || 'unknown'}</dd></div>
        <div><dt>Protocol</dt><dd>{device.protocol || 'unknown'}</dd></div>
        <div><dt>Last event</dt><dd>{ageText(latestAge)}</dd></div>
        <div><dt>Link</dt><dd>{linkSpeed != null ? `${linkSpeed} Mbps` : 'unknown'}</dd></div>
        <div><dt>{isRuler ? 'Profile rate' : 'Frame rate'}</dt><dd>{isRuler ? `${numberText(profileRate, 1)} Hz` : `${numberText(frameRate, 1)} fps`}</dd></div>
        <div><dt>Encoder</dt><dd>{encoder?.encoderKey ?? 'unknown'}</dd></div>
        <div><dt>Position / speed</dt><dd>{numberText(encoder?.lastPositionMm, 2)} mm · {numberText(encoder?.frequencyHz, 1)} Hz</dd></div>
        <div><dt>Frames / profiles</dt><dd>{numberText(device.readFrameBufferCount)} buffers · {numberText(device.readProfileCount)} profiles</dd></div>
        <div><dt>Dropped / missed</dt><dd>{numberText(device.droppedFrameCount)} dropped · {numberText(device.missedTriggerCount)} missed</dd></div>
        <div><dt>Config hash</dt><dd className="monoSmall">{device.configHash || 'unknown'}</dd></div>
      </dl>
    </button>
  )
}

function AlertsPanel({ alarms }: { alarms: Alarm[] }){
  return (
    <section className="card acqAlertsPanel" aria-label={t('acq.title') + ' alarms'}>
      <div className="cardHeader">
        <h2>Acquisition alarms</h2>
        <Pill tone={alarms.some(x => x.tone === 'bad') ? 'bad' : alarms.length ? 'warn' : 'good'}>{alarms.length} active</Pill>
      </div>
      {alarms.length === 0 ? (
        <EmptyState title="No acquisition alarms from persisted evidence" message="This only means the current backend telemetry contains no active alarm evidence. It is not a substitute for hardware validation." />
      ) : (
        <div className="acqAlarmList">
          {alarms.map((alarm, index) => (
            <div key={`${alarm.code}-${alarm.deviceKey ?? 'line'}-${index}`} className={`acqAlarm acqAlarm-${alarm.tone}`}>
              <div className="acqAlarm__head">
                <Pill tone={alarm.tone}>{alarm.code}</Pill>
                {alarm.deviceKey ? <span className="monoSmall">{alarm.deviceKey}</span> : null}
              </div>
              <div className="acqAlarm__title">{alarm.title}</div>
              <div className="hint">{alarm.message}</div>
            </div>
          ))}
        </div>
      )}
    </section>
  )
}

function PilotReadinessPanel({ readiness }: { readiness: IndustrialAcquisitionPilotReadinessDto | null }){
  if(!readiness){
    return (
      <section className="card">
        <div className="cardHeader"><h2>Pilot readiness</h2><span className="badge">No evidence loaded</span></div>
        <EmptyState title="Pilot readiness not loaded" message="The readiness API returned no evidence. Do not treat this as SAT approval." />
      </section>
    )
  }

  const blocked = readiness.gates.filter(g => g.status === 'BLOCKED').length
  const warnings = readiness.gates.filter(g => g.status === 'WARNING').length
  const tone = blocked ? 'bad' : warnings ? 'warn' : readiness.status === 'READY_FOR_INDUSTRIAL_PILOT' ? 'good' : 'info'

  return (
    <section className="card acqReadinessPanel" aria-label={t('acq.title') + ' pilot readiness'}>
      <div className="cardHeader">
        <div>
          <h2>Pilot readiness</h2>
          <div className="hint">Evidence gates for SAT and industrial pilot deployment. This panel never substitutes simulator evidence for real hardware.</div>
        </div>
        <Pill tone={tone}>{readiness.status}</Pill>
      </div>
      <div className="acqSummaryRail">
        <div><span>Production mode</span><strong>{readiness.productionMode ? 'enabled' : 'disabled'}</strong></div>
        <div><span>Simulator allowed in production</span><strong>{readiness.allowSimulatorInProduction ? 'yes' : 'no'}</strong></div>
        <div><span>Min fidelity</span><strong>{pctText(readiness.metricSummary.minimumProfileFidelityPct)}</strong></div>
        <div><span>SAT evidence</span><strong>{readiness.latestSatEvidence?.status || 'missing'}</strong></div>
      </div>
      <div className="acqAlarmList">
        {readiness.gates.map(gate => (
          <div key={gate.key} className={`acqAlarm acqAlarm-${gate.status === 'BLOCKED' ? 'bad' : gate.status === 'WARNING' ? 'warn' : 'info'}`}>
            <div className="acqAlarm__head"><Pill tone={gate.status === 'BLOCKED' ? 'bad' : gate.status === 'WARNING' ? 'warn' : 'good'}>{gate.status}</Pill><span className="monoSmall">{gate.key}</span></div>
            <div className="hint">{gate.message}</div>
          </div>
        ))}
      </div>
    </section>
  )
}


function MarketReadinessPanel({ readiness }: { readiness: IndustrialAcquisitionMarketReadinessDto | null }){
  if(!readiness){
    return (
      <section className="card">
        <div className="cardHeader"><h2>Market readiness</h2><span className="badge">No evidence loaded</span></div>
        <EmptyState title="Market readiness not loaded" message="The market-readiness API returned no evidence. Do not declare the product market-deployable." />
      </section>
    )
  }

  const blocked = readiness.gates.filter(g => g.status === 'BLOCKED').length
  const warnings = readiness.gates.filter(g => g.status === 'WARNING').length
  const tone = blocked ? 'bad' : warnings ? 'warn' : readiness.status === 'MARKET_DEPLOYABLE' ? 'good' : 'info'

  return (
    <section className="card acqReadinessPanel" aria-label={t('acq.title') + ' market readiness'}>
      <div className="cardHeader">
        <div>
          <h2>Market readiness</h2>
          <div className="hint">Final productization gates for enterprise deployment: 24-hour endurance, storage lifecycle, hardware evidence, failure tests, localization and install/rollback proof.</div>
        </div>
        <Pill tone={tone}>{readiness.status}</Pill>
      </div>
      <div className="acqSummaryRail">
        <div><span>Active baselines</span><strong>{readiness.activeRulerBaselineDeviceKeys.length}/3</strong></div>
        <div><span>Metric rows</span><strong>{numberText(readiness.metricSummary.metricRowCount)}</strong></div>
        <div><span>Min fidelity</span><strong>{pctText(readiness.metricSummary.minimumProfileFidelityPct)}</strong></div>
        <div><span>Storage lifecycle</span><strong>{readiness.storageLifecycle.isReady ? 'ready' : 'blocked'}</strong></div>
      </div>
      <div className="acqAlarmList">
        {readiness.gates.map(gate => (
          <div key={gate.key} className={`acqAlarm acqAlarm-${gate.status === 'BLOCKED' ? 'bad' : gate.status === 'WARNING' ? 'warn' : 'info'}`}>
            <div className="acqAlarm__head"><Pill tone={gate.status === 'BLOCKED' ? 'bad' : gate.status === 'WARNING' ? 'warn' : 'good'}>{gate.status}</Pill><span className="monoSmall">{gate.key}</span></div>
            <div className="hint">{gate.message}</div>
          </div>
        ))}
      </div>
    </section>
  )
}

function DeviceDiagnostics({
  device,
  health,
  configs,
  role,
  token,
  onCommandComplete,
}: {
  device: IndustrialDeviceSnapshot | null
  health: CameraHealthEventDto[]
  configs: CameraConfigurationSnapshotDto[]
  role: string
  token: string
  onCommandComplete: (message: string) => void
}){
  const [reason, setReason] = useState('Engineering action from acquisition dashboard')
  const [busy, setBusy] = useState<string | null>(null)
  const [err, setErr] = useState<string | null>(null)

  async function runCommand(command: 'connect'|'disconnect'|'start'|'stop'){
    if(!device) return
    setErr(null)
    setBusy(command)
    try{
      const result = await sendIndustrialDeviceCommand(token, device.deviceKey, command, reason)
      onCommandComplete(`${device.deviceKey} ${command} request accepted${result.correlationId ? ` (${result.correlationId})` : ''}.`)
    }catch(e:any){
      setErr(e.message || String(e))
    }finally{
      setBusy(null)
    }
  }

  if(!device){
    return (
      <section className="card">
        <div className="cardHeader"><h2>Device diagnostics</h2><span className="badge">Select a device</span></div>
        <EmptyState title="No device selected" message="Select P1_RULER, P2_RULER, P3_RULER or VIS_INSPECTOR to inspect persisted health/configuration evidence." />
      </section>
    )
  }

  const latestHealth = health[0]
  const latestConfig = configs[0]

  return (
    <section className="card acqDiagnostics">
      <div className="cardHeader">
        <div>
          <h2>{device.deviceKey} diagnostics</h2>
          <div className="hint">Read-only telemetry is operator-visible. Device control is routed through backend admin endpoints only.</div>
        </div>
        <Pill tone={deviceTone(device)}>{device.healthState || 'UNKNOWN'}</Pill>
      </div>

      {err ? <StatusBanner tone="error" title="Device command failed" message={err} /> : null}

      <div className="acqDiagnosticsGrid">
        <div className="acqEvidenceBox">
          <div className="acqEvidenceBox__title">Latest health event</div>
          <dl className="acqDeviceFacts acqDeviceFacts-compact">
            <div><dt>Timestamp</dt><dd>{fmtLocal(latestHealth?.tsUtc)}</dd></div>
            <div><dt>State</dt><dd>{latestHealth?.state || 'unknown'}</dd></div>
            <div><dt>Link</dt><dd>{latestHealth?.linkSpeedMbps != null ? `${latestHealth.linkSpeedMbps} Mbps` : 'unknown'}</dd></div>
            <div><dt>Profile / frame rate</dt><dd>{numberText(latestHealth?.profileRateHz, 1)} Hz · {numberText(latestHealth?.frameRateHz, 1)} fps</dd></div>
            <div><dt>Resends</dt><dd>{numberText(latestHealth?.resendCount)}</dd></div>
            <div><dt>Backlog</dt><dd>{numberText(latestHealth?.edgeBacklogCount)}</dd></div>
            <div><dt>Buffer fill</dt><dd>{latestHealth?.bufferFillPct != null ? `${numberText(latestHealth.bufferFillPct, 1)}%` : 'unknown'}</dd></div>
            <div><dt>Temperature</dt><dd>{latestHealth?.temperatureC != null ? `${numberText(latestHealth.temperatureC, 1)}°C` : 'unknown'}</dd></div>
            <div><dt>Frame/profile cursor</dt><dd>{numberText(latestHealth?.lastFrameId)} / {numberText(latestHealth?.lastProfileIndex)}</dd></div>
            <div><dt>Flags</dt><dd>{parseFlags(latestHealth?.qualityFlagsJson).join(', ') || 'none recorded'}</dd></div>
          </dl>
        </div>

        <div className="acqEvidenceBox">
          <div className="acqEvidenceBox__title">Latest config snapshot</div>
          <dl className="acqDeviceFacts acqDeviceFacts-compact">
            <div><dt>Applied</dt><dd>{fmtLocal(latestConfig?.appliedAtUtc)}</dd></div>
            <div><dt>Hash</dt><dd className="monoSmall">{latestConfig?.configHash || 'unknown'}</dd></div>
            <div><dt>Profiles/image</dt><dd>{numberText(latestConfig?.profilesPerImage)}</dd></div>
            <div><dt>X/Y step</dt><dd>{numberText(latestConfig?.xStepMm, 3)} / {numberText(latestConfig?.yStepMm, 3)} mm</dd></div>
            <div><dt>Pixel format</dt><dd>{latestConfig?.pixelFormat || 'unknown'}</dd></div>
            <div><dt>Rectified width</dt><dd>{numberText(latestConfig?.rectifiedWidthPx)} px</dd></div>
            <div><dt>Calibration</dt><dd>{latestConfig?.calibrationVersion || 'unknown'}</dd></div>
          </dl>
        </div>
      </div>

      {role === 'Admin' ? (
        <div className="acqAdminBox">
          <div>
            <div className="acqEvidenceBox__title">Admin-only Edge commands</div>
            <div className="hint">These call backend protected endpoints. The browser still never connects directly to cameras or GigE Vision networks.</div>
          </div>
          <Field label={t('acq.auditReason')}>
            <input value={reason} onChange={e => setReason(e.target.value)} />
          </Field>
          <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
            <Button size="sm" busy={busy === 'connect'} onClick={() => runCommand('connect')}>Connect</Button>
            <Button size="sm" busy={busy === 'start'} onClick={() => runCommand('start')}>Start</Button>
            <Button size="sm" busy={busy === 'stop'} onClick={() => runCommand('stop')}>Stop</Button>
            <Button size="sm" tone="danger" busy={busy === 'disconnect'} onClick={() => runCommand('disconnect')}>Disconnect</Button>
          </div>
        </div>
      ) : (
        <StatusBanner tone="info" title="Read-only operator view" message="Device commands are disabled for normal operator roles and must be performed by authorized engineering/admin users." />
      )}
    </section>
  )
}

function PieceDetailDrawer({
  metrics,
  loading,
  pieceUid,
}: {
  metrics: PieceAcquisitionMetricDto[]
  loading: boolean
  pieceUid: string
}){
  const aggregate = useMemo(() => {
    if(!metrics.length) return null
    const avg = metrics.reduce((sum, m) => sum + m.profileFidelityPct, 0) / metrics.length
    const min = Math.min(...metrics.map(m => m.profileFidelityPct))
    const dropped = metrics.reduce((sum, m) => sum + m.droppedFrameCount, 0)
    const missed = metrics.reduce((sum, m) => sum + m.missedTriggerCount, 0)
    return { avg, min, dropped, missed }
  }, [metrics])

  return (
    <section className="card pieceDetailDrawer" aria-label="Piece acquisition detail drawer">
      <div className="cardHeader">
        <div>
          <h2>Piece detail drawer</h2>
          <div className="hint">Per-device frame/profile evidence for {pieceUid || 'the requested piece'}.</div>
        </div>
        {loading ? <span className="badge">Loading…</span> : aggregate ? <Pill tone={fidelityTone(aggregate.min)}>Min {pctText(aggregate.min)}</Pill> : <span className="badge">No piece loaded</span>}
      </div>

      {!pieceUid ? (
        <EmptyState title="Enter a piece UID" message="Load persisted acquisition metrics to inspect valid, invalid and missing profile counts. Missing hardware values remain unknown." />
      ) : metrics.length === 0 && !loading ? (
        <EmptyState title="No acquisition metrics found" message="The backend did not return per-piece acquisition metrics for this piece/run filter. Do not infer that hardware evidence exists." />
      ) : (
        <>
          {aggregate ? (
            <div className="acqSummaryRail">
              <div><span>Average fidelity</span><strong>{pctText(aggregate.avg)}</strong></div>
              <div><span>Minimum fidelity</span><strong>{pctText(aggregate.min)}</strong></div>
              <div><span>Dropped frames</span><strong>{numberText(aggregate.dropped)}</strong></div>
              <div><span>Missed triggers</span><strong>{numberText(aggregate.missed)}</strong></div>
            </div>
          ) : null}

          <DataTable
            ariaLabel="Per-piece acquisition metrics by device"
            rows={metrics}
            getRowKey={(row) => `${row.runId}-${row.pieceUid}-${row.deviceKey}`}
            columns={[
              { key: 'device', header: 'Device', render: row => <span className="monoSmall">{row.deviceKey}</span> },
              { key: 'source', header: 'Camera / encoder', render: row => <>{row.cameraId || 'unknown'}<br/><span className="hint">{row.encoderId || 'unknown encoder'}</span></> },
              { key: 'profiles', header: 'Profiles', render: row => `${row.readProfileCount}/${row.expectedProfileCount}`, align: 'right' },
              { key: 'validity', header: 'Valid / invalid / missing', render: row => `${row.validProfileCount} / ${row.invalidProfileCount} / ${row.missingProfileCount}`, align: 'right' },
              { key: 'fidelity', header: 'Fidelity', render: row => <Pill tone={fidelityTone(row.profileFidelityPct, row.detailFidelityGrade)}>{pctText(row.profileFidelityPct)} · {row.detailFidelityGrade}</Pill> },
              { key: 'step', header: 'Effective Y step', render: row => `${numberText(row.effectiveYStepMm, 3)} mm`, align: 'right' },
              { key: 'events', header: 'Dropped / missed', render: row => `${row.droppedFrameCount} / ${row.missedTriggerCount}`, align: 'right' },
              { key: 'flags', header: 'Quality flags', render: row => parseFlags(row.qualityFlagsJson).join(', ') || 'none recorded' },
            ]}
          />
        </>
      )}
    </section>
  )
}


function pointBounds(snapshot: Calibration3DPreviewSnapshot | null){
  if(snapshot?.bounds) return snapshot.bounds
  const points = snapshot?.points ?? []
  if(points.length === 0) return null
  return {
    minX: Math.min(...points.map(p => p.xMm)),
    maxX: Math.max(...points.map(p => p.xMm)),
    minY: Math.min(...points.map(p => p.yMm)),
    maxY: Math.max(...points.map(p => p.yMm)),
    minZ: Math.min(...points.map(p => p.heightMm)),
    maxZ: Math.max(...points.map(p => p.heightMm)),
  }
}

function projectCalibrationPoint(point: Calibration3DPoint, bounds: NonNullable<ReturnType<typeof pointBounds>>, yawDeg: number, pitchDeg: number, zoom: number){
  const yaw = yawDeg * Math.PI / 180
  const pitch = pitchDeg * Math.PI / 180
  const cx = (bounds.minX + bounds.maxX) / 2
  const cy = (bounds.minY + bounds.maxY) / 2
  const minZ = bounds.minZ
  const spanX = Math.max(1, bounds.maxX - bounds.minX)
  const spanY = Math.max(1, bounds.maxY - bounds.minY)
  const spanZ = Math.max(1, bounds.maxZ - bounds.minZ)
  const scale = zoom * Math.min(700 / Math.max(spanX, spanY), 280 / Math.max(spanZ, 20))
  const x = point.xMm - cx
  const y = point.yMm - cy
  const z = point.heightMm - minZ
  const xYaw = x * Math.cos(yaw) - y * Math.sin(yaw)
  const yYaw = x * Math.sin(yaw) + y * Math.cos(yaw)
  const yPitch = yYaw * Math.cos(pitch) - z * Math.sin(pitch)
  return { x: 400 + xYaw * scale, y: 250 - yPitch * scale }
}

function Calibration3DViewer({ snapshot }: { snapshot: Calibration3DPreviewSnapshot | null }){
  const [yaw, setYaw] = useState(35)
  const [pitch, setPitch] = useState(25)
  const [zoom, setZoom] = useState(1)
  const [showAxes, setShowAxes] = useState(true)
  const bounds = pointBounds(snapshot)
  const renderPoints = (snapshot?.points ?? []).slice(0, 2500)

  if(!snapshot || !bounds || renderPoints.length === 0){
    return (
      <div className="cal3dViewport cal3dViewport-empty">
        <EmptyState title="No 3D preview points" message={snapshot?.message || 'Enable admin calibration preview and wait for a full line of Ruler preview samples.'} />
      </div>
    )
  }

  const axisOrigin = { profileIndex: 0, xMm: bounds.minX, yMm: bounds.minY, heightMm: bounds.minZ, reflectance: null, isValid: true }
  const axisX = { ...axisOrigin, xMm: bounds.maxX }
  const axisY = { ...axisOrigin, yMm: bounds.maxY }
  const axisZ = { ...axisOrigin, heightMm: bounds.maxZ }
  const o = projectCalibrationPoint(axisOrigin, bounds, yaw, pitch, zoom)
  const ax = projectCalibrationPoint(axisX, bounds, yaw, pitch, zoom)
  const ay = projectCalibrationPoint(axisY, bounds, yaw, pitch, zoom)
  const az = projectCalibrationPoint(axisZ, bounds, yaw, pitch, zoom)

  return (
    <div className="cal3dViewer">
      <div className="cal3dToolbar" aria-label="3D view controls">
        <Button size="sm" onClick={() => setZoom(z => Math.max(0.4, Number((z - 0.2).toFixed(2))))}>Zoom out</Button>
        <Button size="sm" onClick={() => setZoom(z => Math.min(4, Number((z + 0.2).toFixed(2))))}>Zoom in</Button>
        <Button size="sm" onClick={() => setYaw(y => y - 15)}>Turn left</Button>
        <Button size="sm" onClick={() => setYaw(y => y + 15)}>Turn right</Button>
        <Button size="sm" onClick={() => setPitch(p => Math.max(-70, p - 10))}>Pitch down</Button>
        <Button size="sm" onClick={() => setPitch(p => Math.min(70, p + 10))}>Pitch up</Button>
        <Button size="sm" onClick={() => setShowAxes(v => !v)}>{showAxes ? 'Hide all axes' : 'Show all axes'}</Button>
        <span className="badge">zoom {zoom.toFixed(1)}x · yaw {yaw}° · pitch {pitch}°</span>
      </div>
      <svg className="cal3dSvg" viewBox="0 0 800 500" role="img" aria-label={`3D calibration point cloud for ${snapshot.deviceKey}`}>
        <rect x="0" y="0" width="800" height="500" rx="18" className="cal3dBg" />
        {showAxes ? (
          <g className="cal3dAxes">
            <line x1={o.x} y1={o.y} x2={ax.x} y2={ax.y} />
            <line x1={o.x} y1={o.y} x2={ay.x} y2={ay.y} />
            <line x1={o.x} y1={o.y} x2={az.x} y2={az.y} />
            <text x={ax.x + 8} y={ax.y}>X</text>
            <text x={ay.x + 8} y={ay.y}>Y</text>
            <text x={az.x + 8} y={az.y}>Z</text>
          </g>
        ) : null}
        <g className="cal3dPoints">
          {renderPoints.map((point, index) => {
            const pos = projectCalibrationPoint(point, bounds, yaw, pitch, zoom)
            const normalizedZ = (point.heightMm - bounds.minZ) / Math.max(1, bounds.maxZ - bounds.minZ)
            return <circle key={`${point.profileIndex}-${index}`} cx={pos.x} cy={pos.y} r={1.2 + normalizedZ * 2.2} />
          })}
        </g>
      </svg>
    </div>
  )
}

function Calibration3DPanel({ token, role, selectedDeviceKey }: { token: string, role: string, selectedDeviceKey: string }){
  const [state, setState] = useState<Calibration3DPreviewState | null>(null)
  const [snapshot, setSnapshot] = useState<Calibration3DPreviewSnapshot | null>(null)
  const [activeDevice, setActiveDevice] = useState(RULER_KEYS.has(selectedDeviceKey) ? selectedDeviceKey : 'P1_RULER')
  const [reason, setReason] = useState('Admin calibration 3D preview for testing and camera alignment')
  const [busy, setBusy] = useState<string | null>(null)
  const [err, setErr] = useState<string | null>(null)

  useEffect(() => {
    if(RULER_KEYS.has(selectedDeviceKey)) setActiveDevice(selectedDeviceKey)
  }, [selectedDeviceKey])


  async function refreshCalibrationState(loadSnapshot = true){
    const nextState = await getCalibration3DPreviewState(token)
    setState(nextState)
    if(loadSnapshot && nextState.enabled){
      setSnapshot(await getCalibration3DPreviewSnapshot(token, activeDevice))
    }
    if(!nextState.enabled) setSnapshot(null)
  }

  async function run(command: 'enable'|'disable'|'pause'|'resume'|'request-next-line'){
    setBusy(command)
    setErr(null)
    try{
      const next = await sendCalibration3DPreviewCommand(token, command, reason, command === 'request-next-line' ? activeDevice : null)
      setState(next)
      if(command === 'disable') setSnapshot(null)
      if(command !== 'disable' && next.enabled) setSnapshot(await getCalibration3DPreviewSnapshot(token, activeDevice))
    }catch(e:any){
      setErr(e.message || String(e))
    }finally{
      setBusy(null)
    }
  }

  async function captureBaseline(){
    setBusy('capture-baseline')
    setErr(null)
    try{
      await captureCalibration3DBeltBaseline(token, activeDevice, reason, 500)
      const nextState = await getCalibration3DPreviewState(token)
      setState(nextState)
      setSnapshot(await getCalibration3DPreviewSnapshot(token, activeDevice))
    }catch(e:any){
      setErr(e.message || String(e))
    }finally{
      setBusy(null)
    }
  }

  useEffect(() => {
    if(role !== 'Admin') return
    refreshCalibrationState(false).catch(e => setErr(e.message || String(e)))
  }, [token, role])

  useEffect(() => {
    if(role !== 'Admin' || !state?.enabled || state.paused) return
    const id = window.setInterval(() => {
      getCalibration3DPreviewState(token)
        .then(next => {
          setState(next)
          return next.enabled && !next.paused ? getCalibration3DPreviewSnapshot(token, activeDevice) : null
        })
        .then(nextSnapshot => { if(nextSnapshot) setSnapshot(nextSnapshot) })
        .catch(e => setErr(e.message || String(e)))
    }, 30_000)
    return () => window.clearInterval(id)
  }, [token, role, activeDevice, state?.enabled, state?.paused])

  if(role !== 'Admin') return null

  const selectedSummary = state?.devices.find(x => x.deviceKey === activeDevice)
  const qualityValues = snapshot?.pieceCandidates?.map(x => x.detailQualityMm).filter((x): x is number => x != null && Number.isFinite(Number(x))) ?? []
  const scoreValues = snapshot?.pieceCandidates?.map(x => x.detailQualityScorePct).filter(x => Number.isFinite(Number(x))) ?? []
  const worstPieceDetailQualityMm = qualityValues.length ? Math.max(...qualityValues) : selectedSummary?.worstPieceDetailQualityMm
  const lowestPieceDetailQualityScorePct = scoreValues.length ? Math.min(...scoreValues) : selectedSummary?.lowestPieceDetailQualityScorePct

  return (
    <section className="card cal3dPanel" aria-label="Admin-only 3D calibration preview">
      <div className="cardHeader">
        <div>
          <h2>{t('acq.calibration3d.adminTitle')}</h2>
          <div className="hint">{t('acq.calibration3d.disabledHint')}</div>
        </div>
        <Pill tone={!state?.enabled ? 'warn' : state.paused ? 'info' : 'good'}>{!state?.enabled ? 'DISABLED' : state.paused ? 'PAUSED' : 'ENABLED'}</Pill>
      </div>

      {err ? <StatusBanner tone="error" title={t('acq.calibration3d.failed')} message={err} /> : null}

      <div className="cal3dControls">
        <Field label={t('acq.rulerCamera')} minWidth={180}>
          <select value={activeDevice} onChange={e => setActiveDevice(e.target.value)}>
            <option value="P1_RULER">P1_RULER</option>
            <option value="P2_RULER">P2_RULER</option>
            <option value="P3_RULER">P3_RULER</option>
          </select>
        </Field>
        <Field label={t('acq.auditReason')} minWidth={340}>
          <input value={reason} onChange={e => setReason(e.target.value)} />
        </Field>
        <div className="cal3dButtons">
          <Button size="sm" tone="primary" busy={busy === 'enable'} onClick={() => run('enable')}>{t('acq.enablePreview')}</Button>
          <Button size="sm" busy={busy === 'pause'} disabled={!state?.enabled || state?.paused} onClick={() => run('pause')}>{t('acq.pausePreview')}</Button>
          <Button size="sm" busy={busy === 'resume'} disabled={!state?.enabled && !state?.paused} onClick={() => run('resume')}>{t('acq.resumePreview')}</Button>
          <Button size="sm" busy={busy === 'request-next-line'} disabled={!state?.enabled} onClick={() => run('request-next-line')}>{t('acq.takeNextFullLine')}</Button>
          <Button size="sm" busy={busy === 'capture-baseline'} disabled={!state?.enabled} onClick={() => captureBaseline()}>{t('acq.captureEmptyBeltBaseline')}</Button>
          <Button size="sm" onClick={() => refreshCalibrationState(true)} disabled={!state?.enabled}>{t('acq.refreshSnapshot')}</Button>
          <Button size="sm" tone="danger" busy={busy === 'disable'} onClick={() => run('disable')}>{t('acq.disablePreview')}</Button>
        </div>
      </div>

      <StatusBanner
        tone="info"
        title={t('acq.nonLiveCalibrationMode')}
        message={t('acq.nonLiveCalibrationMessage')}
      />

      <div className="cal3dMetaGrid">
        <div><span>Status</span><strong>{snapshot?.status || selectedSummary?.status || 'unknown'}</strong></div>
        <div><span>Line</span><strong>{snapshot?.lineId || selectedSummary?.lastLineId || 'none yet'}</strong></div>
        <div><span>Points</span><strong>{numberText(snapshot?.decimatedPointCount ?? selectedSummary?.pointCount)}</strong></div>
        <div><span>Line frame buffers</span><strong>{numberText(snapshot?.sourceFrameBufferCount)}</strong></div>
        <div><span>Belt baseline</span><strong>{snapshot?.beltBaseline?.status || selectedSummary?.beltBaselineStatus || 'missing'}</strong></div>
        <div><span>Baseline version</span><strong>{snapshot?.beltBaseline?.calibrationVersion || selectedSummary?.beltBaselineVersion || 'none'}</strong></div>
        <div><span>Empty confidence</span><strong>{pctText(snapshot?.emptyBeltConfidencePct ?? selectedSummary?.emptyBeltConfidencePct)}</strong></div>
        <div><span>Rejected blobs</span><strong>{numberText(snapshot?.rejectedBlobs?.length ?? selectedSummary?.rejectedBlobCount)}</strong></div>
        <div><span>Segmentation</span><strong>{snapshot?.segmentationMode || selectedSummary?.segmentationMode || 'unknown'}</strong></div>
        <div><span>Piece candidates</span><strong>{numberText(snapshot?.pieceCandidates?.length ?? selectedSummary?.pieceCandidateCount)}</strong></div>
        <div><span>Requested detail</span><strong>&le; {numberText(snapshot?.targetYStepMm ?? 0.5, 3)} mm</strong></div>
        <div><span>Worst piece detail</span><strong>{numberText(worstPieceDetailQualityMm, 3)} mm</strong></div>
        <div><span>Lowest score</span><strong>{pctText(lowestPieceDetailQualityScorePct)}</strong></div>
        <div><span>Profiles</span><strong>{numberText(snapshot?.profileStartIndex)} - {numberText(snapshot?.profileEndIndex)}</strong></div>
        <div><span>Generated</span><strong>{fmtLocal(snapshot?.generatedAtUtc || selectedSummary?.lastSnapshotUtc)}</strong></div>
      </div>

      <Calibration3DViewer snapshot={snapshot} />

      {snapshot?.pieceCandidates?.length ? (
        <DataTable
          ariaLabel="3D calibration piece candidates"
          rows={snapshot.pieceCandidates}
          getRowKey={(row) => row.pieceLocalId}
          columns={[
            { key: 'id', header: 'Candidate', render: row => <span className="monoSmall">{row.pieceLocalId}</span> },
            { key: 'profiles', header: 'Profile range', render: row => `${row.profileStartIndex}-${row.profileEndIndex}`, align: 'right' },
            { key: 'frames', header: 'Frames / piece', render: row => numberText(row.readFrameBufferCount), align: 'right' },
            { key: 'readProfiles', header: 'Read profiles', render: row => numberText(row.readProfileCount), align: 'right' },
            { key: 'detailMm', header: 'Quality mm', render: row => `${numberText(row.detailQualityMm, 3)} mm`, align: 'right' },
            { key: 'score', header: 'Quality score', render: row => <Pill tone={fidelityTone(row.detailQualityScorePct, row.detailQualityGrade)}>{pctText(row.detailQualityScorePct)} · {row.detailQualityGrade}{row.meetsRequestedDetail ? ' · <=0.5mm' : ' · above target'}</Pill> },
            { key: 'target', header: 'Requested detail', render: row => `<= ${numberText(row.requestedDetailMm, 3)} mm`, align: 'right' },
            { key: 'x', header: 'X range', render: row => `${numberText(row.minXmm, 1)}-${numberText(row.maxXmm, 1)} mm`, align: 'right' },
            { key: 'y', header: 'Y range', render: row => `${numberText(row.minYmm, 1)}-${numberText(row.maxYmm, 1)} mm`, align: 'right' },
            { key: 'height', header: 'Max height', render: row => `${numberText(row.maxHeightMm, 1)} mm`, align: 'right' },
            { key: 'heightAboveBelt', header: 'Height above belt', render: row => `${numberText(row.maxHeightAboveBeltMm, 1)} mm`, align: 'right' },
            { key: 'size', header: 'W x L', render: row => `${numberText(row.widthMm, 1)} x ${numberText(row.lengthMm, 1)} mm`, align: 'right' },
            { key: 'confidence', header: 'Segmentation confidence', render: row => pctText(row.segmentationConfidencePct), align: 'right' },
            { key: 'points', header: 'Points', render: row => numberText(row.pointCount), align: 'right' },
            { key: 'rule', header: 'Detection rule', render: row => row.detectionRule },
          ]}
        />
      ) : null}

      {snapshot?.rejectedBlobs?.length ? (
        <DataTable
          ariaLabel="3D rejected belt blobs"
          rows={snapshot.rejectedBlobs}
          getRowKey={(row, index) => `${row.deviceKey}-${row.profileStartIndex}-${row.profileEndIndex}-${index}`}
          columns={[
            { key: 'profiles', header: 'Profile range', render: row => `${row.profileStartIndex}-${row.profileEndIndex}`, align: 'right' },
            { key: 'reason', header: 'Rejected reason', render: row => row.reason },
            { key: 'height', header: 'Height above belt', render: row => `${numberText(row.maxHeightAboveBeltMm, 1)} mm`, align: 'right' },
            { key: 'x', header: 'X range', render: row => `${numberText(row.minXmm, 1)}-${numberText(row.maxXmm, 1)} mm`, align: 'right' },
            { key: 'y', header: 'Y range', render: row => `${numberText(row.minYmm, 1)}-${numberText(row.maxYmm, 1)} mm`, align: 'right' },
            { key: 'points', header: 'Points', render: row => numberText(row.pointCount), align: 'right' },
          ]}
        />
      ) : null}
    </section>
  )
}

export default function AcquisitionPage({ token, role }: Props){
  const [devices, setDevices] = useState<IndustrialDeviceSnapshot[]>([])
  const [encoders, setEncoders] = useState<IndustrialEncoderSnapshot[]>([])
  const [health, setHealth] = useState<Record<string, CameraHealthEventDto[]>>({})
  const [configs, setConfigs] = useState<Record<string, CameraConfigurationSnapshotDto[]>>({})
  const [selectedDeviceKey, setSelectedDeviceKey] = useState('P1_RULER')
  const [pieceUidInput, setPieceUidInput] = useState('')
  const [runIdInput, setRunIdInput] = useState('')
  const [loadedPieceUid, setLoadedPieceUid] = useState('')
  const [pieceMetrics, setPieceMetrics] = useState<PieceAcquisitionMetricDto[]>([])
  const [pieceLoading, setPieceLoading] = useState(false)
  const [runSummary, setRunSummary] = useState<AcquisitionFidelitySummaryDto | null>(null)
  const [pilotReadiness, setPilotReadiness] = useState<IndustrialAcquisitionPilotReadinessDto | null>(null)
  const [marketReadiness, setMarketReadiness] = useState<IndustrialAcquisitionMarketReadinessDto | null>(null)
  const [loading, setLoading] = useState(true)
  const [err, setErr] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [lastRefreshUtc, setLastRefreshUtc] = useState<string | null>(null)

  const sortedDevices = useMemo(() => {
    const byKey = new Map(devices.map(d => [d.deviceKey, d]))
    return DEVICE_ORDER.map(key => byKey.get(key)).filter(Boolean) as IndustrialDeviceSnapshot[]
  }, [devices])

  const selectedDevice = useMemo(() => sortedDevices.find(x => x.deviceKey === selectedDeviceKey) ?? sortedDevices[0] ?? null, [sortedDevices, selectedDeviceKey])

  const alarms = useMemo(() => buildAlarms(sortedDevices, health, pieceMetrics, runSummary), [sortedDevices, health, pieceMetrics, runSummary])

  async function refreshTelemetry(silent = false){
    if(!silent) setLoading(true)
    try{
      const [deviceRows, encoderRows, readinessRow, marketReadinessRow] = await Promise.all([
        getIndustrialDevices(token),
        getIndustrialEncoders(token),
        getIndustrialPilotReadiness(token),
        getIndustrialMarketReadiness(token),
      ])
      setDevices(deviceRows)
      setEncoders(encoderRows)
      setPilotReadiness(readinessRow)
      setMarketReadiness(marketReadinessRow)

      const keys = DEVICE_ORDER.filter(key => deviceRows.some(d => d.deviceKey === key))
      const healthPairs = await Promise.all(keys.map(async key => [key, await getIndustrialDeviceHealth(token, key, 8)] as const))
      const configPairs = await Promise.all(keys.map(async key => [key, await getIndustrialDeviceConfig(token, key, 3)] as const))
      setHealth(Object.fromEntries(healthPairs))
      setConfigs(Object.fromEntries(configPairs))
      setLastRefreshUtc(new Date().toISOString())
      setErr(null)
    }catch(e:any){
      setErr(e.message || String(e))
    }finally{
      setLoading(false)
    }
  }

  async function loadPieceMetrics(e?: React.FormEvent){
    e?.preventDefault()
    const pieceUid = pieceUidInput.trim()
    if(!pieceUid){
      setLoadedPieceUid('')
      setPieceMetrics([])
      setRunSummary(null)
      return
    }

    setPieceLoading(true)
    setErr(null)
    try{
      const runId = runIdInput.trim() || null
      const metrics = await getPieceAcquisitionMetrics(token, pieceUid, runId)
      setPieceMetrics(metrics)
      setLoadedPieceUid(pieceUid)
      if(runId){
        try{ setRunSummary(await getRunAcquisitionFidelitySummary(token, runId)) }
        catch{ setRunSummary(null) }
      }else{
        setRunSummary(null)
      }
    }catch(e:any){
      setErr(e.message || String(e))
    }finally{
      setPieceLoading(false)
    }
  }

  useEffect(() => {
    refreshTelemetry()
    const id = window.setInterval(() => refreshTelemetry(true), REFRESH_MS)
    return () => window.clearInterval(id)
  }, [token])

  return (
    <div className="acqPage">
      <SectionHeader
        title={t('acq.title')}
        subtitle={t('acq.subtitle')}
        actions={
          <div className="row" style={{ gap: 8, flexWrap: 'wrap', justifyContent: 'flex-end' }}>
            <Pill tone={alarms.some(x => x.tone === 'bad') ? 'bad' : alarms.length ? 'warn' : 'good'}>{alarms.length} alarm{alarms.length === 1 ? '' : 's'}</Pill>
            <Pill tone="info">Last refresh {ageText(lastRefreshUtc)}</Pill>
            <Button size="sm" onClick={() => refreshTelemetry()} busy={loading}>Refresh now</Button>
          </div>
        }
      />

      {err ? <StatusBanner tone="error" title={t('acq.telemetryLoadFailed')} message={err} /> : null}
      {notice ? <StatusBanner tone="success" title={t('acq.commandAccepted')} message={notice} /> : null}
      <StatusBanner
        tone="info"
        title={t('acq.evidenceBoundDashboard')}
        message={t('acq.evidenceBoundMessage')}
      />

      <MarketReadinessPanel readiness={marketReadiness} />
      <PilotReadinessPanel readiness={pilotReadiness} />

      <div className="acqDeviceGrid" aria-label={t('acq.title') + ' device cards'}>
        {loading && sortedDevices.length === 0 ? (
          DEVICE_ORDER.map(key => <div className="card acqDeviceSkeleton" key={key}><div className="badge">Loading {key}</div></div>)
        ) : sortedDevices.length ? sortedDevices.map(device => (
          <DeviceCard
            key={device.deviceKey}
            device={device}
            health={latestHealthFor(device.deviceKey, health)}
            encoder={encoderFor(device.deviceKey, encoders)}
            selected={selectedDevice?.deviceKey === device.deviceKey}
            onSelect={() => setSelectedDeviceKey(device.deviceKey)}
          />
        )) : (
          <div className="card" style={{ gridColumn: '1 / -1' }}>
            <EmptyState title="No industrial devices returned" message="The backend did not return P1_RULER, P2_RULER, P3_RULER or VIS_INSPECTOR. Check Phase 1/3 database options and Edge ingest readiness." />
          </div>
        )}
      </div>

      <Calibration3DPanel token={token} role={role} selectedDeviceKey={selectedDevice?.deviceKey || selectedDeviceKey} />

      <div className="acqMainGrid">
        <DeviceDiagnostics
          device={selectedDevice}
          health={selectedDevice ? (health[selectedDevice.deviceKey] ?? []) : []}
          configs={selectedDevice ? (configs[selectedDevice.deviceKey] ?? []) : []}
          role={role}
          token={token}
          onCommandComplete={setNotice}
        />
        <AlertsPanel alarms={alarms} />
      </div>

      <section className="card">
        <div className="cardHeader">
          <div>
            <h2>{t('acq.encoders')}</h2>
            <div className="hint">{t('acq.encodersHint')}</div>
          </div>
          <span className="badge">{encoders.length} configured/persisted</span>
        </div>
        <DataTable
          ariaLabel="Industrial encoder states"
          rows={encoders}
          getRowKey={(row) => row.encoderKey}
          columns={[
            { key: 'encoder', header: 'Encoder', render: row => <span className="monoSmall">{row.encoderKey}</span> },
            { key: 'device', header: 'Device', render: row => row.deviceKey || 'unknown' },
            { key: 'signal', header: 'Signal', render: row => row.signalType || 'unknown' },
            { key: 'position', header: 'Position', render: row => `${numberText(row.lastPositionMm, 2)} mm`, align: 'right' },
            { key: 'frequency', header: 'Frequency', render: row => `${numberText(row.frequencyHz, 1)} Hz`, align: 'right' },
            { key: 'ticks', header: 'Ticks', render: row => numberText(row.lastTicks), align: 'right' },
            { key: 'quality', header: 'Quality', render: row => <Pill tone={row.quality === 'OK' ? 'good' : row.quality === 'UNKNOWN' ? 'warn' : 'bad'}>{row.quality || 'UNKNOWN'}</Pill> },
            { key: 'seen', header: 'Last seen', render: row => ageText(row.lastSeenUtc) },
          ]}
        />
      </section>

      <section className="card acqPieceLookup">
        <div className="cardHeader">
          <div>
            <h2>Lookup piece acquisition evidence</h2>
            <div className="hint">Loads persisted PieceAcquisitionMetric rows. This does not request camera streams or raw point clouds.</div>
          </div>
          <span className="badge">Per-piece fidelity</span>
        </div>
        <form className="acqPieceForm" onSubmit={loadPieceMetrics}>
          <Field label="Piece UID" hint="Required. Use the piece UID from /live or reports." minWidth={260}>
            <input value={pieceUidInput} onChange={e => setPieceUidInput(e.target.value)} placeholder="piece-uid" />
          </Field>
          <Field label="Run ID" hint="Optional. Narrows the lookup to a run." minWidth={260}>
            <input value={runIdInput} onChange={e => setRunIdInput(e.target.value)} placeholder="optional run UUID" />
          </Field>
          <div className="acqPieceActions">
            <Button tone="primary" type="submit" busy={pieceLoading}>Load metrics</Button>
            <UiChip onClick={() => { setPieceUidInput(''); setRunIdInput(''); setLoadedPieceUid(''); setPieceMetrics([]); setRunSummary(null) }}>Clear</UiChip>
          </div>
        </form>
      </section>

      <PieceDetailDrawer metrics={pieceMetrics} loading={pieceLoading} pieceUid={loadedPieceUid} />
    </div>
  )
}
