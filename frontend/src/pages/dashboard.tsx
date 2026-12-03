import React, { useEffect, useMemo, useState } from 'react'
import { api } from '../components/api'
import { Button, EmptyState, Pill, SkeletonCard, StatusBanner } from '../components/ui'

type LiveSummary = {
  running: boolean
  generatedAtUtc: string
  run?: { runId: string, status: string, startUtc: string, productionEndUtc?: string | null, product: { productId: string, code: string, name: string } }
  currentShift?: { shiftStartUtc: string, shiftEndUtc: string }
  shiftOee?: number
  activeAlertsBySeverity?: { severity: string, count: number }[]
  topDefect?: { code: string, count: number } | null
  defectRate?: number
  defectTotal?: number
  visTotal?: number
  giveawayKg?: number
  packaging?: { avgWeightLast20G?: number | null, weightSampleCount: number }
  lastTelemetry?: any
  lineStatus?: string
}

type KpiTone = 'info'|'good'|'warn'|'bad'|'neutral'

type DashboardSignal = {
  tone: KpiTone
  title: string
  value: React.ReactNode
  detail: string
  action: string
}

function pct(value: number, digits = 1){
  return `${(value * 100).toFixed(digits)}%`
}

function Kpi({ label, value, hint, tone = 'info' }:{ label: string, value: React.ReactNode, hint?: string, tone?: KpiTone }){
  return (
    <div className={`dashboardKpi dashboardKpi-${tone}`}>
      <div className="miniLabel">{label}</div>
      <div className="miniValue dashboardKpiValue">{value}</div>
      {hint && <div className="miniSub">{hint}</div>}
      <div className="dashboardKpiBadge"><Pill tone={tone}>{tone.toUpperCase()}</Pill></div>
    </div>
  )
}

function buildDashboardSignals(summary: LiveSummary): DashboardSignal[]{
  const alertTotal = (summary.activeAlertsBySeverity ?? []).reduce((sum, item) => sum + item.count, 0)
  const oee = Number(summary.shiftOee ?? 0)
  const defectRate = Number(summary.defectRate ?? 0)
  const giveawayKg = Number(summary.giveawayKg ?? 0)
  const sampleCount = Number(summary.packaging?.weightSampleCount ?? 0)

  if(!summary.running){
    return [{
      tone: 'warn',
      title: 'No active run',
      value: 'Line idle',
      detail: 'The dashboard is waiting for a production run before showing live priorities.',
      action: 'Start or select a run in Live Cockpit when production begins.',
    }]
  }

  const signals: DashboardSignal[] = []

  signals.push({
    tone: oee >= 0.85 ? 'good' : oee >= 0.65 ? 'warn' : 'bad',
    title: 'Shift OEE focus',
    value: pct(oee),
    detail: oee >= 0.85 ? 'Shift is above the operating guide.' : 'OEE is below the operating guide and needs the first-loss review.',
    action: oee >= 0.85 ? 'Keep monitoring defect and giveaway drift.' : 'Open OEE or Reports to separate availability, performance, and quality loss.',
  })

  signals.push({
    tone: alertTotal === 0 ? 'good' : 'warn',
    title: 'Alert workload',
    value: alertTotal,
    detail: (summary.activeAlertsBySeverity ?? []).map(x => `${x.severity}: ${x.count}`).join(' · ') || 'No active alerts.',
    action: alertTotal === 0 ? 'No immediate acknowledgement needed.' : 'Open Alerts and acknowledge or snooze the highest severity items first.',
  })

  signals.push({
    tone: defectRate <= 0.02 ? 'good' : defectRate <= 0.05 ? 'warn' : 'bad',
    title: 'Quality signal',
    value: pct(defectRate),
    detail: summary.topDefect ? `Top defect ${summary.topDefect.code} with ${summary.topDefect.count} occurrences.` : 'No dominant defect returned.',
    action: defectRate <= 0.02 ? 'Keep current quality checks.' : 'Use Pareto and Explain why to inspect defect mode, speed, and recent stops.',
  })

  signals.push({
    tone: giveawayKg > 0 ? 'warn' : 'good',
    title: 'Packaging signal',
    value: `${giveawayKg.toFixed(3)} kg`,
    detail: sampleCount > 0 ? `${sampleCount} recent packaging samples.` : 'No recent packaging samples returned.',
    action: giveawayKg > 0 ? 'Check recent average weight and underweight/giveaway trend.' : 'No giveaway recorded in the live summary.',
  })

  return signals
}

