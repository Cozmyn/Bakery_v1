import React, { Suspense, lazy, useEffect, useMemo, useRef, useState } from 'react'
import { api, apiArray, apiBase, getIndustrialDevices, getIndustrialEncoders, getPieceAcquisitionMetrics, type IndustrialDeviceSnapshot, type IndustrialEncoderSnapshot, type PieceAcquisitionMetricDto } from '../components/api'
import { Button, DeferredRender, SkeletonCard, UiChip, Modal, Pill, StatusBanner } from '../components/ui'
import type { CurrentRunResp, PointResp, Product, Reason, StreamSnapshot, ProcessTelemetry, TelemetrySnapshot } from './live.types'
import { fmtLocal, promptLabel, toUtcISOString } from './live.types'
import { AcquisitionSourceStrip, LiveAttentionZone, LiveBatchPanel, LiveHero, LiveKpiRail, PointPanel, ProcessPackagingPanel, VisionPanel } from './liveSections'
import { activePointPieces, measurementScale, pointNeedsRead, reconcilePoint, type PointName } from './industrialPieceLayout'
import { LEGACY_LIVE_POLLING_INTERVALS_MS, LEGACY_LIVE_STREAM_DESCRIPTION } from './liveRuntime'
import { liveRealtimeLastEventStorageKey, snapshotToCurrentRun, snapshotToPoint, snapshotToTelemetry, trimRealtimeSnapshot, isNewerLiveSnapshot, type LiveRealtimeSnapshot } from './liveRealtime'
import { buildLiveSignalRConnection, joinLiveLine, signalREnvelopeToSnapshot, type LiveRealtimeEnvelope, type LiveSignalRConnection } from './liveSignalR'

type Props = { token: string, role: string }

type LiveStreamStatus = {
  state: 'connecting' | 'connected' | 'error'
  message?: string
  lastEventAt?: string
}

const LiveTrendChart = lazy(() => import('./liveCharts'))

function LiveChartFallback(){
  return (
    <section className="card liveChartCard" aria-live="polite">
      <div className="cardHeader">
        <h2>Current vs Avg last 10 vs Best last 10</h2>
        <span className="badge">Loading chart module…</span>
      </div>
      <SkeletonCard lines={4} />
    </section>
  )
}

