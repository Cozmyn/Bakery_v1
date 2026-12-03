import React, { useMemo } from 'react'
import { IndustrialPieceView } from './industrialPieceView'
import { finiteMeasurement, measurementText } from './industrialPieceLayout'
import { Icon, Pill } from '../components/ui'
import type { IndustrialDeviceSnapshot, IndustrialEncoderSnapshot, PieceAcquisitionMetricDto } from '../components/api'
import type { CurrentRunResp, Product, StreamSnapshot, TelemetrySnapshot } from './live.types'
import { alertTone, clamp, elapsedSince, fmtLocal, proofTone, promptLabel } from './live.types'


function percentText(value?: number | null){
  if(value == null) return '—'
  return `${Math.round(value * 1000) / 10}%`
}

export function LiveHero({
  running,
  current,
  stream,
  products,
  selectedProduct,
  setSelectedProduct,
  role,
  busy,
  onStartRun,
  onStopRun,
  onOpenCreateBatch,
  onSimStart,
  onSimStop,
}: {
  running: boolean
  current: CurrentRunResp
  stream: StreamSnapshot
  products: Product[]
  selectedProduct: string
  setSelectedProduct: (productId: string) => void
  role: string
  busy: string | null
  onStartRun: () => void
  onStopRun: () => void
  onOpenCreateBatch: () => void
  onSimStart: () => void
  onSimStop: () => void
}){
  const activeStatus = !running ? 'Idle' : (((current as any).run.status === 'Draining' || stream.status === 'Draining') ? 'Draining' : 'Running')

  return (
    <section className={`liveHeroBand ${running ? 'is-running' : 'is-idle'}`}>
      <div className="liveHeroBand__top">
        <div className="liveHeroBand__identity">
          <div className={`liveHeroBand__signal ${running ? 'is-active' : ''}`} aria-hidden="true">
            <span />
          </div>
          <div className="liveHeroBand__copy">
            <div className="liveHeroBand__eyebrow">Live production</div>
            <div className="liveHeroBand__title">
              {running ? `${(current as any).run.product.code} • ${(current as any).run.product.name}` : 'No active run'}
            </div>
            <div className="liveHeroBand__meta">
              <Pill tone={running ? 'good' : 'neutral'}>{activeStatus}</Pill>
              {running ? (
                <>
                  <span>Started {fmtLocal((current as any).run.startUtc)}</span>
                  <span>Run {String((current as any).run.runId).slice(0, 8)}…</span>
                  <span>Elapsed {elapsedSince((current as any).run.startUtc)}</span>
                </>
              ) : (
                <span>Select a product to begin a new production run.</span>
              )}
            </div>
          </div>
        </div>

        <div className="actions liveHeroBand__actions">
          <label className="srOnly" htmlFor="live-product-select">Product</label>
          <select id="live-product-select" value={selectedProduct} onChange={e => setSelectedProduct(e.target.value)} aria-label="Select product for new run">
            {products.map(p => <option key={p.id} value={p.id}>{p.code} — {p.name}</option>)}
          </select>

          <button className="primary" disabled={busy!==null || running} onClick={onStartRun}><Icon name="bolt" /> Start Run</button>
          <button className="danger" disabled={busy!==null || !running} onClick={onStopRun}>End Production</button>
          <button disabled={busy!==null || !running} onClick={onOpenCreateBatch}>+ Batch</button>

          {role === 'Admin' && (
            <>
              <button disabled={busy!==null} onClick={onSimStart}>Sim Start</button>
              <button disabled={busy!==null} onClick={onSimStop}>Sim Stop</button>
            </>
          )}
        </div>
      </div>

      <div className="liveHeroBand__statusRow">
        {running && ((current as any).run.status === 'Draining' || stream.status === 'Draining') && (
          <Pill tone="info">Draining WIP</Pill>
        )}
        {running && ((current as any).run.productionEndUtc || stream.productionEndUtc) && (
          <span className="liveHeroBand__statusNote">Production ended {fmtLocal((current as any).run.productionEndUtc || stream.productionEndUtc)}</span>
        )}
        {running && (current as any).run.greyZoneEndUtc && (
          <Pill tone="warn">Grey zone until {fmtLocal((current as any).run.greyZoneEndUtc)}</Pill>
        )}
      </div>
    </section>
  )
}

