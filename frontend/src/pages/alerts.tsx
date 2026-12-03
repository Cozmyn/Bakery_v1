import React, { useEffect, useMemo, useState } from 'react'
import { api } from '../components/api'
import { UiChip, Pill, Button, EmptyState, SectionHeader, SkeletonCard, StatusBanner } from '../components/ui'

type AlertItem = {
  id: string
  runId?: string | null
  type: string
  title: string
  message: string
  severity: 'Info'|'Warning'|'Critical'
  status: 'Active'|'Snoozed'|'Acknowledged'|'Closed'
  triggeredAtUtc: string
  snoozedUntilUtc?: string | null
  acknowledgedByEmail?: string | null
  acknowledgedAtUtc?: string | null
}

type AlertAction = 'refresh'|'ack'|'snooze2'|'snooze10'|'snooze30'|'close'

function fmtLocal(utc?: string | null){
  if(!utc) return '—'
  return new Date(utc).toLocaleString()
}

function describeAction(action: AlertAction){
  switch(action){
    case 'refresh': return 'Refreshing alerts…'
    case 'ack': return 'Acknowledging alert…'
    case 'snooze2':
    case 'snooze10':
    case 'snooze30': return 'Updating snooze window…'
    case 'close': return 'Closing alert…'
  }
}