export default function LivePage({ token, role }: Props){
  const [current, setCurrent] = useState<CurrentRunResp>({ running: false })
  const [p1, setP1] = useState<PointResp | null>(null)
  const [p2, setP2] = useState<PointResp | null>(null)
  const [p3, setP3] = useState<PointResp | null>(null)
  const [pointReadErrors, setPointReadErrors] = useState<Partial<Record<PointName,string>>>({})
  const pointSnapshotsRef = useRef<Record<PointName,PointResp|null>>({P1:null,P2:null,P3:null})
  pointSnapshotsRef.current = {P1:p1,P2:p2,P3:p3}
  const [acquisitionDevices, setAcquisitionDevices] = useState<IndustrialDeviceSnapshot[]>([])
  const [acquisitionEncoders, setAcquisitionEncoders] = useState<IndustrialEncoderSnapshot[]>([])
  const [acquisitionMetricsByDevice, setAcquisitionMetricsByDevice] = useState<Record<string, PieceAcquisitionMetricDto>>({})
  const [stream, setStreamState] = useState<StreamSnapshot>({ running:false, defects:[], prompts:[], alerts:[] })
  const [products, setProducts] = useState<Product[]>([])
  const [selectedProduct, setSelectedProduct] = useState<string>('')
  const [reasons, setReasons] = useState<Reason[]>([])
  const [defectTypes, setDefectTypes] = useState<Record<string, { label: string, category: string, severity: number }>>({})
  const [telemetry, setTelemetry] = useState<TelemetrySnapshot>({ running: false })
  const [streamStatus, setStreamStatus] = useState<LiveStreamStatus>({ state: 'connecting', message: 'Connecting to live realtime stream.' })

  const [busy, setBusy] = useState<string | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [lastUpdatedAt, setLastUpdatedAt] = useState<string | null>(null)

  // Modals
  const [discardModal, setDiscardModal] = useState<{ open:boolean, batchId?:string }>({ open:false })
  const [discardReason, setDiscardReason] = useState<string>('NO_DOUGH')

  const [batchModal, setBatchModal] = useState<{ open:boolean, mode:'create'|'edit', batch?:any }>({ open:false, mode:'create' })
  const [mixedAt, setMixedAt] = useState<Date | null>(null)
  const [addedAt, setAddedAt] = useState<Date | null>(null)
  const [batchReason, setBatchReason] = useState<string>('OTHER')

  const [promptModal, setPromptModal] = useState<{ open:boolean, prompt?:any }>({ open:false })
  const [promptReason, setPromptReason] = useState<string>('OTHER')
  const [promptChoice, setPromptChoice] = useState<'YES'|'NO'|'END'>('NO')
  const [promptNewProduct, setPromptNewProduct] = useState<string>('')

  // Mix sheet modal
  const [mixModal, setMixModal] = useState<{ open:boolean, batch?:any, data?:any }>({ open:false })
  const [mixErr, setMixErr] = useState<string | null>(null)
  const [allIngredients, setAllIngredients] = useState<any[]>([])
  const [selectedIngredientId, setSelectedIngredientId] = useState<string>('')

  // Prevent re-initializing prompt state on every stream tick.
  const activePromptIdRef = useRef<string | null>(null)

  const liveConnectionRef = useRef<LiveSignalRConnection | null>(null)

  const pendingStreamRef = useRef<LiveRealtimeSnapshot | null>(null)
  const latestSnapshotRef = useRef<LiveRealtimeSnapshot | null>(null)
  const streamTimerRef = useRef<number | null>(null)

  // Images disabled (stability): do not fetch or render live defect images.
  function AuthImage(_props: { imageTokenId?: string | null }){
    return null
  }

  const running = current.running
  const runId = current.running ? current.run.runId : null

  function markSuccess(message: string){
    setNotice(message)
    setLastUpdatedAt(new Date().toISOString())
  }

  function clearFeedback(){
    setErr(null)
    setNotice(null)
  }

  async function refreshCurrent(){
    try{
      setCurrent(await api<CurrentRunResp>(`/live/current-run`, token))
      setLastUpdatedAt(new Date().toISOString())
    }catch(e:any){ setErr(e.message) }
  }


  async function refreshTelemetry(){
    try{
      const snap = await api<TelemetrySnapshot>(`/live/telemetry`, token)
      setTelemetry(snap)
    }catch(e:any){ setErr(e.message) }
  }


  function latestPieceUid(point: PointResp | null){
    const pieces = Array.isArray(point?.pieces) ? point!.pieces : []
    const last = [...pieces].reverse().find((piece:any) => piece?.pieceUid)
    return last?.pieceUid ? String(last.pieceUid) : null
  }

  async function refreshIndustrialLiveIndicators(){
    try{
      const [devices, encoders] = await Promise.all([
        getIndustrialDevices(token),
        getIndustrialEncoders(token),
      ])
      setAcquisitionDevices(devices)
      setAcquisitionEncoders(encoders)

      const candidates: Array<[string, string | null]> = [
        ['P1_RULER', latestPieceUid(p1)],
        ['P2_RULER', latestPieceUid(p2)],
        ['P3_RULER', latestPieceUid(p3)],
      ]
      const metricPairs = await Promise.all(candidates
        .filter((item): item is [string, string] => Boolean(item[1]))
        .map(async ([deviceKey, pieceUid]) => {
          const rows = await getPieceAcquisitionMetrics(token, pieceUid, runId)
          return [deviceKey, rows.find(row => row.deviceKey === deviceKey) ?? rows[0] ?? null] as const
        }))
      const next: Record<string, PieceAcquisitionMetricDto> = {}
      metricPairs.forEach(([deviceKey, metric]) => { if(metric) next[deviceKey] = metric })
      setAcquisitionMetricsByDevice(next)
    }catch(e:any){
      // Hardware indicator failures must not break the operator live cockpit.
      console.warn('Industrial acquisition indicators unavailable', e)
    }
  }

  async function loadProducts(){
    try{
      const list = await apiArray<Product>(`/products`, token)
      const published = list.filter(p => (p as any).publishedAtUtc)
      setProducts(published)
      if(!selectedProduct && published.length) setSelectedProduct(published[0].id)
    }catch(e:any){ setErr(e.message) }
  }

  async function loadIngredients(){
    try{
      const list = await apiArray<any>(`/ingredients`, token)
      setAllIngredients(list)
      setSelectedIngredientId(current => current || list[0]?.id || '')
    }catch{ /* ignore */ }
  }

  async function loadReasons(){
    try{ setReasons(await apiArray<Reason>(`/downtime-reasons`, token)) }catch{ /* ignore */ }
  }

  async function loadDefectTypes(){
    try{
      const list = await apiArray<any>(`/defect-types`, token)
      const map: any = {}
      list.forEach(d => { map[d.code] = { label: d.label, category: d.category, severity: (d.severity ?? d.severityDefault ?? 2) } })
      setDefectTypes(map)
    }catch{ /* ignore */ }
  }


  function rememberLastLiveEvent(snapshot: LiveRealtimeSnapshot){
    if(!snapshot.lastEventId) return
    try{
      window.localStorage.setItem(liveRealtimeLastEventStorageKey(snapshot.lineId), snapshot.lastEventId)
      window.localStorage.setItem(liveRealtimeLastEventStorageKey(), snapshot.lastEventId)
    }catch{ /* localStorage may be blocked in kiosk/private modes */ }
  }

  function readLastLiveEventId(){
    try{
      return window.localStorage.getItem(liveRealtimeLastEventStorageKey())
    }catch{
      return null
    }
  }

  function applyRealtimeSnapshot(raw: LiveRealtimeSnapshot){
    if(!isNewerLiveSnapshot(raw, latestSnapshotRef.current)) return
    const snap = trimRealtimeSnapshot(raw)
    latestSnapshotRef.current = snap
    rememberLastLiveEvent(snap)
    setStreamState(snap)

    const currentFromLive = snapshotToCurrentRun(snap)
    if(currentFromLive) setCurrent(currentFromLive)

    const telemetryFromLive = snapshotToTelemetry(snap)
    if(telemetryFromLive) setTelemetry(telemetryFromLive)

    const nextP1 = snapshotToPoint(snap, 'P1')
    const nextP2 = snapshotToPoint(snap, 'P2')
    const nextP3 = snapshotToPoint(snap, 'P3')
    if(nextP1) setP1(previous=>reconcilePoint(previous,nextP1))
    if(nextP2) setP2(previous=>reconcilePoint(previous,nextP2))
    if(nextP3) setP3(previous=>reconcilePoint(previous,nextP3))
    if(nextP1?.pieces.length || nextP2?.pieces.length || nextP3?.pieces.length){
      setPointReadErrors(previous=>{
        const next={...previous}
        if(nextP1?.pieces.length) delete next.P1
        if(nextP2?.pieces.length) delete next.P2
        if(nextP3?.pieces.length) delete next.P3
        return next
      })
    }

    setLastUpdatedAt(new Date().toISOString())
  }

  // Core initial metadata load. Run state is then driven by live realtime when available.
  useEffect(() => {
    refreshCurrent(); loadProducts(); loadReasons(); loadIngredients(); loadDefectTypes();
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  // Industrial acquisition indicators are backend evidence only; no browser camera connection is attempted.
  useEffect(() => {
    refreshIndustrialLiveIndicators()
    const t = setInterval(refreshIndustrialLiveIndicators, 5000)
    return () => clearInterval(t)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [runId, p1?.pieces?.[0]?.pieceUid, p2?.pieces?.[0]?.pieceUid, p3?.pieces?.[0]?.pieceUid])

  // Legacy current-run polling is only a degraded fallback while realtime is not connected.
  useEffect(() => {
    if(streamStatus.state === 'connected') return
    const t = setInterval(refreshCurrent, LEGACY_LIVE_POLLING_INTERVALS_MS.currentRun)
    return () => clearInterval(t)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [streamStatus.state])

  // SignalR remains primary. Read individual missing/stale points through the
  // existing REST fallback even if the stream is connected but incomplete.
  useEffect(() => {
    setPointReadErrors({})
    if(!runId) return
    let alive = true
    let inFlight = false
    const setters = {P1:setP1,P2:setP2,P3:setP3}
    const connected = streamStatus.state === 'connected'
    async function refreshPoints(){
      if(!alive || inFlight) return
      inFlight = true
      try{
        const names:PointName[] = ['P1','P2','P3']
        await Promise.all(names.filter(point=>pointNeedsRead(pointSnapshotsRef.current[point],runId!,connected,Date.now())).map(async point=>{
          try{
            const value=await api<PointResp>(`/live/points/${point}`,token)
            if(!alive || !value.running || value.runId!==runId) return
            setters[point](previous=>reconcilePoint(previous,value))
            setPointReadErrors(previous=>{const next={...previous};delete next[point];return next})
          }catch(e){
            if(alive) setPointReadErrors(previous=>({...previous,[point]:e instanceof Error?e.message:'Unable to read point'}))
          }
        }))
      }finally{inFlight=false}
    }
    void refreshPoints()
    const t = setInterval(refreshPoints, LEGACY_LIVE_POLLING_INTERVALS_MS.points)
    return () => {alive=false;clearInterval(t)}
  }, [runId, streamStatus.state, token])


  // Legacy telemetry polling is only a degraded fallback while realtime is not connected.
  useEffect(() => {
    if(streamStatus.state === 'connected') return
    refreshTelemetry()
    const t = setInterval(refreshTelemetry, LEGACY_LIVE_POLLING_INTERVALS_MS.telemetry)
    return () => clearInterval(t)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [runId, streamStatus.state])

  // Market-hardening realtime transport: frontend now uses the backend SignalR hub.
  // Legacy REST polling remains only as a degraded fallback when the hub is disconnected.
  useEffect(() => {
    let disposed = false
    let conn: LiveSignalRConnection | null = null
    let retryTimer: number | null = null
    let retryAttempt = 0
    function scheduleRetry(){
      if(disposed || retryTimer !== null) return
      const delay = Math.min(30000, 1000 * 2 ** Math.min(retryAttempt++, 5))
      retryTimer = window.setTimeout(() => {
        retryTimer = null
        void startSignalR()
      }, delay)
    }

    async function recover(connection: LiveSignalRConnection){
      const lastEventId = readLastLiveEventId()
      await joinLiveLine(connection, null)
      const query = lastEventId ? `?afterEventId=${encodeURIComponent(lastEventId)}` : ''
      const replay = await api<{ events: LiveRealtimeEnvelope[] }>(`/live/realtime/replay${query}`, token).catch(() => ({ events: [] }))
      const snapshot = await api<LiveRealtimeSnapshot>('/live/realtime/snapshot', token).catch(() => null)
      if(disposed || conn !== connection) return
      replay.events.forEach(item => {
        const snap = signalREnvelopeToSnapshot(item)
        if(snap) applyRealtimeSnapshot(snap)
      })
      if(snapshot) applyRealtimeSnapshot(snapshot)
      retryAttempt = 0
      setStreamStatus({ state: 'connected', message: 'SignalR live hub active.', lastEventAt: new Date().toISOString() })
    }

    setStreamStatus({ state: 'connecting', message: 'Connecting to SignalR live hub.' })

    async function startSignalR(){
      try{
        conn = await buildLiveSignalRConnection(token, null)
        if(disposed) {
          await conn.stop().catch(() => undefined)
          return
        }
        liveConnectionRef.current = conn

        conn.on('liveEvent', (envelope: LiveRealtimeEnvelope | LiveRealtimeSnapshot) => {
          const snap = signalREnvelopeToSnapshot(envelope)
          if(disposed || !snap) return
          if(!isNewerLiveSnapshot(snap, pendingStreamRef.current || latestSnapshotRef.current)) return
          setStreamStatus({ state: 'connected', message: 'SignalR live hub active.', lastEventAt: new Date().toISOString() })

          pendingStreamRef.current = snap
          if(streamTimerRef.current != null) return
          streamTimerRef.current = window.setTimeout(() => {
            streamTimerRef.current = null
            const s = pendingStreamRef.current as LiveRealtimeSnapshot | null
            pendingStreamRef.current = null
            if(s) applyRealtimeSnapshot(s)
          }, LEGACY_LIVE_POLLING_INTERVALS_MS.streamUiThrottle)
        })

        conn.onreconnecting(() => {
          if(disposed) return
          setStreamStatus({ state: 'connecting', message: 'SignalR reconnecting to live hub.', lastEventAt: new Date().toISOString() })
        })

        const activeConnection = conn
        conn.onreconnected(async () => {
          if(disposed || conn !== activeConnection) return
          try{
            await recover(activeConnection)
          }catch(e){
            if(!disposed){
              setStreamStatus({ state: 'error', message: 'SignalR recovery failed; REST polling active.' })
              await activeConnection.stop().catch(() => undefined)
              scheduleRetry()
            }
          }
        })

        conn.onclose((e) => {
          if(disposed || conn !== activeConnection) return
          setStreamStatus({ state: 'error', message: e?.message || 'SignalR live hub closed; legacy REST polling remains active.', lastEventAt: new Date().toISOString() })
          scheduleRetry()
        })

        await activeConnection.start()
        if(disposed || conn !== activeConnection) return
        await recover(activeConnection)
      }catch(e:any){
        if(disposed) return
        const message = e instanceof Error ? e.message : 'SignalR live connection failed.'
        console.warn('SignalR live hub unavailable; legacy REST polling remains active.', e)
        setStreamStatus({ state: 'error', message, lastEventAt: new Date().toISOString() })
        const failed = conn
        conn = null
        if(failed) await failed.stop().catch(() => undefined)
        scheduleRetry()
      }
    }

    startSignalR()

    return () => {
      disposed = true
      if(retryTimer !== null) window.clearTimeout(retryTimer)
      if(streamTimerRef.current !== null) window.clearTimeout(streamTimerRef.current)
      streamTimerRef.current = null
      pendingStreamRef.current = null
      liveConnectionRef.current = null
      if(conn) conn.stop().catch(() => undefined)
    }
  }, [token])

  // Open mandatory prompts modal (priority: downtime > belt empty > changeover)
  useEffect(() => {
    if(!running) {
      activePromptIdRef.current = null
      setPromptModal({ open:false })
      return
    }
    const prompts = (stream.prompts ?? []) as any[]
    const open = prompts.find(p => p.type === 'DOWNTIME_REQUIRED')
      || prompts.find(p => p.type === 'BELT_EMPTY_REQUIRED')
      || prompts.find(p => p.type === 'CHANGEOVER_QUESTION')
    if(!open){
      activePromptIdRef.current = null
      setPromptModal({ open:false })
      return
    }

    const openId = String(open.id ?? '')

    // Only initialize defaults when a NEW prompt appears.
    if(activePromptIdRef.current !== openId){
      activePromptIdRef.current = openId
      setPromptModal({ open:true, prompt: open })
      setPromptReason('OTHER')
      setPromptChoice('NO')
      setPromptNewProduct(selectedProduct || (products[0]?.id ?? ''))
      return
    }

    // Keep prompt payload fresh without resetting user selection.
    setPromptModal(m => (m.open && (m.prompt?.id === openId)) ? ({ open:true, prompt: open }) : m)
  }, [stream.prompts, running, selectedProduct, products])

  // Keyboard shortcuts from app shell (F1/F2)
  useEffect(() => {
    const onAction = (ev: any) => {
      const type = ev?.detail?.type
      if(type === 'batch'){
        if(!running) return
        setBatchModal({ open:true, mode:'create' })
        setMixedAt(new Date())
        setAddedAt(null)
        setBatchReason('OTHER')
      }
      if(type === 'downtime'){
        const prompts = (stream.prompts ?? []) as any[]
        const p = prompts.find(x => x.type === 'DOWNTIME_REQUIRED')
          || prompts.find(x => x.type === 'BELT_EMPTY_REQUIRED')
          || prompts.find(x => x.type === 'CHANGEOVER_QUESTION')
        if(p) setPromptModal({ open:true, prompt: p })
      }
    }
    window.addEventListener('app-action', onAction as any)
    return () => window.removeEventListener('app-action', onAction as any)
  }, [running, stream.prompts])

  // Load mix sheet when modal opens
  useEffect(() => {
    if(!mixModal.open || !mixModal.batch?.id) return
    let alive = true
    setMixErr(null)
    setSelectedIngredientId(current => current || allIngredients[0]?.id || '')
    api<any>(`/batches/${mixModal.batch.id}/mix-sheet`, token)
      .then(r => { if(alive) setMixModal(m => ({ ...m, data: r })) })
      .catch((e:any) => { if(alive) setMixErr(e.message) })
    return () => { alive = false }
  }, [mixModal.open, mixModal.batch?.id, token, allIngredients])

  // Chart: real avg/best from backend
  const [chartPoints, setChartPoints] = useState<any[]>([])
  const [chartMeta, setChartMeta] = useState<{ metricLabel: string, sourcePoint: string, note?: string | null }>({ metricLabel: 'P3 Volume (L)', sourcePoint: 'P3' })
  useEffect(() => {
    if(!running) { setChartPoints([]); return }
    let alive = true
    async function loadChart(){
      try{
        const r = await api<any>(`/analytics/p3-volume`, token)
        if(alive){
          setChartPoints(r.points ?? [])
          setChartMeta({ metricLabel: r.metricLabel ?? 'P3 Volume (L)', sourcePoint: r.sourcePoint ?? 'P3', note: r.note ?? null })
        }
      }catch{ /* ignore */ }
    }
    loadChart()
    const t = setInterval(loadChart, LEGACY_LIVE_POLLING_INTERVALS_MS.p3VolumeTrend)
    return () => { alive = false; clearInterval(t) }
  }, [running, token])

  async function startRun(){
    clearFeedback(); setBusy('startRun')
    try{
      await api(`/runs/start`, token, { method:'POST', body: JSON.stringify({ productId: selectedProduct }) })
      await refreshCurrent();
      markSuccess('Production run started.')
    }catch(e:any){ setErr(e.message) }
    finally{ setBusy(null) }
  }

  async function stopRun(){
    if(!runId) return
    clearFeedback(); setBusy('stopRun')
    try{
      await api(`/runs/${runId}/stop`, token, { method:'POST' })
      await refreshCurrent();
      markSuccess('Production run stopped.')
    }catch(e:any){ setErr(e.message) }
    finally{ setBusy(null) }
  }

  async function ackAlert(id: string){
    try{ await api('/alerts/' + id + '/ack', token, { method: 'POST', body: JSON.stringify({ note: null }) }) }catch{}
  }
  async function snoozeAlert(id: string, minutes: number){
    try{ await api('/alerts/' + id + '/snooze', token, { method: 'POST', body: JSON.stringify({ minutes }) }) }catch{}
  }
  async function closeAlert(id: string){
    try{ await api('/alerts/' + id + '/close', token, { method: 'POST' }) }catch{}
  }

  async function simStart(){
    clearFeedback(); setBusy('simStart')
    try{
      await api(`/sim/start`, token, { method:'POST', body: JSON.stringify({ productId: selectedProduct }) })
      await refreshCurrent()
      markSuccess('Simulation started.')
    }catch(e:any){ setErr(e.message) }
    finally{ setBusy(null) }
  }
  async function simStop(){
    clearFeedback(); setBusy('simStop')
    try{ await api(`/sim/stop`, token, { method:'POST' }); markSuccess('Simulation stopped.') }catch(e:any){ setErr(e.message) }
    finally{ setBusy(null) }
  }


  function openCreateBatch(){
    setBatchModal({ open:true, mode:'create' })
    setMixedAt(new Date(Date.now() - 50*60*1000))
    setAddedAt(null)
    setBatchReason('OTHER')
  }
  function openEditBatch(b:any){
    setBatchModal({ open:true, mode:'edit', batch: b })
    setMixedAt(b.mixedAtUtc ? new Date(b.mixedAtUtc) : null)
    setAddedAt(b.addedToLineAtUtc ? new Date(b.addedToLineAtUtc) : null)
    setBatchReason('OTHER')
  }

  async function saveBatch(){
    if(!runId) return
    clearFeedback(); setBusy('saveBatch')
    try{
      if(batchModal.mode==='create'){
        await api(`/runs/${runId}/batches`, token, {
          method:'POST',
          body: JSON.stringify({ mixedAtUtc: mixedAt ? toUtcISOString(mixedAt) : null, addedToLineAtUtc: addedAt ? toUtcISOString(addedAt) : null })
        })
      } else if(batchModal.batch?.id){
        await api(`/runs/batches/${batchModal.batch.id}/times`, token, {
          method:'PUT',
          body: JSON.stringify({ mixedAtUtc: mixedAt ? toUtcISOString(mixedAt) : null, addedToLineAtUtc: addedAt ? toUtcISOString(addedAt) : null, reasonCode: batchReason, comment: null })
        })
      }
      setBatchModal({ open:false, mode:'create' })
      await refreshCurrent()
      markSuccess(batchModal.mode==='create' ? 'Batch recorded.' : 'Batch timing updated.')
    }catch(e:any){ setErr(e.message) }
    finally{ setBusy(null) }
  }

  function openDiscard(batchId: string){
    setDiscardModal({ open:true, batchId })
    setDiscardReason('OTHER')
  }

  async function confirmDiscard(){
    if(!discardModal.batchId) return
    clearFeedback(); setBusy('discard')
    try{
      await api(`/runs/batches/${discardModal.batchId}/discard`, token, {
        method:'POST',
        // Amount is computed server-side from the current product recipe total.
        body: JSON.stringify({ amountKg: 0, isPartial: false, reasonCode: discardReason, comment: null })
      })
      setDiscardModal({ open:false })
      await refreshCurrent()
      markSuccess('Batch discarded and logged as mix scrap.')
    }catch(e:any){ setErr(e.message) }
    finally{ setBusy(null) }
  }

  async function resolvePrompt(){
    const p = promptModal.prompt
    if(!p) return
    clearFeedback(); setBusy('prompt')
    try{
      if(p.type === 'CHANGEOVER_QUESTION'){
        await api(`/prompts/${p.id}/resolve`, token, {
          method:'POST',
          body: JSON.stringify({ resolutionCode: promptChoice, reasonCode: (promptChoice==='NO' || promptChoice==='END') ? promptReason : null, comment: null, newProductId: promptChoice==='YES' ? promptNewProduct : null })
        })
      } else {
        await api(`/prompts/${p.id}/resolve`, token, {
          method:'POST',
          body: JSON.stringify({ resolutionCode: null, reasonCode: promptReason, comment: null, newProductId: null })
        })
      }

      // Allow prompt state to re-initialize if the same prompt remains open
      // (e.g., stream lag or server rejected). This avoids a stuck closed modal.
      activePromptIdRef.current = null
      setPromptModal({ open:false })
      markSuccess('Mandatory prompt resolved.')
      // refreshCurrent is already polled; avoid an extra fetch here to reduce transient "Failed to fetch" noise.
    }catch(e:any){ setErr(e.message) }
    finally{ setBusy(null) }
  }

  const kpis = useMemo(() => {
    const defects = (stream.vis?.defects ?? (stream.defects ?? []).length)
    const visTotal = stream.vis?.total ?? 0
    const batches = running ? (current as any).run.batches.length : 0
    return { defects, visTotal, batches }
  }, [stream.defects, stream.vis, running, current])

  const defectsAll = (stream.defects ?? []) as any[]
  const defects = defectsAll.slice(0, 16)
  const alerts = ((stream.alerts ?? []) as any[]).slice(0, 3)
  const prompts = (stream.prompts ?? []) as any[]
  const batches = running ? (((current as any).run.batches ?? []) as any[]) : []
  const primaryPrompt = prompts.find(p => p.type === 'DOWNTIME_REQUIRED')
    || prompts.find(p => p.type === 'BELT_EMPTY_REQUIRED')
    || prompts.find(p => p.type === 'CHANGEOVER_QUESTION')
    || prompts[0]
  const activeStatus = !running ? 'Idle' : (((current as any).run.status === 'Draining' || stream.status === 'Draining') ? 'Draining' : 'Running')
  const attentionCount = alerts.length + prompts.length
  const pointItems = useMemo(()=>({
    P1:activePointPieces(p1,runId),P2:activePointPieces(p2,runId),P3:activePointPieces(p3,runId)
  }),[p1,p2,p3,runId])
  const pointScale = useMemo(()=>measurementScale([...pointItems.P1,...pointItems.P2,...pointItems.P3]),[pointItems])
  const pointConnected = streamStatus.state==='connected'

  return (
    <div className="grid livePhase1Page">
      <LiveHero
        running={running}
        current={current}
        stream={stream}
        products={products}
        selectedProduct={selectedProduct}
        setSelectedProduct={setSelectedProduct}
        role={role}
        busy={busy}
        onStartRun={startRun}
        onStopRun={stopRun}
        onOpenCreateBatch={openCreateBatch}
        onSimStart={simStart}
        onSimStop={simStop}
      />

      <div className="pageStatusStack">
        {busy ? (
          <StatusBanner tone="info" title={busy === 'startRun' ? 'Starting production run…' : busy === 'stopRun' ? 'Stopping production run…' : busy === 'simStart' ? 'Starting simulation…' : busy === 'simStop' ? 'Stopping simulation…' : busy === 'saveBatch' ? 'Saving batch timing…' : busy === 'discard' ? 'Logging mix scrap…' : 'Resolving mandatory prompt…'} message={lastUpdatedAt ? `Last synced ${new Date(lastUpdatedAt).toLocaleString()}.` : 'Applying the latest line-side action.'} busy />
        ) : null}
        {!busy && notice ? <StatusBanner tone="success" title={notice} message={lastUpdatedAt ? `Last synced ${new Date(lastUpdatedAt).toLocaleString()}.` : undefined} /> : null}
        {err ? <StatusBanner tone="error" title="Live action failed" message={err} /> : null}

        {streamStatus.state === 'error' ? (
          <StatusBanner
            tone="warn"
            title="Live realtime degraded"
            message={`${streamStatus.message ?? 'The live realtime stream is unavailable.'} Legacy REST polling remains active for current run, telemetry, point snapshots, and P3 trend. ${LEGACY_LIVE_STREAM_DESCRIPTION}`}
          />
        ) : null}
      </div>

      <AcquisitionSourceStrip
        devices={acquisitionDevices}
        encoders={acquisitionEncoders}
        metricsByDevice={acquisitionMetricsByDevice}
      />

      <LiveKpiRail
        defects={kpis.defects}
        batches={kpis.batches}
        promptsCount={prompts.length}
        alertsCount={(stream.alerts ?? []).length}
        defectRate={stream.vis?.defectRate ?? null}
      />

      <LiveAttentionZone
        alerts={alerts}
        primaryPrompt={primaryPrompt}
        attentionCount={attentionCount}
        onOpenPrompt={(prompt) => setPromptModal({ open:true, prompt })}
        onAckAlert={ackAlert}
        onSnoozeAlert={snoozeAlert}
        onCloseAlert={closeAlert}
      />

      <div className="liveMeasurementFlow" aria-label="Production measurement points">
        <PointPanel key={`P1:${runId??'idle'}`} title="P1" badge="Latest row · REST fallback 60s" items={pointItems.P1} mode="row" scale={pointScale} running={running} connected={pointConnected} readError={pointReadErrors.P1} />
        <PointPanel key={`P2:${runId??'idle'}`} title="P2" badge="Latest row · REST fallback 60s" secondaryBadge="Numărare: stânga → dreapta" items={pointItems.P2} mode="row" scale={pointScale} running={running} connected={pointConnected} readError={pointReadErrors.P2} />
        <VisionPanel stream={stream} defects={defects} defectTypes={defectTypes} renderImage={(imageTokenId) => <AuthImage imageTokenId={imageTokenId} />} />
        <PointPanel key={`P3:${runId??'idle'}`} title="P3" badge="Recent samples · REST fallback 60s" items={pointItems.P3} mode="flow" scale={pointScale} running={running} connected={pointConnected} readError={pointReadErrors.P3} />
      </div>

      <ProcessPackagingPanel
        telemetry={telemetry}
      />

      <div className="liveTopGrid">
        <DeferredRender fallback={<LiveChartFallback />}>
          <Suspense fallback={<LiveChartFallback />}>
            <LiveTrendChart chartPoints={chartPoints} metricLabel={chartMeta.metricLabel} note={chartMeta.note} />
          </Suspense>
        </DeferredRender>
        <LiveBatchPanel
          running={running}
          batches={batches}
          onOpenEditBatch={openEditBatch}
          onOpenMixSheet={(batch) => setMixModal({ open:true, batch })}
          onOpenDiscard={openDiscard}
        />
      </div>

      {/* Batch modal */}
      <Modal
        open={batchModal.open}
        onClose={() => setBatchModal({ open:false, mode:'create' })}
        title={batchModal.mode==='create' ? 'Add Batch' : `Edit Batch #${batchModal.batch?.batchNumber}`}
        subtitle="Minimal typing: quick time buttons + optional override reason"
        actions={
          <>
            <Button tone="ghost" onClick={() => setBatchModal({ open:false, mode:'create' })}>Cancel</Button>
            <Button tone="primary" disabled={busy!==null} onClick={saveBatch} busy={busy==='saveBatch'} busyText="Saving…">Save</Button>
          </>
        }
      >
        <div className="row" style={{ justifyContent:'space-between' }}>
          <div style={{ flex:1 }}>
            <div style={{ fontSize: 12, color:'var(--muted)' }}>Mixed at</div>
            <div style={{ fontWeight: 900 }}>{mixedAt ? mixedAt.toLocaleString() : '—'}</div>
            <div className="row" style={{ marginTop: 8 }}>
              <UiChip onClick={() => setMixedAt(new Date())}>Now</UiChip>
              <UiChip onClick={() => setMixedAt(new Date(Date.now() - 15*60*1000))}>-15m</UiChip>
              <UiChip onClick={() => setMixedAt(new Date(Date.now() - 30*60*1000))}>-30m</UiChip>
              <UiChip onClick={() => setMixedAt(new Date(Date.now() - 60*60*1000))}>-60m</UiChip>
            </div>
          </div>
          <div style={{ flex:1 }}>
            <div style={{ fontSize: 12, color:'var(--muted)' }}>Added to line</div>
            <div style={{ fontWeight: 900 }}>{addedAt ? addedAt.toLocaleString() : '— (auto-fill)'}</div>
            <div className="row" style={{ marginTop: 8 }}>
              <UiChip onClick={() => setAddedAt(new Date())}>NOW</UiChip>
              <UiChip onClick={() => setAddedAt(null)}>Auto</UiChip>
            </div>
          </div>
        </div>
        <div style={{ marginTop: 14 }}>
          <div style={{ fontSize: 12, color:'var(--muted)' }}>Override reason (audit)</div>
          <div className="row" style={{ marginTop: 8 }}>
            {reasons.slice(0,7).map(r => (
              <UiChip key={r.code} selected={batchReason===r.code} onClick={() => setBatchReason(r.code)}>{r.label}</UiChip>
            ))}
            <UiChip selected={batchReason==='OTHER'} onClick={() => setBatchReason('OTHER')}>Other</UiChip>
          </div>
        </div>
      </Modal>

      {/* Discard modal */}
      <Modal
        open={discardModal.open}
        onClose={() => setDiscardModal({ open:false })}
        title="Discard batch (Mix Scrap)"
        subtitle="Adds to Waste (Scrap) + value loss (cost/unit) — no typing needed"
        actions={
          <>
            <button onClick={() => setDiscardModal({ open:false })}>Cancel</button>
            <button className="danger" disabled={busy!==null} onClick={confirmDiscard}>Discard</button>
          </>
        }
      >
        <div style={{ fontSize: 12, color:'var(--muted)' }}>
          Discard always scraps the <strong>full batch amount</strong> based on the <strong>current recipe total</strong> (kg per batch).
        </div>
        <div style={{ marginTop: 14 }}>
          <div style={{ fontSize: 12, color:'var(--muted)' }}>Reason</div>
          <div className="row" style={{ marginTop: 8 }}>
            {reasons.slice(0,7).map(r => (
              <UiChip key={r.code} selected={discardReason===r.code} onClick={() => setDiscardReason(r.code)}>{r.label}</UiChip>
            ))}
            <UiChip selected={discardReason==='OTHER'} onClick={() => setDiscardReason('OTHER')}>Other</UiChip>
          </div>
        </div>
      </Modal>

      {/* Mandatory prompts modal */}
      <Modal
        open={promptModal.open}
        onClose={() => { activePromptIdRef.current = null; setPromptModal({ open:false }) }}
        title={promptModal.prompt?.type === 'DOWNTIME_REQUIRED' ? 'Downtime > 60s — select reason' :
          (promptModal.prompt?.type === 'BELT_EMPTY_REQUIRED' ? 'Belt empty — select reason' : 'Changeover detected — new product?')}
        subtitle="Mandatory to continue • one-tap"
        actions={
          <>
            {promptModal.prompt?.type === 'CHANGEOVER_QUESTION' ? (
              <Button tone="primary" disabled={busy==='prompt' || (promptChoice==='YES' && !promptNewProduct)} onClick={resolvePrompt} busy={busy==='prompt'} busyText="Resolving…">Confirm</Button>
            ) : (
              <Button tone="primary" disabled={busy==='prompt' || !promptReason} onClick={resolvePrompt} busy={busy==='prompt'} busyText="Saving…">Save</Button>
            )}
          </>
        }
      >
        {err && <div style={{ color:'#b91c1c', fontSize: 12, marginBottom: 10 }}>{err}</div>}
        {promptModal.prompt?.type === 'CHANGEOVER_QUESTION' ? (
          <>
            <div className="row" style={{ marginBottom: 10 }}>
              <UiChip selected={promptChoice==='YES'} onClick={() => setPromptChoice('YES')}>YES — start new product</UiChip>
              <UiChip selected={promptChoice==='NO'} onClick={() => setPromptChoice('NO')}>NO — keep same run</UiChip>
              <UiChip selected={promptChoice==='END'} onClick={() => setPromptChoice('END')}>END — production finished</UiChip>
            </div>
            {promptChoice==='YES' ? (
              <div>
                <div style={{ fontSize: 12, color:'var(--muted)' }}>Select new product</div>
                <select value={promptNewProduct} onChange={e => setPromptNewProduct(e.target.value)} style={{ marginTop: 8, width:'100%', padding: 12, borderRadius: 14, border: '1px solid var(--border)' }}>
                  {products.map(p => <option key={p.id} value={p.id}>{p.code} — {p.name}</option>)}
                </select>
                <div style={{ marginTop: 8, fontSize: 12, color:'var(--muted)' }}>
                  System will close current run, start a new run, and mark a WIP grey zone.
                </div>
              </div>
            ) : (
              <div>
                <div style={{ fontSize: 12, color:'var(--muted)' }}>{promptChoice==='END' ? 'Reason (optional but recommended)' : 'Why the gap?'}</div>
                <div className="row" style={{ marginTop: 8 }}>
                  {reasons.slice(0,7).map(r => (
                    <UiChip key={r.code} selected={promptReason===r.code} onClick={() => setPromptReason(r.code)}>{r.label}</UiChip>
                  ))}
                  <UiChip selected={promptReason==='OTHER'} onClick={() => setPromptReason('OTHER')}>Other</UiChip>
                </div>
              </div>
            )}
          </>
        ) : (
          <>
            <div style={{ fontSize: 12, color:'var(--muted)' }}>Reason</div>
            <div className="row" style={{ marginTop: 8 }}>
              {reasons.slice(0,8).map(r => (
                <UiChip key={r.code} selected={promptReason===r.code} onClick={() => setPromptReason(r.code)}>{r.label}</UiChip>
              ))}
              <UiChip selected={promptReason==='OTHER'} onClick={() => setPromptReason('OTHER')}>Other</UiChip>
            </div>
          </>
        )}
      </Modal>

      {/* Mix sheet modal */}
      <Modal
        open={mixModal.open}
        onClose={() => setMixModal({ open:false })}
        title={mixModal.batch ? `Batch #${mixModal.batch.batchNumber} — Mix Sheet` : 'Mix Sheet'}
        subtitle="View standard recipe, adjust quantities, add ingredients. Totals in kg vs standard."
        actions={
          <>
            <Button tone="ghost" onClick={() => setMixModal({ open:false, batch: mixModal.batch, data: mixModal.data })}>Close</Button>
            <Button tone="primary" disabled={busy!==null || !mixModal.data} busy={busy==='mixsave'} busyText="Saving…" onClick={async () => {
              if(!mixModal.batch?.id || !mixModal.data) return
              setBusy('mixsave'); setMixErr(null)
              try{
                const lines = (mixModal.data.lines ?? []).map((l:any) => ({
                  ingredientId: l.ingredient.ingredientId,
                  quantity: Number(l.actual.quantity),
                  unit: l.actual.unit,
                  isRemoved: !!l.isRemoved,
                  reasonCode: null,
                  comment: null
                }))
                await api(`/batches/${mixModal.batch.id}/mix-sheet`, token, { method:'PUT', body: JSON.stringify({ lines, reasonCode: 'OTHER', comment: null }) })
                const r = await api<any>(`/batches/${mixModal.batch.id}/mix-sheet`, token)
                setMixModal(m => ({ ...m, data: r }))
              }catch(e:any){ setMixErr(e.message) }
              finally{ setBusy(null) }
            }}>Save</Button>
          </>
        }
      >
        {mixErr && <div style={{ color:'#b91c1c', fontSize: 12 }}>{mixErr}</div>}
        {!mixModal.data ? (
          <div style={{ color:'var(--muted)', fontSize: 12 }}>Loading…</div>
        ) : (
          <>
            <div className="row" style={{ justifyContent:'space-between', marginBottom: 10 }}>
              <div className="pill">Standard: <strong>{mixModal.data.totals.standardKg} kg</strong></div>
              <div className="pill">Actual: <strong>{mixModal.data.totals.actualKg} kg</strong></div>
              <div className="pill">Δ: <strong>{mixModal.data.totals.deltaKg} kg</strong> ({(mixModal.data.totals.deltaPct*100).toFixed(1)}%)</div>
            </div>

            <table className="table">
              <thead>
                <tr>
                  <th>Ingredient</th>
                  <th>Standard</th>
                  <th>Actual</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {(mixModal.data.lines ?? []).map((l:any) => (
                  <tr key={l.id} style={{ opacity: l.isRemoved ? 0.5 : 1 }}>
                    <td>
                      <div style={{ fontWeight: 800 }}>{l.ingredient.code}</div>
                      <div style={{ fontSize: 12, color:'var(--muted)' }}>{l.ingredient.name}</div>
                      {l.isAdded && <Pill tone="info">Added</Pill>}
                    </td>
                    <td>{l.standard ? `${l.standard.quantity} ${l.standard.unit}` : '—'}</td>
                    <td>
                      <div className="row" style={{ gap: 8, flexWrap:'nowrap' }}>
                        <UiChip onClick={() => {
                          const q = Math.max(0, Number(l.actual.quantity) - 0.5)
                          setMixModal(m => {
                            const d = { ...m.data }
                            d.lines = d.lines.map((x:any) => x.id===l.id ? ({ ...x, actual: { ...x.actual, quantity: q } }) : x)
                            return { ...m, data: d }
                          })
                        }}>-0.5</UiChip>
                        <input
                          value={l.actual.quantity}
                          onChange={e => {
                            const q = Number(e.target.value)
                            setMixModal(m => {
                              const d = { ...m.data }
                              d.lines = d.lines.map((x:any) => x.id===l.id ? ({ ...x, actual: { ...x.actual, quantity: q } }) : x)
                              return { ...m, data: d }
                            })
                          }}
                          type="number"
                          step={0.1}
                          style={{ width: 110, padding: 10, borderRadius: 12, border:'1px solid var(--border)' }}
                        />
                        <UiChip onClick={() => {
                          const q = Number(l.actual.quantity) + 0.5
                          setMixModal(m => {
                            const d = { ...m.data }
                            d.lines = d.lines.map((x:any) => x.id===l.id ? ({ ...x, actual: { ...x.actual, quantity: q } }) : x)
                            return { ...m, data: d }
                          })
                        }}>+0.5</UiChip>
                        <span className="pill">{l.actual.unit}</span>
                      </div>
                    </td>
                    <td style={{ textAlign:'right' }}>
                      <Button tone="ghost" onClick={() => {
                        setMixModal(m => {
                          const d = { ...m.data }
                          d.lines = d.lines.map((x:any) => x.id===l.id ? ({ ...x, isRemoved: !x.isRemoved }) : x)
                          return { ...m, data: d }
                        })
                      }}>{l.isRemoved ? 'Restore' : 'Remove'}</Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>

            <div style={{ marginTop: 10 }}>
              <div style={{ fontSize: 12, color:'var(--muted)' }}>Add ingredient</div>
              <div className="row" style={{ marginTop: 6 }}>
                <label className="srOnly" htmlFor="addIng">Ingredient</label>
                <select id="addIng" value={selectedIngredientId} onChange={e => setSelectedIngredientId(e.target.value)} style={{ padding: 10, borderRadius: 14, border: '1px solid var(--border)' }}>
                  {allIngredients.map(i => <option key={i.id} value={i.id}>{i.code} — {i.name}</option>)}
                </select>
                <Button tone="ghost" onClick={() => {
                  const ingId = selectedIngredientId
                  const ing = allIngredients.find(i => i.id === ingId)
                  if(!ing) return
                  setMixModal(m => {
                    const d = { ...m.data }
                    const ex = d.lines.find((x:any) => x.ingredient.ingredientId === ingId)
                    if(ex){
                      d.lines = d.lines.map((x:any) => x.ingredient.ingredientId === ingId ? ({ ...x, isRemoved:false }) : x)
                    } else {
                      d.lines = [...d.lines, {
                        id: `tmp-${ingId}`,
                        ingredient: { ingredientId: ingId, code: ing.code, name: ing.name, defaultUnit: ing.defaultUnit },
                        standard: null,
                        actual: { quantity: 0, unit: ing.defaultUnit ?? 'kg' },
                        isAdded: true,
                        isRemoved: false,
                        reasonCode: null,
                        comment: null
                      }]
                    }
                    return { ...m, data: d }
                  })
                }}>+ Add</Button>
                <span className="pill pill-info">Tip: use kg/g only</span>
              </div>
            </div>
          </>
        )}
      </Modal>
    </div>
  )
}