export function LiveKpiRail({
  defects,
  batches,
  promptsCount,
  alertsCount,
  defectRate,
}: {
  defects: number
  batches: number
  promptsCount: number
  alertsCount: number
  defectRate?: number | null
}){
  return (
    <section className="liveKpiRail">
      <div className={`liveKpiCard ${defects > 0 ? 'is-warn' : ''}`}>
        <div className="liveKpiCard__label">VIS defects</div>
        <div className="liveKpiCard__value tabular">{defects}</div>
        <div className="liveKpiCard__sub">{defectRate != null ? `${percentText(defectRate)} rate` : 'Live window'}</div>
      </div>
      <div className="liveKpiCard">
        <div className="liveKpiCard__label">Batches</div>
        <div className="liveKpiCard__value tabular">{batches}</div>
        <div className="liveKpiCard__sub">Current run batch count</div>
      </div>
      <div className={`liveKpiCard ${promptsCount > 0 ? 'is-critical' : ''}`}>
        <div className="liveKpiCard__label">Prompts open</div>
        <div className="liveKpiCard__value tabular">{promptsCount}</div>
        <div className="liveKpiCard__sub">Mandatory operator actions</div>
      </div>
      <div className={`liveKpiCard ${alertsCount > 0 ? 'is-critical' : ''}`}>
        <div className="liveKpiCard__label">Alerts</div>
        <div className="liveKpiCard__value tabular">{alertsCount}</div>
        <div className="liveKpiCard__sub">Persisted live line alerts</div>
      </div>
    </section>
  )
}