export default function AlertsPage({ token, role }:{ token: string, role: string }){
  const [items, setItems] = useState<AlertItem[]>([])
  const [loading, setLoading] = useState(true)
  const [err, setErr] = useState<string | null>(null)
  const [filter, setFilter] = useState<'all'|'critical'|'warning'|'info'>('all')
  const [busyAction, setBusyAction] = useState<{ id: string | null, action: AlertAction } | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [lastUpdatedAt, setLastUpdatedAt] = useState<string | null>(null)

  async function refresh(mode: 'initial'|'manual'|'background' = 'manual'){
    if(mode === 'initial') setLoading(true)
    if(mode === 'manual') setBusyAction({ id: null, action: 'refresh' })
    try{
      const next = await api<AlertItem[]>(`/alerts/active`, token)
      setItems(next)
      setErr(null)
      setLastUpdatedAt(new Date().toISOString())
      if(mode === 'manual') setNotice('Alert feed refreshed.')
    }catch(e: any){
      setErr(e?.message || 'Failed to load alerts')
    }finally{
      if(mode === 'initial') setLoading(false)
      if(mode === 'manual') setBusyAction(null)
    }
  }

  useEffect(() => {
    refresh('initial')
    const t = setInterval(() => { refresh('background').catch(() => {}) }, 4000)
    return () => clearInterval(t)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token])

  const filtered = useMemo(() => {
    if(filter==='all') return items
    if(filter==='critical') return items.filter(x => x.severity==='Critical')
    if(filter==='warning') return items.filter(x => x.severity==='Warning')
    return items.filter(x => x.severity==='Info')
  }, [items, filter])

  async function runAction(id: string, action: AlertAction, request: () => Promise<unknown>, successMessage: string){
    setNotice(null)
    setErr(null)
    setBusyAction({ id, action })
    try{
      await request()
      setNotice(successMessage)
      await refresh('background')
    }catch(e: any){
      setErr(e?.message || 'Alert action failed')
    }finally{
      setBusyAction(null)
    }
  }

  const ack = async (id: string) => runAction(id, 'ack', () => api(`/alerts/${id}/ack`, token, { method:'POST', body: JSON.stringify({ note: null }) }), 'Alert acknowledged.')
  const snooze = async (id: string, minutes: number) => runAction(id, minutes === 2 ? 'snooze2' : minutes === 10 ? 'snooze10' : 'snooze30', () => api(`/alerts/${id}/snooze`, token, { method:'POST', body: JSON.stringify({ minutes }) }), `Alert snoozed for ${minutes} minutes.`)
  const close = async (id: string) => runAction(id, 'close', () => api(`/alerts/${id}/close`, token, { method:'POST' }), 'Alert closed.')

  const busyMessage = busyAction ? describeAction(busyAction.action) : null

  return (
    <div className="grid2">
      <div className="card">
        <SectionHeader
          title="Alert Center"
          subtitle="Persisted, operator-facing alerts with acknowledgement and snooze history."
          actions={<span className="badge">Persisted • ACK / Snooze</span>}
        />

        <div className="pageStatusStack" style={{ marginTop: 10 }}>
          {busyMessage ? (
            <StatusBanner tone="info" title={busyMessage} message={lastUpdatedAt ? `Last synced ${fmtLocal(lastUpdatedAt)}.` : 'Keeping the alert feed current while the action completes.'} busy />
          ) : null}
          {!busyMessage && notice ? (
            <StatusBanner tone="success" title={notice} message={lastUpdatedAt ? `Last synced ${fmtLocal(lastUpdatedAt)}.` : undefined} />
          ) : null}
          {err ? (
            <StatusBanner tone="error" title="Alert feed needs attention" message={err} actions={<Button tone="ghost" onClick={() => refresh('manual')}>Retry</Button>} />
          ) : null}
        </div>

        <div className="row" style={{ justifyContent:'space-between', marginTop: 10 }}>
          <div className="row">
            <Pill tone="info">Filter</Pill>
            <UiChip selected={filter==='all'} onClick={()=>setFilter('all')}>All</UiChip>
            <UiChip selected={filter==='critical'} onClick={()=>setFilter('critical')}>Critical</UiChip>
            <UiChip selected={filter==='warning'} onClick={()=>setFilter('warning')}>Warning</UiChip>
            <UiChip selected={filter==='info'} onClick={()=>setFilter('info')}>Info</UiChip>
          </div>
          <Button onClick={() => refresh('manual')} busy={busyAction?.action === 'refresh'} busyText="Refreshing…">Refresh</Button>
        </div>

        {loading ? (
          <div style={{ display:'grid', gap: 10, marginTop: 12 }}>
            <SkeletonCard lines={3} />
            <SkeletonCard lines={3} />
            <SkeletonCard lines={3} />
          </div>
        ) : filtered.length === 0 ? (
          <div style={{ marginTop: 12 }}>
            <EmptyState
              title="No active alerts"
              message="When downtime prompts, defect spikes, or growth drift conditions are triggered, they will appear here with acknowledgement and snooze controls."
              action={<Button onClick={() => refresh('manual')}>Check again</Button>}
            />
          </div>
        ) : (
          <div style={{ display:'flex', flexDirection:'column', gap: 10, marginTop: 12 }}>
            {filtered.map(a => {
              const rowBusy = busyAction?.id === a.id ? busyAction.action : null
              return (
                <div key={a.id} className="alertRow">
                  <div style={{ minWidth: 0 }}>
                    <div className="row" style={{ gap: 8, alignItems:'center', flexWrap:'wrap' }}>
                      <Pill tone={a.severity==='Critical' ? 'bad' : (a.severity==='Warning' ? 'warn' : 'info')}>{a.severity}</Pill>
                      <b style={{ fontSize: 14 }}>{a.title}</b>
                      <span className="muted" style={{ fontSize: 12 }}>{a.type}</span>
                      {a.runId && <span className="muted" style={{ fontSize: 12 }}>Run {a.runId.slice(0,8)}…</span>}
                    </div>
                    <div className="hint" style={{ marginTop: 6 }}>{a.message}</div>
                    <div className="muted" style={{ fontSize: 12, marginTop: 6 }}>
                      Triggered: {fmtLocal(a.triggeredAtUtc)}
                      {a.snoozedUntilUtc ? <span> • Snoozed until {fmtLocal(a.snoozedUntilUtc)}</span> : null}
                      {a.acknowledgedAtUtc ? <span> • ACK {fmtLocal(a.acknowledgedAtUtc)}</span> : null}
                    </div>
                  </div>

                  <div className="row" style={{ gap: 6, alignItems:'center', flexWrap:'wrap' }}>
                    <Button onClick={() => ack(a.id)} busy={rowBusy === 'ack'} busyText="ACK…">ACK</Button>
                    <Button onClick={() => snooze(a.id, 2)} busy={rowBusy === 'snooze2'} busyText="2m…">Snooze 2m</Button>
                    <Button onClick={() => snooze(a.id, 10)} busy={rowBusy === 'snooze10'} busyText="10m…">10m</Button>
                    <Button onClick={() => snooze(a.id, 30)} busy={rowBusy === 'snooze30'} busyText="30m…">30m</Button>
                    <Button tone="danger" onClick={() => close(a.id)} busy={rowBusy === 'close'} busyText="Closing…">Close</Button>
                  </div>
                </div>
              )
            })}
          </div>
        )}

        <div className="hint" style={{ marginTop: 10 }}>
          Note: VIS defect rate is <b>measured</b> when VIS emits OK/total events (camera counts all pieces). If only defect events exist, the system falls back to an <b>estimated</b> rate based on P2 expected.
        </div>
      </div>

      <div className="card">
        <SectionHeader
          title="How alerts are generated"
          subtitle="Thresholds are explicit and audit-friendly so operators understand why an alert fired."
          actions={<span className="badge">Data-limited, audit-friendly</span>}
        />
        <ul style={{ marginTop: 10, fontSize: 13, color:'var(--text)', lineHeight: 1.5 }}>
          <li><b>Downtime</b>: open mandatory downtime prompt → critical alert.</li>
          <li><b>Defect spike</b>: last full 10-min bucket defectRate ≥ max(3%, mean+2σ) using VIS measured total (preferred) or fallback P2 expected; aligned by travel-time P2→VIS.</li>
          <li><b>P2 growth drift</b>: height delta P2−P1 deviates from baseline (mean±2σ).</li>
          <li><b>Mix scrap</b>: MIX_SCRAP waste event creates a warning alert.</li>
        </ul>
        {role==='Admin' && (
          <div className="hint" style={{ marginTop: 12 }}>
            Admin can tune thresholds later (ETAPA 6+). For now they are safe defaults.
          </div>
        )}
      </div>
    </div>
  )
}
