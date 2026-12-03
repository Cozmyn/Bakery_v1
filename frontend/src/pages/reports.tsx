import React, { useEffect, useState } from 'react'
import { api, apiDownload } from '../components/api'
import { Button, StatusBanner } from '../components/ui'
import {
  ChangeoversView,
  ImprovementView,
  ExplainView,
  InsightsView,
  ParetoView,
  ReportsHeader,
  RunsView,
  ShiftsView,
  TrendsView,
} from './reportsSections'
import {
  REPORT_DAY_OPTIONS,
  REPORT_GROUP_OPTIONS,
  REPORT_VIEW_OPTIONS,
  type Buckets20Report,
  type ChangeoversResp,
  type GiveawayResp,
  type RecipeComplianceResp,
  type ProductBenchmarkResp,
  type InsightsResp,
  type ParetoDefects,
  type ParetoDowntime,
  type PeriodResp,
  type ReportsGroup,
  type ReportsView,
  type RunList,
  type RunReport,
  type ShiftsResp,
  type TimelineResp,
} from './reports.types'

type ReportsPageState = {
  view: ReportsView
  days: number
  group: ReportsGroup
  runId: string | null
}

function parseReportsState(search: string): ReportsPageState {
  const params = new URLSearchParams(search)
  const viewValue = params.get('view')
  const daysValue = Number(params.get('days'))
  const groupValue = params.get('group')
  const runId = params.get('run')

  return {
    view: REPORT_VIEW_OPTIONS.includes(viewValue as ReportsView) ? (viewValue as ReportsView) : 'runs',
    days: REPORT_DAY_OPTIONS.includes(daysValue as any) ? daysValue : 7,
    group: REPORT_GROUP_OPTIONS.includes(groupValue as ReportsGroup) ? (groupValue as ReportsGroup) : 'day',
    runId: runId || null,
  }
}

function buildReportsSearch(state: ReportsPageState){
  const params = new URLSearchParams()
  params.set('view', state.view)
  params.set('days', String(state.days))
  if(state.group !== 'day') params.set('group', state.group)
  if(state.runId) params.set('run', state.runId)
  const query = params.toString()
  return query ? `?${query}` : ''
}