export default function DashboardPage({ token }:{ token: string, role: string }){
  const [summary, setSummary] = useState<LiveSummary | null>(null)
  const [err, setErr] = useState<string | null>(null)

  async function load(){
    try{
      const response = await api<LiveSummary>('/live/summary', token)
      setSummary(response)
      setErr(null)
    }catch(error:any){
      setErr(error?.message || 'Failed to load dashboard')
    }
  }

  useEffect(() => {
    let alive = true
    const tick = async () => { if(alive) await load() }
    tick()
    const id = window.setInterval(tick, 30000)
    return () => { alive = false; window.clearInterval(id) }
  }, [token])

  const alertTotal = (summary?.activeAlertsBySeverity ?? []).reduce((sum, item) => sum + item.count, 0)
  const oee = summary?.shiftOee ?? 0
  const defectRate = summary?.defectRate ?? 0
  const dashboardSignals = useMemo(() => summary ? buildDashboardSignals(summary) : [], [summary])
  const primarySignal = dashboardSignals.find(signal => signal.tone === 'bad') ?? dashboardSignals.find(signal => signal.tone === 'warn') ?? dashboardSignals[0]

  return <div className="dashboardPage">
    {err && <StatusBanner tone="error" title="Management dashboard unavailable" message={err} actions={<Button tone="ghost" onClick={load}>Retry</Button>} />}
    {!summary && !err && <div className="grid2"><SkeletonCard lines={5}/><SkeletonCard lines={5}/></div>}
    {summary && <>
      <div className={`dashboardHero dashboardHero-${summary.running ? 'running' : 'idle'}`}>
        <div className="dashboardHeroMain">
          <div className="dashboardEyebrow">Management dashboard</div>
          <h2>{summary.running ? 'Live production is running' : 'No active production run'}</h2>
          <div className="dashboardHeroText">
            {summary.run ? <><b>{summary.run.product.code}</b> — {summary.run.product.name} · started {new Date(summary.run.startUtc).toLocaleString()}</> : 'Start a run in Live Cockpit to activate live production KPIs.'}
          </div>
          {primarySignal && (
            <div className="dashboardNextAction">
              <span>Recommended focus</span>
              <b>{primarySignal.action}</b>
            </div>
          )}
        </div>
        <div className="dashboardHeroSide">
          <Pill tone={summary.running ? 'good' : 'warn'}>{summary.running ? 'RUNNING' : 'NO ACTIVE RUN'}</Pill>
          <div className="muted">Auto-refresh: 30s</div>
          <div className="muted">Updated {new Date(summary.generatedAtUtc).toLocaleTimeString()}</div>
        </div>
      </div>

      <div className="grid3 dashboardKpiGrid">
        <Kpi label="Current shift OEE" value={oee.toFixed(3)} hint={summary.currentShift ? `${new Date(summary.currentShift.shiftStartUtc).toLocaleTimeString()}-${new Date(summary.currentShift.shiftEndUtc).toLocaleTimeString()}` : 'No active shift'} tone={oee >= 0.85 ? 'good' : oee >= 0.65 ? 'warn' : 'bad'} />
        <Kpi label="Active alerts" value={alertTotal} hint={(summary.activeAlertsBySeverity ?? []).map(x => `${x.severity}: ${x.count}`).join(' · ') || 'No open alerts'} tone={alertTotal === 0 ? 'good' : 'warn'} />
        <Kpi label="Top defect" value={summary.topDefect?.code ?? '-'} hint={summary.topDefect ? `${summary.topDefect.count} this shift` : 'No defect spike'} tone={summary.topDefect ? 'warn' : 'good'} />
        <Kpi label="Defect rate" value={pct(defectRate)} hint={`${summary.defectTotal ?? 0}/${summary.visTotal ?? 0} VIS inspections`} tone={defectRate <= 0.02 ? 'good' : defectRate <= 0.05 ? 'warn' : 'bad'} />
        <Kpi label="Giveaway" value={`${Number(summary.giveawayKg ?? 0).toFixed(3)} kg`} hint="Current shift estimate" tone={(summary.giveawayKg ?? 0) === 0 ? 'good' : 'warn'} />
        <Kpi label="Packaging avg" value={summary.packaging?.avgWeightLast20G != null ? `${summary.packaging.avgWeightLast20G} g` : '-'} hint={`${summary.packaging?.weightSampleCount ?? 0} recent samples`} tone="info" />
      </div>

      <div className="card dashboardSignalCard">
        <div className="cardHeader">
          <div>
            <h2>Decision signals</h2>
            <div className="hint">Plain-language guidance generated from the live summary endpoint.</div>
          </div>
          <Pill tone="info">Read-only</Pill>
        </div>
        {dashboardSignals.length === 0 ? (
          <EmptyState title="No live signals" message="No live signals are available yet." />
        ) : (
          <div className="dashboardSignalGrid">
            {dashboardSignals.map(signal => (
              <div key={signal.title} className={`decisionCard decisionCard-${signal.tone}`}>
                <div className="decisionCardTitle">{signal.title}</div>
                <div className="decisionCardValue">{signal.value}</div>
                <div className="decisionCardMeta">{signal.detail}</div>
                <div className="decisionCardBody"><b>Next:</b> {signal.action}</div>
              </div>
            ))}
          </div>
        )}
      </div>

      <div className="card" style={{ marginTop: 14 }}>
        <div className="cardTitle">Last telemetry</div>
        <div className="grid3" style={{ marginTop: 12 }}>
          <div className="mini"><div className="miniLabel">Line speed</div><div className="miniValue">{summary.lastTelemetry?.lineSpeedMps ?? '-'}</div><div className="miniSub">m/s</div></div>
          <div className="mini"><div className="miniLabel">Products/hour</div><div className="miniValue">{summary.lastTelemetry?.productsPerHour ?? '-'}</div><div className="miniSub">current sensor</div></div>
          <div className="mini"><div className="miniLabel">Oven zones</div><div className="miniValue" style={{ fontSize: 16 }}>{[summary.lastTelemetry?.ovenZone1TemperatureC, summary.lastTelemetry?.ovenZone2TemperatureC, summary.lastTelemetry?.ovenZone3TemperatureC, summary.lastTelemetry?.ovenZone4TemperatureC].filter(x => x != null).join(' / ') || '-'}</div><div className="miniSub">°C</div></div>
        </div>
      </div>
    </>}
  </div>
}
