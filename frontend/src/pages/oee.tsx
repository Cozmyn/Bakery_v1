import React, { Suspense, lazy, useEffect, useMemo, useState } from 'react'
import { api } from '../components/api'
import { DeferredRender, Pill, UiChip, EmptyState, SectionHeader, SkeletonCard } from '../components/ui'

type LiveOee = {
  running: boolean
  runId: string
  window: { fromUtc: string, plannedEndUtc: string, countsEndUtc: string }
  totalOee: number
  segments: {
    segmentId: number
    availability: number
    performance: number
    quality: number
    oee: number
    waterfall: { availabilityLossMin: number, performanceLossUnits: number, qualityLossUnits: number }
    counts: { actualUnits: number, idealUnits: number, goodUnits: number, defectUnits: number, ootUnits: number, prelineScrapUnits: number }
    monetization: { speedLossValue: number, speedLossCost: number, prelineScrapValue: number }
  }[]
  extras: {
    giveawayKg: number
    prelineScrapUnits: number
    prelineScrapValue: number
    processLoss: { avgWeightP1_g: number, avgWeightP3_g: number, delta_g: number }
  }
}

const OeeWaterfallChartCard = lazy(() => import('./oeeCharts').then(module => ({ default: module.OeeWaterfallChartCard })))
const OeeApqChartCard = lazy(() => import('./oeeCharts').then(module => ({ default: module.OeeApqChartCard })))

function OeeChartFallback({ title, hint }:{ title: string, hint: string }){
  return (
    <div className="card" aria-live="polite">
      <div className="cardTitle">{title}</div>
      <div className="hint">{hint}</div>
      <div style={{ marginTop: 10 }}><SkeletonCard lines={4} /></div>
    </div>
  )
}

export default function OeePage({ token }:{ token: string }){
  const [data, setData] = useState<LiveOee | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [windowMinutes, setWindowMinutes] = useState(15)

  useEffect(() => {
    let alive = true
    const tick = async () => {
      try{
        const r = await api<LiveOee>(`/oee/live?windowMinutes=${windowMinutes}`, token)
        if(alive){ setData(r); setErr(null) }
      }catch(e:any){
        if(alive) setErr(e?.message || 'Failed to load OEE')
      }
    }
    tick()
    const t = setInterval(tick, 5000)
    return () => { alive=false; clearInterval(t) }
  }, [token, windowMinutes])

  const wfRows = useMemo(() => {
    if(!data?.segments) return []
    return data.segments.map(s => ({
      segment: `S${s.segmentId}`,
      'Avail loss (min)': s.waterfall.availabilityLossMin,
      'Perf loss (u)': s.waterfall.performanceLossUnits,
      'Quality loss (u)': s.waterfall.qualityLossUnits,
    }))
  }, [data])

  const apqRows = useMemo(() => {
    if(!data?.segments) return []
    return data.segments.map(s => ({
      segment: `S${s.segmentId}`,
      availability: s.availability,
      performance: s.performance,
      quality: s.quality,
      oee: s.oee,
    }))
  }, [data])

  return (
    <div className="grid2">
      <div className="card">
        <SectionHeader
          title="Live OEE"
          subtitle="Live effectiveness by segment with APQ decomposition and monetized loss context."
          actions={
            <div className="row">
              {data?.running ? <Pill tone="good">RUNNING</Pill> : <Pill tone="warn">NO RUN</Pill>}
              {data?.running && <Pill tone="neutral">Total OEE {(data.totalOee * 100).toFixed(1)}%</Pill>}
            </div>
          }
        />
        <div className="row" style={{ justifyContent:'space-between', marginTop: 6 }}>
          <div className="row">
            <Pill tone="info">Window</Pill>
            {[15,30,60].map(m => (
              <UiChip key={m} selected={windowMinutes===m} onClick={()=>setWindowMinutes(m)}>{m}m</UiChip>
            ))}
          </div>
        </div>
        {err && <div className="error">{err}</div>}
        {data?.running ? (
          <div className="kpiGrid" style={{ marginTop: 12 }}>
            {data.segments.map(s => (
              <div key={s.segmentId} className="kpiCard">
                <div className="kpiLabel">Segment {s.segmentId}</div>
                <div className="kpiValue">{(s.oee * 100).toFixed(1)}%</div>
                <div className="kpiSub">A {(s.availability * 100).toFixed(1)}% · P {(s.performance * 100).toFixed(1)}% · Q {(s.quality * 100).toFixed(1)}%</div>
                <div className="kpiSub">Loss €{s.monetization.speedLossValue.toFixed(2)} · Scrap €{s.monetization.prelineScrapValue.toFixed(2)}</div>
              </div>
            ))}
          </div>
        ) : (
          <div style={{ marginTop: 12 }}>
            <EmptyState
              title="No live run"
              message="Start a run or enable the simulator to populate OEE segments, loss waterfall, and process KPIs."
            />
          </div>
        )}
      </div>

      <DeferredRender fallback={<OeeChartFallback title="Waterfall losses (per segment)" hint="Loading chart module…" />}>
        <Suspense fallback={<OeeChartFallback title="Waterfall losses (per segment)" hint="Loading chart module…" />}>
          <OeeWaterfallChartCard wfRows={wfRows} />
        </Suspense>
      </DeferredRender>

      <DeferredRender fallback={<OeeChartFallback title="APQ overview" hint="Loading chart module…" />}>
        <Suspense fallback={<OeeChartFallback title="APQ overview" hint="Loading chart module…" />}>
          <OeeApqChartCard apqRows={apqRows} />
        </Suspense>
      </DeferredRender>

      <div className="card">
        <div className="cardTitle">Extras (separate KPIs)</div>
        {data?.running ? (
          <div className="grid3" style={{ marginTop: 10 }}>
            <div className="mini">
              <div className="miniLabel">Giveaway (est.)</div>
              <div className="miniValue">{data.extras.giveawayKg.toFixed(3)} kg</div>
            </div>
            <div className="mini">
              <div className="miniLabel">Pre-line scrap</div>
              <div className="miniValue">{Math.round(data.extras.prelineScrapUnits)} u</div>
              <div className="miniSub">€{data.extras.prelineScrapValue.toFixed(2)}</div>
            </div>
            <div className="mini">
              <div className="miniLabel">Process loss (est.)</div>
              <div className="miniValue">{data.extras.processLoss.delta_g.toFixed(2)} g</div>
              <div className="miniSub">P1 {data.extras.processLoss.avgWeightP1_g.toFixed(1)}g → P3 {data.extras.processLoss.avgWeightP3_g.toFixed(1)}g</div>
            </div>
          </div>
        ) : (
          <div style={{ marginTop: 10 }}>
            <EmptyState
              title="Extras hidden until a run is active"
              message="Giveaway, pre-line scrap, and estimated process loss appear once the line is running and enough measurements are available."
            />
          </div>
        )}
      </div>
    </div>
  )
}