export default function ReportsPage({ token, role: _role }:{ token: string, role: string }){
  const initialState = parseReportsState(window.location.search)
  const [view, setView] = useState<ReportsView>(initialState.view)
  const [days, setDays] = useState(initialState.days)
  const [group, setGroup] = useState<ReportsGroup>(initialState.group)
  const [openId, setOpenId] = useState<string | null>(initialState.runId)

  const [list, setList] = useState<RunList | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [lastUpdatedAt, setLastUpdatedAt] = useState<string | null>(null)
  const [report, setReport] = useState<RunReport | null>(null)
  const [loadingReport, setLoadingReport] = useState(false)
  const [buckets20, setBuckets20] = useState<Buckets20Report | null>(null)
  const [loadingBuckets20, setLoadingBuckets20] = useState(false)
  const [period, setPeriod] = useState<PeriodResp | null>(null)
  const [shifts, setShifts] = useState<ShiftsResp | null>(null)
  const [pd, setPd] = useState<ParetoDowntime | null>(null)
  const [pf, setPf] = useState<ParetoDefects | null>(null)
  const [timeline, setTimeline] = useState<TimelineResp | null>(null)
  const [insights, setInsights] = useState<InsightsResp | null>(null)
  const [changeovers, setChangeovers] = useState<ChangeoversResp | null>(null)
  const [giveaway, setGiveaway] = useState<GiveawayResp | null>(null)
  const [recipeCompliance, setRecipeCompliance] = useState<RecipeComplianceResp | null>(null)
  const [productBenchmark, setProductBenchmark] = useState<ProductBenchmarkResp | null>(null)
  const [downloadingCsv, setDownloadingCsv] = useState(false)
  const [downloadingPdf, setDownloadingPdf] = useState(false)
  const [defectMap, setDefectMap] = useState<Record<string, { label: string, category: string }>>({})

  useEffect(() => {
    api<any[]>(`/defect-types`, token)
      .then(list => {
        const nextMap: Record<string, { label: string, category: string }> = {}
        list.forEach(item => {
          nextMap[item.code] = { label: item.label, category: item.category }
        })
        setDefectMap(nextMap)
      })
      .catch(() => {})
  }, [token])

  useEffect(() => {
    const nextSearch = buildReportsSearch({ view, days, group, runId: openId })
    const currentSearch = window.location.search
    if(currentSearch !== nextSearch){
      window.history.replaceState({}, '', `${window.location.pathname}${nextSearch}`)
    }
  }, [view, days, group, openId])

  useEffect(() => {
    if(view !== 'runs') return
    let alive = true
    api<RunList>(`/reports/runs?days=${days}`, token)
      .then(response => { if(alive){ setList(response); setErr(null); setLastUpdatedAt(new Date().toISOString()) } })
      .catch(error => { if(alive) setErr(error?.message || 'Failed to load runs') })
    return () => { alive = false }
  }, [token, days, view])

  useEffect(() => {
    if(view !== 'runs' || !openId) { setReport(null); return }
    let alive = true
    setLoadingReport(true)
    api<RunReport>(`/reports/run/${openId}?bucketMinutes=10`, token)
      .then(response => { if(alive){ setReport(response); setLoadingReport(false); setErr(null); setLastUpdatedAt(new Date().toISOString()) } })
      .catch(error => { if(alive){ setErr(error?.message || 'Failed to load report'); setLoadingReport(false) } })
    return () => { alive = false }
  }, [token, openId, view])

  useEffect(() => {
    if(view !== 'runs' || !openId) { setBuckets20(null); return }
    let alive = true
    setLoadingBuckets20(true)
    api<Buckets20Report>(`/reports/run/${openId}/buckets20`, token)
      .then(response => { if(alive){ setBuckets20(response); setLoadingBuckets20(false) } })
      .catch(() => { if(alive){ setBuckets20(null); setLoadingBuckets20(false) } })
    return () => { alive = false }
  }, [token, openId, view])

  useEffect(() => {
    if(view !== 'shifts') return
    let alive = true
    api<ShiftsResp>(`/reports/shifts?days=${days}&tz=Europe/Bucharest`, token)
      .then(response => { if(alive){ setShifts(response); setErr(null); setLastUpdatedAt(new Date().toISOString()) } })
      .catch(error => { if(alive) setErr(error?.message || 'Failed to load shift summary') })
    return () => { alive = false }
  }, [token, view, days])

  useEffect(() => {
    if(view !== 'trends') return
    let alive = true
    api<PeriodResp>(`/reports/period?group=${group}&days=${days}&tz=Europe/Bucharest`, token)
      .then(response => { if(alive){ setPeriod(response); setErr(null); setLastUpdatedAt(new Date().toISOString()) } })
      .catch(error => { if(alive) setErr(error?.message || 'Failed to load trends') })
    return () => { alive = false }
  }, [token, view, group, days])

  useEffect(() => {
    if(view !== 'pareto') return
    let alive = true
    Promise.all([
      api<ParetoDowntime>(`/reports/pareto/downtime?days=${days}`, token),
      api<ParetoDefects>(`/reports/pareto/defects?days=${days}&bucketMinutes=10`, token)
    ]).then(([downtime, defects]) => {
      if(!alive) return
      setPd(downtime)
      setPf(defects)
      setErr(null)
      setLastUpdatedAt(new Date().toISOString())
    }).catch(error => { if(alive) setErr(error?.message || 'Failed to load pareto') })
    return () => { alive = false }
  }, [token, view, days])

  useEffect(() => {
    if(view !== 'explain' || !openId) { setTimeline(null); return }
    let alive = true
    api<TimelineResp>(`/reports/run/${openId}/timeline?bucketMinutes=10`, token)
      .then(response => { if(alive){ setTimeline(response); setErr(null); setLastUpdatedAt(new Date().toISOString()) } })
      .catch(error => { if(alive) setErr(error?.message || 'Failed to load timeline') })
    return () => { alive = false }
  }, [token, view, openId])

  useEffect(() => {
    if(view !== 'insights' || !openId) { setInsights(null); return }
    let alive = true
    api<InsightsResp>(`/reports/run/${openId}/insights`, token)
      .then(response => { if(alive){ setInsights(response); setErr(null); setLastUpdatedAt(new Date().toISOString()) } })
      .catch(error => { if(alive) setErr(error?.message || 'Failed to load insights') })
    return () => { alive = false }
  }, [token, view, openId])

  useEffect(() => {
    if(view !== 'changeovers') return
    let alive = true
    api<ChangeoversResp>(`/reports/changeovers?days=${days}`, token)
      .then(response => { if(alive){ setChangeovers(response); setErr(null); setLastUpdatedAt(new Date().toISOString()) } })
      .catch(error => { if(alive) setErr(error?.message || 'Failed to load changeovers') })
    return () => { alive = false }
  }, [token, view, days])


  useEffect(() => {
    if(view !== 'improvement') return
    let alive = true
    async function load(){
      try{
        const runs = await api<RunList>(`/reports/runs?days=${days}`, token)
        const firstProductId = runs.runs[0]?.product?.productId
        const [giveawayResp, recipeResp, benchmarkResp] = await Promise.all([
          api<GiveawayResp>(`/reports/giveaway?days=${days}${firstProductId ? `&productId=${firstProductId}` : ''}`, token),
          api<RecipeComplianceResp>(`/reports/recipe-compliance?days=${days}${firstProductId ? `&productId=${firstProductId}` : ''}`, token),
          firstProductId ? api<ProductBenchmarkResp>(`/reports/product-benchmark/${firstProductId}?days=${days}`, token) : Promise.resolve(null as any)
        ])
        if(!alive) return
        setGiveaway(giveawayResp)
        setRecipeCompliance(recipeResp)
        setProductBenchmark(benchmarkResp)
        setErr(null)
        setLastUpdatedAt(new Date().toISOString())
      }catch(error:any){
        if(alive) setErr(error?.message || 'Failed to load improvement reports')
      }
    }
    load()
    return () => { alive = false }
  }, [token, view, days])

  async function downloadCsv(){
    if(!openId) return
    setNotice(null)
    setErr(null)
    setDownloadingCsv(true)
    try{
      await apiDownload(`/reports/run/${openId}/csv?bucketMinutes=10`, token, `run_${openId}_oee.csv`)
      setNotice('Report CSV downloaded.')
    }catch(error: any){
      setErr(error?.message || 'Failed to download CSV')
    }finally{
      setDownloadingCsv(false)
    }
  }


  async function downloadPdf(){
    if(!openId) return
    setNotice(null)
    setErr(null)
    setDownloadingPdf(true)
    try{
      await apiDownload(`/reports/run/${openId}/pdf`, token, `run_${openId}_production_report.pdf`)
      setNotice('Production PDF downloaded.')
    }catch(error: any){
      setErr(error?.message || 'Failed to download PDF')
    }finally{
      setDownloadingPdf(false)
    }
  }

  return (
    <div>
      <ReportsHeader view={view} setView={setView} days={days} setDays={setDays} />

      <div className="pageStatusStack" style={{ marginBottom: 10 }}>
        {(downloadingCsv || downloadingPdf) ? <StatusBanner tone="info" title="Preparing report export…" message={openId ? `Run ${openId} is being exported.` : 'Preparing the selected report.'} busy /> : null}
        {(!downloadingCsv && !downloadingPdf && notice) ? <StatusBanner tone="success" title={notice} message={lastUpdatedAt ? `Last synced ${new Date(lastUpdatedAt).toLocaleString()}.` : undefined} /> : null}
        {err ? <StatusBanner tone="error" title="Reports data needs attention" message={err} actions={<Button tone="ghost" onClick={() => window.location.reload()}>Reload page</Button>} /> : null}
      </div>

      {view === 'runs' && (
        <RunsView
          list={list}
          openId={openId}
          setOpenId={setOpenId}
          report={report}
          loadingReport={loadingReport}
          downloadCsv={downloadCsv}
          downloadPdf={downloadPdf}
          buckets20={buckets20}
          loadingBuckets20={loadingBuckets20}
          onOpenExplain={() => setView('explain')}
          onOpenInsights={() => setView('insights')}
        />
      )}

      {view === 'shifts' && (
        <ShiftsView shifts={shifts} defectMap={defectMap} />
      )}

      {view === 'trends' && (
        <TrendsView period={period} group={group} setGroup={setGroup} defectMap={defectMap} />
      )}

      {view === 'pareto' && (
        <ParetoView pd={pd} pf={pf} defectMap={defectMap} />
      )}

      {view === 'explain' && (
        <ExplainView openId={openId} timeline={timeline} onBackToRuns={() => setView('runs')} />
      )}

      {view === 'insights' && (
        <InsightsView openId={openId} insights={insights} onBackToRuns={() => setView('runs')} />
      )}

      {view === 'changeovers' && (
        <ChangeoversView changeovers={changeovers} />
      )}

      {view === 'improvement' && (
        <ImprovementView giveaway={giveaway} recipeCompliance={recipeCompliance} productBenchmark={productBenchmark} />
      )}
    </div>
  )
}