export function LiveAttentionZone({
  alerts,
  primaryPrompt,
  attentionCount,
  onOpenPrompt,
  onAckAlert,
  onSnoozeAlert,
  onCloseAlert,
}: {
  alerts: any[]
  primaryPrompt: any
  attentionCount: number
  onOpenPrompt: (prompt: any) => void
  onAckAlert: (id: string) => void
  onSnoozeAlert: (id: string, minutes: number) => void
  onCloseAlert: (id: string) => void
}){
  return (
    <section className={`liveAttentionZone ${attentionCount > 0 ? 'is-active' : ''}`}>
      <div className="liveAttentionZone__header">
        <div className="liveAttentionZone__title">Critical zone</div>
        <div className="liveAttentionZone__count">{attentionCount > 0 ? `${attentionCount} item${attentionCount === 1 ? '' : 's'} need attention` : 'No active prompts or alerts'}</div>
      </div>
      <div className="liveAttentionZone__body">
        <div className="liveAttentionPrompt">
          <div className="liveSectionLabel">Prompt priority</div>
          {primaryPrompt ? (
            <>
              <div className="liveAttentionPrompt__title">{promptLabel(primaryPrompt.type)}</div>
              <div className="liveAttentionPrompt__text">Mandatory prompts stay in the current workflow. Reopen the active prompt here if the operator needs it again.</div>
              <button className="btn" onClick={() => onOpenPrompt(primaryPrompt)}>Open active prompt</button>
            </>
          ) : (
            <div className="liveAttentionPrompt__empty">No mandatory prompt is waiting right now.</div>
          )}
        </div>

        <div className="liveAttentionAlerts">
          <div className="liveSectionLabel">Latest alerts</div>
          {alerts.length === 0 ? (
            <div className="liveAttentionPrompt__empty">No active alerts.</div>
          ) : (
            <div className="liveAttentionAlerts__list">
              {alerts.map((a:any) => (
                <div key={a.id} className={`liveAlertRow liveAlertRow--${alertTone(a.severity)}`}>
                  <div className="liveAlertRow__copy">
                    <div className="liveAlertRow__title">
                      <Pill tone={alertTone(a.severity)}>{a.severity}</Pill>
                      <b>{a.title}</b>
                    </div>
                    <div className="hint">{a.message}</div>
                  </div>
                  <div className="row liveAlertRow__actions">
                    <button className="btn" onClick={() => onAckAlert(a.id)}>ACK</button>
                    <button className="btn" onClick={() => onSnoozeAlert(a.id, 10)}>Snooze 10m</button>
                    <button className="btn danger" onClick={() => onCloseAlert(a.id)}>Close</button>
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      </div>
    </section>
  )
}

export function LiveBatchPanel({
  running,
  batches,
  onOpenEditBatch,
  onOpenMixSheet,
  onOpenDiscard,
}: {
  running: boolean
  batches: any[]
  onOpenEditBatch: (batch: any) => void
  onOpenMixSheet: (batch: any) => void
  onOpenDiscard: (batchId: string) => void
}){
  return (
    <section className="card liveBatchPanel">
      <div className="cardHeader">
        <h2>Batches</h2>
        <span className="badge">MixedAt + AddedToLine + Proofing</span>
      </div>
      {!running ? (
        <div className="liveBatchEmpty">Start a run to manage batches.</div>
      ) : batches.length === 0 ? (
        <div className="liveBatchEmpty">No batches added yet for this run.</div>
      ) : (
        <div className="liveBatchList">
          {batches.map((b:any) => (
            <div key={b.id} className={`liveBatchRow ${b.disposition != null ? 'is-discarded' : ''}`}>
              <div className="liveBatchRow__head">
                <div className="liveBatchRow__number">Batch #{b.batchNumber}</div>
                <div className="row" style={{ gap: 8 }}>
                  {b.proofingActualMinutes != null && (
                    <Pill tone={proofTone(b.proofingActualMinutes)}>{b.proofingActualMinutes}m proof</Pill>
                  )}
                  {b.disposition != null && <Pill tone="bad">Discarded</Pill>}
                </div>
              </div>
              <div className="liveBatchRow__stats">
                <div className="liveBatchStat">
                  <span>Mixed</span>
                  <strong>{fmtLocal(b.mixedAtUtc)}</strong>
                </div>
                <div className="liveBatchStat">
                  <span>Added</span>
                  <strong>{fmtLocal(b.addedToLineAtUtc)}</strong>
                </div>
                <div className="liveBatchStat">
                  <span>Proof</span>
                  <strong>{b.proofingActualMinutes != null ? `${b.proofingActualMinutes} min` : '—'}</strong>
                </div>
              </div>
              <div className="actions liveBatchRow__actions">
                <button onClick={() => onOpenEditBatch(b)}>Edit</button>
                <button onClick={() => onOpenMixSheet(b)}>Recipe</button>
                {b.disposition == null && (
                  <button className="danger" onClick={() => onOpenDiscard(b.id)}>Discard</button>
                )}
              </div>
            </div>
          ))}
        </div>
      )}
    </section>
  )
}



function numberText(value?: number | null, decimals = 1, suffix = ''){
  if(value == null || !Number.isFinite(Number(value))) return '—'
  return `${Number(value).toFixed(decimals)}${suffix}`
}

const processMetricCards = [
  { field:'prooferTemperatureC', icon:'🌡️', label:'Proofer temp', unit:'°C', decimals:1 },
  { field:'prooferTimeMinutes', icon:'⏱️', label:'Proofer time', unit:' min', decimals:0 },
  { field:'lineSpeedMps', icon:'↔️', label:'Line speed', unit:' m/s', decimals:2 },
  { field:'productsPerHour', icon:'📦', label:'Products/hour', unit:'/h', decimals:0 },
  { field:'ovenZone1TemperatureC', icon:'🔥', label:'Oven zone 1', unit:'°C', decimals:1 },
  { field:'ovenZone2TemperatureC', icon:'🔥', label:'Oven zone 2', unit:'°C', decimals:1 },
  { field:'ovenZone3TemperatureC', icon:'🔥', label:'Oven zone 3', unit:'°C', decimals:1 },
  { field:'ovenZone4TemperatureC', icon:'🔥', label:'Oven zone 4', unit:'°C', decimals:1 },
  { field:'coolerTemperatureC', icon:'❄️', label:'Cooler temp', unit:'°C', decimals:1 },
  { field:'freezerTemperatureC', icon:'🧊', label:'Freezer temp', unit:'°C', decimals:1 },
  { field:'ambientTemperatureC', icon:'🌡️', label:'Ambient temp', unit:'°C', decimals:1 },
  { field:'ambientHumidityPct', icon:'💧', label:'Ambient humidity', unit:'%', decimals:1 },
]

export function ProcessPackagingPanel({
  telemetry,
}: {
  telemetry: TelemetrySnapshot
}){
  const process = telemetry.running ? (telemetry.telemetry ?? null) : null
  const packaging = telemetry.running ? (telemetry.packaging ?? null) : null
  const lastLoad = packaging?.lastLoad ?? null

  return (
    <section className="card liveProcessPanel">
      <div className="cardHeader liveProcessPanel__header">
        <div>
          <h2>Process & packaging cockpit</h2>
          <div className="hint">Read-only live values from simulator/devices, including ambient temperature and humidity when provided. Manual setpoints and limits are maintained per product in Master Data.</div>
        </div>
        <div className="badges">
          <span className="badge">Industrial telemetry</span>
          <span className="badge">Last 20 boxes</span>
        </div>
      </div>

      <div className="liveProcessGrid" aria-label="Current process telemetry">
        {processMetricCards.map(card => (
          <div className="liveProcessMetric" key={card.field}>
            <div className="liveProcessMetricIcon" aria-hidden="true">{card.icon}</div>
            <div className="liveProcessMetricCopy">
              <div className="liveProcessMetricLabel">{card.label}</div>
              <div className="liveProcessMetricValue tabular">{numberText((process as any)?.[card.field], card.decimals, card.unit)}</div>
            </div>
          </div>
        ))}
      </div>

      <div className="livePackagingStrip">
        <div className="livePackagingCard">
          <div className="liveProcessMetricIcon" aria-hidden="true">🤖</div>
          <div>
            <div className="liveProcessMetricLabel">Last packaging load</div>
            <div className="liveProcessMetricValue tabular">{lastLoad?.productsInBox ?? '—'} / {lastLoad?.targetProductsInBox ?? '—'} pcs</div>
            <div className="hint">{lastLoad?.tsUtc ? `Received ${fmtLocal(lastLoad.tsUtc)}` : 'Waiting for box message'}</div>
          </div>
        </div>
        <div className="livePackagingCard">
          <div className="liveProcessMetricIcon" aria-hidden="true">📊</div>
          <div>
            <div className="liveProcessMetricLabel">Avg products / box</div>
            <div className="liveProcessMetricValue tabular">{numberText(packaging?.avgProductsLast20, 1, ' pcs')}</div>
            <div className="hint">Sample: {packaging?.loadSampleCount ?? 0} of last 20 boxes</div>
          </div>
        </div>
        <div className="livePackagingCard">
          <div className="liveProcessMetricIcon" aria-hidden="true">⚖️</div>
          <div>
            <div className="liveProcessMetricLabel">Avg box weight</div>
            <div className="liveProcessMetricValue tabular">{numberText(packaging?.avgWeightLast20G, 0, ' g')}</div>
            <div className="hint">Sample: {packaging?.weightSampleCount ?? 0} of last 20 weights</div>
          </div>
        </div>
      </div>

    </section>
  )
}

export function PointPanel({ title, badge, secondaryBadge, items, mode }:{
  title: string
  badge: string
  secondaryBadge?: string
  items: any[]
  mode: 'row'|'flow'
}){
  return (
    <div className="card">
      <div className="cardHeader">
        <h2>{title}</h2>
        <div className="badges">
          <span className="badge">{badge}</span>
          {secondaryBadge && <span className="badge">{secondaryBadge}</span>}
        </div>
      </div>
      <IndustrialPieceView point={title} items={items} mode={mode} />
      <PieceTiles items={items} mode={mode} />
    </div>
  )
}

export function VisionPanel({
  stream,
  defects,
  defectTypes,
  renderImage,
}: {
  stream: StreamSnapshot
  defects: any[]
  defectTypes: Record<string, { label: string, category: string, severity: number }>
  renderImage: (imageTokenId?: string | null) => React.ReactNode
}){
  return (
    <div className="card">
      <div className="cardHeader"><h2>VIS — Defects (live only)</h2><div className="badges"><span className="badge">No image storage</span><span className="badge">Latest 16 • 4 rows max</span></div></div>
      <div className="row" style={{ justifyContent:'space-between', marginBottom: 10 }}>
        <div className="row" style={{ gap: 8, flexWrap:'wrap' }}>
          <Pill tone="info">Total: {stream.vis?.total ?? '—'}</Pill>
          <Pill tone="bad">Defects: {stream.vis?.defects ?? defects.length}</Pill>
          <Pill tone="good">Good: {stream.vis?.good ?? '—'}</Pill>
          <Pill tone="neutral">Defect rate: {stream.vis ? percentText(stream.vis.defectRate) : 'Estimated'}</Pill>
        </div>
        <div style={{ fontSize: 12, color:'var(--muted)' }}>Window: last 10 minutes</div>
      </div>
      <div className="defects">
        {defects.map((d:any) => (
          <div className="defectItem" key={d.id}>
            {renderImage(d.imageTokenId)}
            <div className="defectMeta">
              <div className="t">
                {(defectTypes[d.defectType]?.label ?? d.defectType)}
                <span className="pill pill-info" style={{ marginLeft: 8, padding: '2px 8px' }}>
                  {defectTypes[d.defectType]?.category ?? 'OTHER'}
                </span>
              </div>
              <div className="s">{fmtLocal(d.tsUtc)}</div>
              <div className="s">conf: {Number(d.confidence).toFixed(2)}</div>
            </div>
          </div>
        ))}
      </div>
    </div>
  )
}

export function PieceTiles({ items, mode }:{ items:any[], mode:'row'|'flow' }){
  const maxH = useMemo(() => {
    const hs = items.map(x => finiteMeasurement(x.heightMm)).filter((n): n is number => n !== null && n > 0)
    return hs.length ? Math.max(...hs) : 1
  }, [items])

  if(!items.length) return <div style={{ color:'var(--muted)', fontSize: 12 }}>No data yet.</div>

  // Show every measurement provided by the existing snapshot, including rows >6 and P3 >21.
  const display = items

  return (
    <div className="tiles">
      {display.map((x:any, i:number) => {
        const volume = finiteMeasurement(x.volumeMm3)
        const volL = volume === null ? null : volume / 1_000_000
        const h = finiteMeasurement(x.heightMm)
        const barPct = h === null ? 0 : clamp((h / maxH) * 100, 8, 100)
        return (
          <div className="tile" key={`${x.pieceUid ?? 'sample'}:${i}`}>
            <div className="tileTop">
              <span>{x.rowIndex != null ? `Row ${x.rowIndex}` : 'Flow'}</span>
              <span className="posBadge">{x.posInRow != null ? `L→R #${x.posInRow}` : ''}</span>
            </div>
            <div className="tileBox">
              <div className="tileBar" style={{ height: `${barPct}%` }} />
            </div>
            <div className="tileMeta">
              <div><strong>{measurementText(volL,3)} L</strong> <span className="m">vol</span></div>
              <div className="m">W {measurementText(x.widthMm)} • L {measurementText(x.lengthMm)} • H {measurementText(x.heightMm)} mm</div>
              <div className="m">Est {measurementText(x.estimatedWeightG)} g ({x.weightConfidence ?? '—'})</div>
              {x.doughTemperatureC != null ? <div className="m">Dough temp {measurementText(x.doughTemperatureC)}°C</div> : null}
            </div>
          </div>
        )
      })}
    </div>
  )
}

const ACQ_DEVICE_ORDER = ['P1_RULER', 'P2_RULER', 'P3_RULER', 'VIS_INSPECTOR']

function acqNumberText(value: unknown, digits = 0){
  if(value == null || value === '') return 'unknown'
  const parsed = Number(value)
  if(!Number.isFinite(parsed)) return 'unknown'
  return parsed.toLocaleString(undefined, { maximumFractionDigits: digits, minimumFractionDigits: digits })
}

function acqPctText(value: unknown){
  if(value == null || value === '') return 'unknown'
  const parsed = Number(value)
  if(!Number.isFinite(parsed)) return 'unknown'
  return `${parsed.toFixed(2)}%`
}

function acqFidelityTone(value?: number | null, grade?: string | null): 'good'|'warn'|'bad'|'neutral'{
  if(grade && grade.toUpperCase() === 'FAIL') return 'bad'
  if(value == null) return 'neutral'
  if(value < 90) return 'bad'
  if(value < 95) return 'warn'
  return 'good'
}

function acqSourceTone(isRealHardware?: boolean): 'good'|'warn'{
  return isRealHardware ? 'good' : 'warn'
}

function acqCameraId(device: IndustrialDeviceSnapshot, metric?: PieceAcquisitionMetricDto){
  return metric?.cameraId || device.serialNumber || device.macAddress || 'unknown camera'
}

function acqEncoderId(deviceKey: string, encoders: IndustrialEncoderSnapshot[], metric?: PieceAcquisitionMetricDto){
  return metric?.encoderId || encoders.find(x => x.deviceKey === deviceKey)?.encoderKey || 'unknown encoder'
}

export function AcquisitionSourceStrip({
  devices,
  encoders,
  metricsByDevice,
}: {
  devices: IndustrialDeviceSnapshot[]
  encoders: IndustrialEncoderSnapshot[]
  metricsByDevice: Record<string, PieceAcquisitionMetricDto | undefined>
}){
  const byDevice = new Map(devices.map(device => [device.deviceKey, device]))
  const visible = ACQ_DEVICE_ORDER.map(key => byDevice.get(key)).filter(Boolean) as IndustrialDeviceSnapshot[]

  if(visible.length === 0){
    return (
      <section className="acqLiveStrip" aria-label="Industrial acquisition source indicators">
        {ACQ_DEVICE_ORDER.map(key => (
          <div className="acqLiveSourceCard" key={key}>
            <div className="acqLiveSourceCard__top">
              <div className="acqLiveSourceCard__key">{key}</div>
              <Pill tone="warn">Unknown</Pill>
            </div>
            <div className="hint">No backend acquisition evidence returned yet. The UI is not connecting directly to camera hardware.</div>
          </div>
        ))}
      </section>
    )
  }

  return (
    <section className="acqLiveStrip" aria-label="Industrial acquisition source indicators">
      {visible.map(device => {
        const metric = metricsByDevice[device.deviceKey]
        const fidelity = metric?.profileFidelityPct ?? device.lastPieceFidelityPct
        const grade = metric?.detailFidelityGrade ?? device.detailFidelityGrade
        return (
          <div className="acqLiveSourceCard" key={device.deviceKey}>
            <div className="acqLiveSourceCard__top">
              <div className="acqLiveSourceCard__key">{device.deviceKey}</div>
              <Pill tone={acqSourceTone(device.isRealHardware)}>{device.isRealHardware ? 'Real' : 'Simulator/unknown'}</Pill>
            </div>
            <div className="row" style={{ gap: 6, marginBottom: 8, flexWrap: 'wrap' }}>
              <Pill tone={acqFidelityTone(fidelity, grade)}>Fidelity {acqPctText(fidelity)} {grade ? `· ${grade}` : ''}</Pill>
              <Pill tone={device.healthState === 'RUNNING' || device.healthState === 'CONNECTED' ? 'good' : device.healthState === 'FAULTED' ? 'bad' : 'warn'}>{device.healthState || 'UNKNOWN'}</Pill>
            </div>
            <div className="acqLiveSourceFacts">
              <div><span>CameraId</span><span>{acqCameraId(device, metric)}</span></div>
              <div><span>EncoderId</span><span>{acqEncoderId(device.deviceKey, encoders, metric)}</span></div>
              <div><span>Profiles</span><span>{metric ? `${metric.readProfileCount}/${metric.expectedProfileCount}` : `${acqNumberText(device.readProfileCount)}/unknown`}</span></div>
              <div><span>Buffers</span><span>{acqNumberText(metric?.readFrameBufferCount ?? device.readFrameBufferCount)}</span></div>
              <div><span>Dropped/missed</span><span>{acqNumberText(metric?.droppedFrameCount ?? device.droppedFrameCount)} / {acqNumberText(metric?.missedTriggerCount ?? device.missedTriggerCount)}</span></div>
            </div>
          </div>
        )
      })}
    </section>
  )
}
