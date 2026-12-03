import React, { Suspense, lazy } from 'react'
import { DeferredRender, Pill, SkeletonCard, UiChip, Button, DataTable, type DataTableColumn } from '../components/ui'
import type {
  Buckets20Report,
  ChangeoversResp,
  GiveawayResp,
  RecipeComplianceResp,
  ProductBenchmarkResp,
  InsightsResp,
  ParetoDefects,
  ParetoDowntime,
  PeriodResp,
  ReportsGroup,
  ReportsView,
  RunList,
  RunReport,
  ShiftsResp,
  TimelineResp,
} from './reports.types'
import { fmtLocal } from './reports.types'

const ReportsTrendsCharts = lazy(() => import('./reportsCharts').then(module => ({ default: module.ReportsTrendsCharts })))
const ReportsParetoCharts = lazy(() => import('./reportsCharts').then(module => ({ default: module.ReportsParetoCharts })))
const ReportsExplainCharts = lazy(() => import('./reportsCharts').then(module => ({ default: module.ReportsExplainCharts })))

function ReportsChartFallback({ title, hint = 'Loading chart module…' }:{ title: string, hint?: string }){
  return (
    <div className="cardSub" aria-live="polite">
      <div className="cardTitle reportsSubTitle">{title}</div>
      <div className="hint">{hint}</div>
      <div style={{ marginTop: 10 }}><SkeletonCard lines={4} /></div>
    </div>
  )
}

function ReportsToolbar({
  view,
  setView,
  days,
  setDays,
}: {
  view: ReportsView
  setView: (view: ReportsView) => void
  days: number
  setDays: (days: number) => void
}){
  return (
    <div className="reportsToolbar">
      <div className="reportsToolbarGroup">
        <Pill tone="info">View</Pill>
        <UiChip selected={view==='runs'} onClick={()=>setView('runs')}>Runs</UiChip>
        <UiChip selected={view==='shifts'} onClick={()=>setView('shifts')}>Shift summary</UiChip>
        <UiChip selected={view==='trends'} onClick={()=>setView('trends')}>Shift/Day/Week trends</UiChip>
        <UiChip selected={view==='pareto'} onClick={()=>setView('pareto')}>Pareto</UiChip>
        <UiChip selected={view==='explain'} onClick={()=>setView('explain')}>Explain why</UiChip>
        <UiChip selected={view==='insights'} onClick={()=>setView('insights')}>Batch & recipe</UiChip>
        <UiChip selected={view==='changeovers'} onClick={()=>setView('changeovers')}>Changeovers</UiChip>
        <UiChip selected={view==='improvement'} onClick={()=>setView('improvement')}>Improvement</UiChip>
      </div>
      <div className="reportsToolbarGroup reportsToolbarGroupEnd">
        <Pill tone="info">Range</Pill>
        {[1,7,30,90].map(option => (
          <button key={option} className={`chip ${days===option ? 'chip-selected':''}`} onClick={()=>setDays(option)}>{option}d</button>
        ))}
      </div>
    </div>
  )
}

function SectionIntro({ title, hint, actions }:{ title: string, hint?: string, actions?: React.ReactNode }){
  return (
    <div className="reportsSectionIntro">
      <div>
        <div className="cardTitle">{title}</div>
        {hint && <div className="hint reportsSectionHint">{hint}</div>}
      </div>
      {actions && <div className="reportsSectionActions">{actions}</div>}
    </div>
  )
}

function runTone(status: string): 'neutral'|'good'|'warn'{
  if(status === 'Running') return 'good'
  if(status === 'Closed') return 'neutral'
  return 'warn'
}

type DecisionTone = 'good'|'warn'|'bad'|'info'

function asNumber(value: unknown, fallback = 0){
  const n = Number(value)
  return Number.isFinite(n) ? n : fallback
}

function pct(value: unknown, digits = 1){
  return `${(asNumber(value) * 100).toFixed(digits)}%`
}

function signedPp(value: number){
  const sign = value > 0 ? '+' : ''
  return `${sign}${(value * 100).toFixed(1)} pp`
}

function eur(value: unknown){
  return `EUR ${asNumber(value).toFixed(2)}`
}

function oeeTone(value: unknown): DecisionTone{
  const n = asNumber(value)
  if(n >= 0.85) return 'good'
  if(n >= 0.65) return 'warn'
  return 'bad'
}

function defectTone(value: unknown): DecisionTone{
  const n = asNumber(value)
  if(n <= 0.02) return 'good'
  if(n <= 0.05) return 'warn'
  return 'bad'
}

function DecisionCard({ tone = 'info', title, value, meta, children }:{
  tone?: DecisionTone
  title: React.ReactNode
  value?: React.ReactNode
  meta?: React.ReactNode
  children?: React.ReactNode
}){
  return (
    <div className={`decisionCard decisionCard-${tone}`}>
      <div className="decisionCardTitle">{title}</div>
      {value != null ? <div className="decisionCardValue">{value}</div> : null}
      {meta ? <div className="decisionCardMeta">{meta}</div> : null}
      {children ? <div className="decisionCardBody">{children}</div> : null}
    </div>
  )
}

function DecisionPanel({ title, subtitle, children }:{ title: React.ReactNode, subtitle?: React.ReactNode, children: React.ReactNode }){
  return (
    <div className="decisionPanel">
      <div className="reportsSubHeader">
        <div>
          <div className="cardTitle reportsSubTitle">{title}</div>
          {subtitle ? <div className="hint reportsSectionHint">{subtitle}</div> : null}
        </div>
      </div>
      <div className="decisionGrid">{children}</div>
    </div>
  )
}

function EmptyReportHint({ title = 'No data yet', message = 'This report has no matching rows for the selected range.' }:{ title?: string, message?: string }){
  return (
    <div className="emptyInline">
      <b>{title}</b>
      <span>{message}</span>
    </div>
  )
}

function buildRunReportSignals(report: RunReport){
  const segments = Array.isArray(report.oee?.totals?.segments) ? report.oee.totals.segments : []
  const worstSegment = segments
    .slice()
    .sort((a:any, b:any) => asNumber(a.oee) - asNumber(b.oee))[0]
  const defectRate = asNumber(report.counts.visDefectRate)
  const totalOee = asNumber(report.oee?.totals?.totalOee)
  const totalLoss = asNumber(report.oee?.totals?.extras?.lossMoney?.totalLossCost)
  const giveawayKg = asNumber(report.waste.packagingGiveawayKg)
  const manualSortUnits = asNumber(report.waste.manualSortLossUnits)
  const signals = [
    {
      tone: oeeTone(totalOee),
      title: 'Run health',
      value: pct(totalOee),
      meta: totalOee >= 0.85 ? 'Stable against the 85% operating guide.' : 'Below the 85% operating guide; inspect the largest APQ loss first.',
    },
    worstSegment ? {
      tone: oeeTone(worstSegment.oee),
      title: `Weakest segment S${worstSegment.segmentId}`,
      value: pct(worstSegment.oee),
      meta: `A ${pct(worstSegment.availability)} · P ${pct(worstSegment.performance)} · Q ${pct(worstSegment.quality)}`,
    } : null,
    {
      tone: defectTone(defectRate),
      title: 'VIS defect pressure',
      value: pct(defectRate),
      meta: `${report.counts.defects}/${report.counts.visTotal ?? 0} inspected pieces.`,
    },
    {
      tone: giveawayKg > 0 ? 'warn' as DecisionTone : 'good' as DecisionTone,
      title: 'Packaging giveaway',
      value: `${giveawayKg.toFixed(3)} kg`,
      meta: giveawayKg > 0 ? 'Review fill/weight controls and underweight box count.' : 'No giveaway recorded in this run.',
    },
    {
      tone: totalLoss > 0 ? 'warn' as DecisionTone : 'good' as DecisionTone,
      title: 'Monetized loss',
      value: eur(totalLoss),
      meta: `Manual sort ${manualSortUnits.toFixed(2)} u · mix scrap ${asNumber(report.waste.mixScrapUnits).toFixed(2)} u.`,
    },
  ].filter(Boolean) as Array<{ tone: DecisionTone, title: string, value: string, meta: string }>

  return signals.slice(0, 5)
}

function TrendInsightStrip({ period, defectMap }:{ period: PeriodResp, defectMap: Record<string, { label: string, category: string }> }){
  const buckets = period.buckets ?? []
  const latest = buckets[buckets.length - 1]
  const previous = buckets[buckets.length - 2]
  const best = buckets.slice().sort((a, b) => asNumber(b.oeeAvg) - asNumber(a.oeeAvg))[0]
  const worst = buckets.slice().sort((a, b) => asNumber(a.oeeAvg) - asNumber(b.oeeAvg))[0]
  const oeeDelta = latest && previous ? asNumber(latest.oeeAvg) - asNumber(previous.oeeAvg) : 0
  const topDefect = latest?.topDefects?.[0]
  const topDowntime = latest?.topDowntime?.[0]

  if(!latest){
    return <EmptyReportHint title="No trend buckets" message="There are no trend buckets in the selected period." />
  }

  return (
    <DecisionPanel title="Trend readout" subtitle="Latest bucket, previous comparison, and top loss signals from the selected period.">
      <DecisionCard
        tone={oeeTone(latest.oeeAvg)}
        title={`Latest ${period.group}`}
        value={pct(latest.oeeAvg)}
        meta={previous ? `Change vs previous: ${signedPp(oeeDelta)}` : 'Only one bucket available.'}
      />
      <DecisionCard
        tone={oeeDelta >= 0 ? 'good' : 'warn'}
        title="Best vs weakest bucket"
        value={best && worst ? `${best.label} / ${worst.label}` : '—'}
        meta={best && worst ? `${pct(best.oeeAvg)} best · ${pct(worst.oeeAvg)} weakest` : 'Not enough buckets to compare.'}
      />
      <DecisionCard
        tone={defectTone(latest.defectRate)}
        title="Latest defect signal"
        value={topDefect ? `${defectMap[topDefect.code]?.label ?? topDefect.code}` : 'No top defect'}
        meta={topDefect ? `${topDefect.count} defects · rate ${pct(latest.defectRate)}` : `Rate ${pct(latest.defectRate)}`}
      />
      <DecisionCard
        tone={topDowntime ? 'warn' : 'good'}
        title="Latest downtime signal"
        value={topDowntime ? topDowntime.code : 'No downtime'}
        meta={topDowntime ? `${asNumber(topDowntime.minutes).toFixed(1)} minutes in latest bucket.` : 'No downtime reason ranked in latest bucket.'}
      />
    </DecisionPanel>
  )
}

function ParetoActionPanel({ pd, pf, defectMap }:{ pd: ParetoDowntime, pf: ParetoDefects, defectMap: Record<string, { label: string, category: string }> }){
  const topDowntime = pd.items?.[0]
  const topDefect = pf.items?.[0]
  const totalDowntimeCost = (pd.items ?? []).reduce((sum, item) => sum + asNumber(item.cost), 0)
  const likelyCause = topDefect?.likelyCauses?.[0]

  return (
    <DecisionPanel title="Pareto action focus" subtitle="Use these cards to pick the first investigation before drilling into the tables.">
      <DecisionCard
        tone={topDowntime ? 'warn' : 'good'}
        title="Largest downtime reason"
        value={topDowntime?.code ?? 'None'}
        meta={topDowntime ? `${asNumber(topDowntime.minutes).toFixed(1)} min · ${eur(topDowntime.cost)}` : 'No downtime rows returned.'}
      />
      <DecisionCard
        tone={totalDowntimeCost > 0 ? 'warn' : 'good'}
        title="Downtime cost estimate"
        value={eur(totalDowntimeCost)}
        meta="Sum of downtime Pareto rows in the selected range."
      />
      <DecisionCard
        tone={topDefect ? defectTone(asNumber(topDefect.count) / Math.max(1, (pf.items ?? []).reduce((sum, item) => sum + asNumber(item.count), 0))) : 'good'}
        title="Largest defect mode"
        value={topDefect ? (defectMap[topDefect.code]?.label ?? topDefect.label) : 'None'}
        meta={topDefect ? `${topDefect.count} pieces · avg S3 ${asNumber(topDefect.avgSpeedSeg3).toFixed(3)} m/s` : 'No defect rows returned.'}
      />
      <DecisionCard
        tone={likelyCause ? 'info' : 'good'}
        title="Likely preceding event"
        value={likelyCause?.reasonCode ?? 'No signal'}
        meta={likelyCause ? `${asNumber(likelyCause.avgMinutesBefore).toFixed(1)} min before · confidence ${likelyCause.confidence}` : 'No preceding event pattern available.'}
      />
    </DecisionPanel>
  )
}

function ImprovementSummaryPanel({ giveaway, recipeCompliance, productBenchmark }:{
  giveaway: GiveawayResp
  recipeCompliance: RecipeComplianceResp
  productBenchmark: ProductBenchmarkResp | null
}){
  const giveawayItems = giveaway.items ?? []
  const recipeItems = recipeCompliance.items ?? []
  const benchmarkItems = productBenchmark?.items ?? []
  const totalGiveawayCost = giveawayItems.reduce((sum:any, item:any) => sum + asNumber(item.giveawayCost), 0)
  const worstGiveaway = giveawayItems.slice().sort((a:any, b:any) => asNumber(b.giveawayCost) - asNumber(a.giveawayCost))[0]
  const topRecipeDrift = recipeItems.slice().sort((a:any, b:any) => Math.abs(asNumber(b.meanDeviationPct)) - Math.abs(asNumber(a.meanDeviationPct)))[0]
  const latestBenchmark = benchmarkItems[benchmarkItems.length - 1]
  const previousBenchmark = benchmarkItems[benchmarkItems.length - 2]
  const benchmarkDelta = latestBenchmark && previousBenchmark ? asNumber(latestBenchmark.oee) - asNumber(previousBenchmark.oee) : 0

  return (
    <DecisionPanel title="Improvement opportunities" subtitle="Aggregates the report tables into business-oriented improvement signals.">
      <DecisionCard
        tone={totalGiveawayCost > 0 ? 'warn' : 'good'}
        title="Giveaway value at risk"
        value={eur(totalGiveawayCost)}
        meta={`${giveawayItems.length} runs in the selected range.`}
      />
      <DecisionCard
        tone={worstGiveaway ? 'warn' : 'good'}
        title="Worst giveaway run"
        value={worstGiveaway ? `${asNumber(worstGiveaway.giveawayKg).toFixed(3)} kg` : 'None'}
        meta={worstGiveaway ? `${worstGiveaway.product?.code ?? 'Product'} · ${fmtLocal(worstGiveaway.startUtc)}` : 'No giveaway rows returned.'}
      />
      <DecisionCard
        tone={topRecipeDrift ? 'warn' : 'good'}
        title="Largest recipe drift"
        value={topRecipeDrift ? `${topRecipeDrift.ingredientCode} ${asNumber(topRecipeDrift.meanDeviationPct).toFixed(2)}%` : 'None'}
        meta={topRecipeDrift ? `${topRecipeDrift.sampleCount} samples · worst ${asNumber(topRecipeDrift.worstDeviationPct).toFixed(2)}%` : 'No recipe variance rows returned.'}
      />
      <DecisionCard
        tone={benchmarkDelta >= 0 ? 'good' : 'warn'}
        title="Latest product benchmark"
        value={latestBenchmark ? pct(latestBenchmark.oee) : 'No benchmark'}
        meta={latestBenchmark && previousBenchmark ? `Delta vs previous run ${signedPp(benchmarkDelta)}` : 'Need at least two benchmark rows for a trend.'}
      />
    </DecisionPanel>
  )
}

export function ReportsHeader(props: React.ComponentProps<typeof ReportsToolbar>){
  return <ReportsToolbar {...props} />
}

export function RunsView({
  list,
  openId,
  setOpenId,
  report,
  loadingReport,
  downloadCsv,
  downloadPdf,
  buckets20,
  loadingBuckets20,
  onOpenExplain,
  onOpenInsights,
}: {
  list: RunList | null
  openId: string | null
  setOpenId: (id: string | null) => void
  report: RunReport | null
  loadingReport: boolean
  downloadCsv: () => Promise<void>
  downloadPdf: () => Promise<void>
  buckets20: Buckets20Report | null
  loadingBuckets20: boolean
  onOpenExplain: () => void
  onOpenInsights: () => void
}){
  const runs = list?.runs ?? []

  const runColumns: DataTableColumn<any>[] = [
    { key: 'start', header: 'Start (local)', width: '18%', render: r => new Date(r.startUtc).toLocaleString() },
    { key: 'product', header: 'Product', width: '26%', render: r => <><b>{r.product.code}</b> <span className="muted">{r.product.name}</span></> },
    { key: 'status', header: 'Status', width: '12%', render: r => <Pill tone={runTone(r.status)}>{r.status}</Pill> },
    { key: 'p3', header: 'P3', align: 'right', width: '8%', render: r => r.kpi.p3Count },
    {
      key: 'defects', header: 'Defects', width: '16%', render: r => (
        <div>
          {r.kpi.defects} / {r.kpi.visTotal ?? '—'}
          <div className="miniSub">rate {(r.kpi.visDefectRate!=null)?`${Math.round(r.kpi.visDefectRate*1000)/10}%`:'est.'}</div>
        </div>
      )
    },
    { key: 'mixScrap', header: 'Mix scrap (u)', align: 'right', width: '12%', render: r => r.kpi.mixScrapUnits.toFixed(2) },
    {
      key: 'actions', header: 'Actions', align: 'right', width: '8%', render: r => (
        <Button tone={openId===r.id ? 'primary' : 'ghost'} size="sm" onClick={() => setOpenId(r.id)}>
          {openId===r.id ? 'Selected' : 'Open'}
        </Button>
      )
    },
  ]

  const oeeColumns: DataTableColumn<any>[] = [
    { key: 'segment', header: 'Seg', width: '8%', render: s => <b>S{s.segmentId}</b> },
    { key: 'availability', header: 'A', align: 'right', width: '9%', render: s => s.availability.toFixed(3) },
    { key: 'performance', header: 'P', align: 'right', width: '9%', render: s => s.performance.toFixed(3) },
    { key: 'quality', header: 'Q', align: 'right', width: '9%', render: s => s.quality.toFixed(3) },
    { key: 'oee', header: 'OEE', align: 'right', width: '9%', render: s => <b>{s.oee.toFixed(3)}</b> },
    { key: 'availabilityLoss', header: 'Avail loss (min)', align: 'right', width: '12%', render: s => s.waterfall.availabilityLossMin.toFixed(2) },
    { key: 'performanceLoss', header: 'Perf loss (u)', align: 'right', width: '12%', render: s => s.waterfall.performanceLossUnits.toFixed(2) },
    { key: 'qualityLoss', header: 'Qual loss (u)', align: 'right', width: '12%', render: s => s.waterfall.qualityLossUnits.toFixed(2) },
    { key: 'speedLoss', header: 'Speed loss €', align: 'right', width: '10%', render: s => `€${s.monetization.speedLossValue.toFixed(2)}` },
    { key: 'downtimeLoss', header: 'Down loss €', align: 'right', width: '10%', render: s => `€${(s.monetization.downtimeLossCost ?? 0).toFixed(2)}` },
    { key: 'qualityLossCost', header: 'Qual loss €', align: 'right', width: '10%', render: s => `€${(s.monetization.qualityLossCost ?? 0).toFixed(2)}` },
    { key: 'totalLoss', header: 'Total loss €', align: 'right', width: '10%', render: s => <b>{`€${(s.monetization.totalLossCost ?? s.monetization.speedLossValue ?? 0).toFixed(2)}`}</b> },
  ]

  const batchColumns: DataTableColumn<any>[] = [
    { key: 'batchNumber', header: '#', align: 'right', width: '6%', render: b => b.batchNumber },
    { key: 'status', header: 'Status', width: '12%', render: b => b.status },
    { key: 'mixed', header: 'Mixed', width: '21%', render: b => b.mixedAtUtc ? new Date(b.mixedAtUtc).toLocaleString() : '-' },
    { key: 'added', header: 'Added to line', width: '21%', render: b => b.addedToLineAtUtc ? new Date(b.addedToLineAtUtc).toLocaleString() : '-' },
    { key: 'proofing', header: 'Proofing', align: 'right', width: '10%', render: b => b.proofingActualMinutes ?? '-' },
    { key: 'disposition', header: 'Disposition', width: '16%', render: b => b.disposition },
    { key: 'discard', header: 'Discard kg', align: 'right', width: '14%', render: b => b.discardAmountKg ?? '-' },
  ]

  return (
    <div className="grid2">
      <div className="card">
        <SectionIntro title="Runs" hint="Click a run to open the report" />
        {!list ? (
          <div style={{ paddingTop: 12 }}><SkeletonCard lines={6} /></div>
        ) : (
          <div style={{ marginTop: 12 }}>
            <DataTable
              ariaLabel="Production runs"
              columns={runColumns}
              rows={runs}
              getRowKey={r => r.id}
              rowClassName={r => openId===r.id ? 'reportsRowActive' : undefined}
              empty={<EmptyReportHint title="No recent runs" message="No production runs were found in the selected date range." />}
            />
          </div>
        )}
      </div>

      <div className="card">
        <SectionIntro title="Run report" hint={!openId ? 'Select a run from the list.' : undefined} />
        {loadingReport && <div style={{ marginTop: 10 }}><SkeletonCard lines={6} /></div>}
        {report && (
          <>
            <div className="reportsSummaryHead">
              <div>
                <div className="reportsSummaryTitle">{report.run.product.code} — {report.run.product.name}</div>
                <div className="muted">Run {report.run.id}</div>
              </div>
              <div className="reportsSectionActions">
                <Button onClick={downloadCsv}>Download OEE CSV</Button>
                <Button onClick={downloadPdf}>Download PDF</Button>
                <Button tone="ghost" onClick={()=>setOpenId(null)}>Close</Button>
              </div>
            </div>

            <div className="grid3" style={{ marginTop: 12 }}>
              <div className="mini">
                <div className="miniLabel">Counts</div>
                <div className="miniValue">P1 {report.counts.p1Count} · P2 {report.counts.p2Count} · P3 {report.counts.p3Count}</div>
                <div className="miniSub">VIS defects {report.counts.defects} / {report.counts.visTotal ?? '—'} • rate {(report.counts.visDefectRate!=null)?`${Math.round(report.counts.visDefectRate*1000)/10}%`:'est.'}</div>
              </div>
              <div className="mini">
                <div className="miniLabel">Out of tolerance</div>
                <div className="miniValue">P1 {report.oot.p1} · P2 {report.oot.p2} · P3 {report.oot.p3}</div>
                <div className="miniSub">Dims/Vol/Weight</div>
              </div>
              <div className="mini">
                <div className="miniLabel">Mix scrap</div>
                <div className="miniValue">{report.waste.mixScrapUnits.toFixed(2)} u</div>
                <div className="miniSub">{report.waste.mixScrapKg.toFixed(3)} kg · €{report.waste.mixScrapValue.toFixed(2)}</div>
              </div>
              <div className="mini">
                <div className="miniLabel">Manual sort loss</div>
                <div className="miniValue">{Number(report.waste.manualSortLossUnits ?? 0).toFixed(2)} u</div>
                <div className="miniSub">VIS → P3 loss · €{Number(report.waste.manualSortLossValue ?? 0).toFixed(2)}</div>
              </div>
              <div className="mini">
                <div className="miniLabel">Packaging loss</div>
                <div className="miniValue">{Number(report.waste.packagingGiveawayKg ?? 0).toFixed(3)} kg giveaway</div>
                <div className="miniSub">Underweight boxes {Number(report.waste.underweightBoxCount ?? 0).toFixed(0)} · full-box loss {Number(report.waste.underweightFullBoxLossUnits ?? 0).toFixed(2)} u</div>
              </div>
            </div>

            <DecisionPanel
              title="What needs attention"
              subtitle="Generated from the selected run report so operators and managers can see the next practical focus quickly."
            >
              {buildRunReportSignals(report).map(signal => (
                <DecisionCard key={signal.title} tone={signal.tone} title={signal.title} value={signal.value} meta={signal.meta} />
              ))}
            </DecisionPanel>

            <div className="cardSub" style={{ marginTop: 14 }}>
              <div className="reportsSubHeader">
                <div className="cardTitle reportsSubTitle">OEE (totals)</div>
                <div className="hint">Total OEE: <b>{report.oee.totals.totalOee.toFixed(3)}</b></div>
              </div>
              <div className="hint">Packaging giveaway above min: {report.oee.totals.extras.giveawayKg.toFixed(3)} kg · Manual sort loss {Number(report.oee.totals.extras.manualSortLoss?.lossUnits ?? 0).toFixed(2)} u · Process loss Δ {report.oee.totals.extras.processLoss.delta_g.toFixed(2)} g · Total loss €{(report.oee.totals.extras.lossMoney?.totalLossCost ?? 0).toFixed(2)}</div>
              <div style={{ marginTop: 8 }}>
                <DataTable
                  ariaLabel="OEE totals by segment"
                  columns={oeeColumns}
                  rows={report.oee.totals.segments}
                  getRowKey={s => s.segmentId}
                  empty={<EmptyReportHint title="No OEE segments" message="The OEE engine did not return segment rows for this run." />}
                />
              </div>
            </div>

            <div className="cardSub" style={{ marginTop: 14 }}>
              <div className="cardTitle reportsSubTitle">Batches</div>
              <div style={{ marginTop: 8 }}>
                <DataTable
                  ariaLabel="Run batches"
                  columns={batchColumns}
                  rows={report.batches}
                  getRowKey={b => b.id}
                  empty={<EmptyReportHint title="No batches recorded" message="This run has no batch records yet." />}
                />
              </div>
            </div>

            <div className="cardSub" style={{ marginTop: 14 }}>
              <div className="cardTitle reportsSubTitle">Analytics buckets (20 min)</div>
              <div className="hint">Persisted rollups for this run (all buckets, not just the last 12).</div>

              {loadingBuckets20 && <div style={{ marginTop: 10 }}><SkeletonCard lines={3} /></div>}
              {(!loadingBuckets20 && (!buckets20 || (buckets20.buckets?.length ?? 0) === 0)) && (
                <div className="hint" style={{ marginTop: 10 }}>No buckets available yet.</div>
              )}

              {buckets20 && (buckets20.buckets?.length ?? 0) > 0 && (
                <div className="reportsBucketList">
                  {buckets20.buckets.map((bucket:any) => (
                    <div key={bucket.id} className="reportsBucketCard">
                      <div className="reportsBucketRow">
                        <div><b>{new Date(bucket.bucketStartUtc).toLocaleTimeString([], {hour:'2-digit', minute:'2-digit'})}–{new Date(bucket.bucketEndUtc).toLocaleTimeString([], {hour:'2-digit', minute:'2-digit'})}</b>
                          <span className="muted"> · pieces {bucket.p1StartPieceSeq}…{bucket.p1EndPieceSeq}</span>
                        </div>
                        <div className="muted">P1 {bucket.counts?.p1Count ?? bucket.p1PieceCount} · P2 {bucket.counts?.p2Count ?? bucket.p2PieceCount} · VIS {bucket.counts?.visCount ?? 0} · P3 {bucket.counts?.p3Count ?? 0}</div>
                      </div>
                      <div className="muted reportsBucketMeta">
                        P1/h {(bucket.piecesPerHour?.p1PiecesPerHour ?? null) == null ? '—' : Number(bucket.piecesPerHour.p1PiecesPerHour).toFixed(0)} · P3/h {(bucket.piecesPerHour?.p3PiecesPerHour ?? null) == null ? '—' : Number(bucket.piecesPerHour.p3PiecesPerHour).toFixed(0)} · Packaged/h {(bucket.piecesPerHour?.packagedPiecesPerHour ?? null) == null ? '—' : Number(bucket.piecesPerHour.packagedPiecesPerHour).toFixed(0)} · Manual sort {bucket.counts?.manualSortLossCount ?? '—'} ({bucket.counts?.manualSortLossPct == null ? '—' : `${Number(bucket.counts.manualSortLossPct).toFixed(1)}%`})
                      </div>
                      <div className="muted reportsBucketMeta">
                        Box avg {bucket.packaging?.averageBoxWeightG == null ? '—' : `${Number(bucket.packaging.averageBoxWeightG).toFixed(1)}g`} · Over min {bucket.packaging?.averageOverMinimumG == null ? '—' : `${Number(bucket.packaging.averageOverMinimumG).toFixed(1)}g`} · Total over min {bucket.packaging?.totalOverMinimumKg == null ? '—' : `${Number(bucket.packaging.totalOverMinimumKg).toFixed(3)}kg`} · Underweight {bucket.packaging?.underweightBoxCount ?? '—'} · Packaging {bucket.packaging?.packagingStatus ?? '—'}
                      </div>
                      <div className="muted reportsBucketMeta">VIS Pareto top: {(bucket.vis?.pareto ?? []).slice(0,3).map((x:any)=>`${x.defectType} (${x.count})`).join(', ') || '—'}</div>
                    </div>
                  ))}
                </div>
              )}
            </div>

            <div className="row" style={{ marginTop: 12 }}>
              <Button onClick={onOpenExplain}>Explain why</Button>
              <Button onClick={onOpenInsights}>Batch & recipe</Button>
            </div>
          </>
        )}
      </div>
    </div>
  )
}


export function ShiftsView({
  shifts,
  defectMap,
}: {
  shifts: ShiftsResp | null
  defectMap: Record<string, { label: string, category: string }>
}){
  const shiftColumns: DataTableColumn<any>[] = [
    { key: 'shift', header: 'Shift', width: '16%', render: item => <><b>{item.shiftCode}</b> <span className="muted">{item.shiftName}</span><div className="miniSub">{new Date(item.shiftStartUtc).toLocaleString()}</div></> },
    { key: 'runs', header: 'Runs', align: 'right', width: '7%', render: item => item.runCount },
    { key: 'oee', header: 'OEE', align: 'right', width: '9%', render: item => <b>{Number(item.oee).toFixed(3)}</b> },
    { key: 'trend', header: '7d trend', align: 'right', width: '10%', render: item => item.oeeDeltaVsPrior7 == null ? '—' : `${item.trend} ${(item.oeeDeltaVsPrior7*100).toFixed(1)}pp` },
    { key: 'apq', header: 'A/P/Q', width: '14%', render: item => `${Number(item.availability).toFixed(2)} / ${Number(item.performance).toFixed(2)} / ${Number(item.quality).toFixed(2)}` },
    { key: 'defects', header: 'Defects', width: '14%', render: item => `${item.defectTotal}/${item.visTotal} (${(item.defectRate*100).toFixed(1)}%)` },
    { key: 'giveaway', header: 'Giveaway', align: 'right', width: '10%', render: item => `${Number(item.giveawayKg).toFixed(3)} kg` },
    { key: 'downtime', header: 'Downtime', width: '10%', render: item => `${Number(item.downtimeMinutes).toFixed(1)} min` },
    { key: 'top', header: 'Top loss signals', width: '20%', render: item => {
      const downtime = (item.topDowntime ?? []).slice(0,2).map((x:any)=>`${x.code} ${Number(x.minutes).toFixed(1)}m`).join(', ')
      const defectCode = item.topDefect?.code
      const defect = defectCode ? `${defectMap[defectCode]?.label ?? defectCode} (${item.topDefect.count})` : ''
      return <span className="muted">{[downtime, defect].filter(Boolean).join(' · ') || '—'}</span>
    } },
  ]

  return (
    <div className="card">
      <SectionIntro title="Shift summary" hint="Configured plant shifts from ShiftCalendar; compares each shift against the previous seven same shift slots." />
      {!shifts && <div style={{ marginTop: 12 }}><SkeletonCard lines={6} /></div>}
      {shifts && (
        <div style={{ marginTop: 12 }}>
          <DataTable
            ariaLabel="Shift summary"
            columns={shiftColumns}
            rows={shifts.shifts}
            getRowKey={item => item.key}
            empty={<EmptyReportHint title="No shift rows" message="No configured shift activity was found in the selected range." />}
          />
        </div>
      )}
    </div>
  )
}

export function TrendsView({
  period,
  group,
  setGroup,
  defectMap,
}: {
  period: PeriodResp | null
  group: ReportsGroup
  setGroup: (group: ReportsGroup) => void
  defectMap: Record<string, { label: string, category: string }>
}){
  const trendData = (period?.buckets ?? []).map(bucket => ({
    label: bucket.label,
    oee: bucket.oeeAvg,
    defectRate: bucket.defectRate,
    mixScrap: bucket.mixScrapUnits,
    giveaway: bucket.giveawayKg,
  }))

  const trendColumns: DataTableColumn<any>[] = [
    { key: 'bucket', header: 'Bucket', width: '13%', render: bucket => <b>{bucket.label}</b> },
    { key: 'runs', header: 'Runs', align: 'right', width: '7%', render: bucket => bucket.runCount },
    { key: 'oee', header: 'OEE avg', align: 'right', width: '9%', render: bucket => Number(bucket.oeeAvg).toFixed(3) },
    { key: 'defectRate', header: 'Defect rate', align: 'right', width: '10%', render: bucket => Number(bucket.defectRate).toFixed(3) },
    { key: 'mixScrap', header: 'Mix scrap (u)', align: 'right', width: '11%', render: bucket => Number(bucket.mixScrapUnits).toFixed(2) },
    { key: 'giveaway', header: 'Giveaway (kg)', align: 'right', width: '11%', render: bucket => Number(bucket.giveawayKg).toFixed(3) },
    { key: 'downtime', header: 'Top downtime', width: '18%', render: bucket => bucket.topDowntime.map((x:any) => `${x.code} ${x.minutes.toFixed(1)}m`).join(', ') || '—' },
    { key: 'defects', header: 'Top defects', width: '21%', render: bucket => bucket.topDefects.map((x:any) => `${defectMap[x.code]?.label ?? x.code} (${x.count})`).join(', ') || '—' },
  ]

  return (
    <div className="card">
      <SectionIntro
        title="Trends"
        hint="Shift schedule default: 06-14 / 14-22 / 22-06 (local)"
        actions={(
          <>
            <Pill tone="info">Group</Pill>
            <UiChip selected={group==='shift'} onClick={()=>setGroup('shift')}>Shift</UiChip>
            <UiChip selected={group==='day'} onClick={()=>setGroup('day')}>Day</UiChip>
            <UiChip selected={group==='week'} onClick={()=>setGroup('week')}>Week</UiChip>
          </>
        )}
      />

      {!period && <div className="hint" style={{ marginTop: 12 }}>Loading…</div>}
      {period && (
        <>
          <TrendInsightStrip period={period} defectMap={defectMap} />

          <DeferredRender fallback={<div className="grid2" style={{ marginTop: 12 }}><ReportsChartFallback title="OEE & Defects" /><ReportsChartFallback title="Waste & Giveaway" /></div>}>
            <Suspense fallback={<div className="grid2" style={{ marginTop: 12 }}><ReportsChartFallback title="OEE & Defects" /><ReportsChartFallback title="Waste & Giveaway" /></div>}>
              <ReportsTrendsCharts trendData={trendData} />
            </Suspense>
          </DeferredRender>

          <div style={{ marginTop: 12 }}>
            <DataTable
              ariaLabel="Trend buckets"
              columns={trendColumns}
              rows={period.buckets}
              getRowKey={bucket => bucket.key}
              empty={<EmptyReportHint title="No trend buckets" message="No trend data was returned for this range/grouping." />}
            />
          </div>
        </>
      )}
    </div>
  )
}

export function ParetoView({
  pd,
  pf,
  defectMap,
}: {
  pd: ParetoDowntime | null
  pf: ParetoDefects | null
  defectMap: Record<string, { label: string, category: string }>
}){
  const paretoDowntimeData = (pd?.items ?? []).slice(0,10).map(x => ({ name: x.code, minutes: x.minutes, cost: x.cost }))
  const paretoDefectData = (pf?.items ?? []).slice(0,10).map(x => ({ name: defectMap[x.code]?.label ?? x.label, count: x.count }))

  const downtimeColumns: DataTableColumn<any>[] = [
    { key: 'reason', header: 'Reason', width: '50%', render: item => <b>{item.code}</b> },
    { key: 'minutes', header: 'Minutes', align: 'right', width: '20%', render: item => item.minutes.toFixed(2) },
    { key: 'cost', header: 'Cost', align: 'right', width: '30%', render: item => `€${item.cost.toFixed(2)}` },
  ]

  const defectColumns: DataTableColumn<any>[] = [
    { key: 'defect', header: 'Defect', width: '38%', render: item => <b>{defectMap[item.code]?.label ?? item.label}</b> },
    { key: 'category', header: 'Category', width: '22%', render: item => item.category },
    { key: 'count', header: 'Count', align: 'right', width: '15%', render: item => item.count },
    { key: 'avgSpeed', header: 'Avg seg3 speed', align: 'right', width: '20%', render: item => `${Number(item.avgSpeedSeg3).toFixed(3)} m/s` },
    { key: 'likely', header: 'Likely preceding event', width: '25%', render: item => (item.likelyCauses ?? []).slice(0,1).map((x:any)=>`${x.reasonCode} ${Number(x.avgMinutesBefore).toFixed(1)}m prior`).join(', ') || '—' },
  ]

  return (
    <div className="grid2">
      <div className="card">
        <SectionIntro title="Downtime Pareto" />
        {!pd && <div style={{ marginTop: 10 }}><SkeletonCard lines={5} /></div>}
        {pd && (
          <>
            <DeferredRender fallback={<ReportsChartFallback title="Downtime Pareto chart" />}><Suspense fallback={<ReportsChartFallback title="Downtime Pareto chart" />}><ReportsParetoCharts kind="downtime" data={paretoDowntimeData} /></Suspense></DeferredRender>
            <div style={{ marginTop: 12 }}>
              <DataTable
                ariaLabel="Downtime pareto"
                columns={downtimeColumns}
                rows={pd.items.slice(0,15)}
                getRowKey={item => item.code}
                empty={<EmptyReportHint title="No downtime Pareto" message="No downtime reason rows were returned for this range." />}
              />
            </div>
          </>
        )}
      </div>

      <div className="card">
        <SectionIntro title="Defect Pareto" />
        {!pf && <div style={{ marginTop: 10 }}><SkeletonCard lines={5} /></div>}
        {pf && (
          <>
            <DeferredRender fallback={<ReportsChartFallback title="Defect Pareto chart" />}><Suspense fallback={<ReportsChartFallback title="Defect Pareto chart" />}><ReportsParetoCharts kind="defects" data={paretoDefectData} /></Suspense></DeferredRender>
            <div style={{ marginTop: 12 }}>
              <DataTable
                ariaLabel="Defect pareto"
                columns={defectColumns}
                rows={pf.items.slice(0,15)}
                getRowKey={item => item.code}
                empty={<EmptyReportHint title="No defect Pareto" message="No defect rows were returned for this range." />}
              />
            </div>
          </>
        )}
      </div>
      {pd && pf ? <div className="reportsWide"><ParetoActionPanel pd={pd} pf={pf} defectMap={defectMap} /></div> : null}
    </div>
  )
}

export function ExplainView({
  openId,
  timeline,
  onBackToRuns,
}: {
  openId: string | null
  timeline: TimelineResp | null
  onBackToRuns: () => void
}){
  const chartData = timeline?.buckets.map(bucket => ({
    t: bucket.bucketStartUtc,
    defects: bucket.defects,
    speed: bucket.seg3AvgSpeed,
    growth: bucket.p2GrowthDeltaHeightMm,
    stopS3: bucket.stopMin.s3,
  })) ?? []

  const eventColumns: DataTableColumn<any>[] = [
    { key: 'time', header: 'Time', width: '22%', render: event => new Date(event.tsUtc).toLocaleString() },
    { key: 'type', header: 'Type', width: '16%', render: event => <b>{event.type}</b> },
    { key: 'reason', header: 'Reason', width: '20%', render: event => event.reasonCode ?? '—' },
    { key: 'comment', header: 'Comment', width: '42%', render: event => <span className="muted">{event.comment ?? ''}</span> },
  ]

  return (
    <div className="card">
      <SectionIntro title="Explain why" hint="Pick a run from Runs view, then come here for timeline drill-down." actions={<Button onClick={onBackToRuns}>Back to runs</Button>} />

      {!openId && <div className="hint" style={{ marginTop: 10 }}>No run selected.</div>}
      {openId && !timeline && <div style={{ marginTop: 10 }}><SkeletonCard lines={6} /></div>}
      {timeline && (
        <>
          <DeferredRender fallback={<div className="grid2" style={{ marginTop: 12 }}><ReportsChartFallback title="Defects & Speed (seg3)" /><ReportsChartFallback title="Stops & P2 growth delta" /></div>}>
            <Suspense fallback={<div className="grid2" style={{ marginTop: 12 }}><ReportsChartFallback title="Defects & Speed (seg3)" /><ReportsChartFallback title="Stops & P2 growth delta" /></div>}>
              <ReportsExplainCharts chartData={chartData} />
            </Suspense>
          </DeferredRender>

          <div className="cardSub" style={{ marginTop: 12 }}>
            <div className="cardTitle reportsSubTitle">Operator / System events</div>
            <div style={{ marginTop: 8 }}>
              <DataTable
                ariaLabel="Operator and system events"
                columns={eventColumns}
                rows={timeline.operatorEvents.slice(-50).reverse()}
                getRowKey={(event, idx) => `${event.tsUtc}-${event.type}-${idx}`}
                empty={<EmptyReportHint title="No operator events" message="This run has no operator/system events in the returned timeline." />}
              />
            </div>
          </div>
        </>
      )}
    </div>
  )
}

export function InsightsView({
  openId,
  insights,
  onBackToRuns,
}: {
  openId: string | null
  insights: InsightsResp | null
  onBackToRuns: () => void
}){
  const proofingColumns: DataTableColumn<any>[] = [
    { key: 'batch', header: 'Batch', width: '30%', render: batch => <b>#{batch.batchNumber}</b> },
    { key: 'proofing', header: 'Proofing (min)', align: 'right', width: '30%', render: batch => batch.proofingActualMinutes ?? '—' },
    { key: 'status', header: 'Status', width: '40%', render: batch => <Pill tone={batch.status==='OK' ? 'good' : (batch.status==='UNKNOWN' ? 'neutral' : 'warn')}>{batch.status}</Pill> },
  ]

  const recipeColumns: DataTableColumn<any>[] = [
    { key: 'batch', header: 'Batch', width: '12%', render: batch => <b>#{batch.batchNumber}</b> },
    { key: 'std', header: 'Std kg', align: 'right', width: '12%', render: batch => batch.totalStdKg.toFixed(3) },
    { key: 'act', header: 'Actual kg', align: 'right', width: '12%', render: batch => batch.totalActKg.toFixed(3) },
    { key: 'delta', header: 'Δ kg', align: 'right', width: '12%', render: batch => <b>{batch.deltaKg.toFixed(3)}</b> },
    {
      key: 'topDeltas', header: 'Top deltas', width: '52%', render: batch => {
        const top = (batch.lines ?? []).slice().sort((a:any,b:any)=>Math.abs(b.deltaKg)-Math.abs(a.deltaKg)).slice(0,3)
        return <span className="muted">{top.map((item:any)=>`${item.ingredient.code}: ${item.deltaKg.toFixed(3)}kg`).join(' · ')}</span>
      }
    },
  ]

  return (
    <div className="card">
      <SectionIntro title="Batch proofing + recipe variance" hint="Best-effort insights (no image retention, VIS has defect-only events)." actions={<Button onClick={onBackToRuns}>Back to runs</Button>} />

      {!openId && <div className="hint" style={{ marginTop: 10 }}>No run selected.</div>}
      {openId && !insights && <div style={{ marginTop: 10 }}><SkeletonCard lines={6} /></div>}
      {insights && (
        <>
          <div className="grid3" style={{ marginTop: 12 }}>
            <div className="mini">
              <div className="miniLabel">Proofing min/max</div>
              <div className="miniValue">{insights.proofing.min}–{insights.proofing.max} min</div>
              <div className="miniSub">Per product</div>
            </div>
            <div className="mini">
              <div className="miniLabel">Weight calibration (k)</div>
              <div className="miniValue">μ {insights.weightCalibration.meanK.toFixed(3)} · σ {insights.weightCalibration.stdK.toFixed(3)}</div>
              <div className="miniSub">Samples {insights.weightCalibration.sampleCount}</div>
            </div>
            <div className="mini">
              <div className="miniLabel">Changeover</div>
              <div className="miniValue">{insights.changeover ? `${insights.changeover.minutes} min` : '—'}</div>
              <div className="miniSub">Grey zone {insights.changeover?.greyZoneSec ?? '—'} sec</div>
            </div>
          </div>

          <div className="cardSub" style={{ marginTop: 12 }}>
            <div className="cardTitle reportsSubTitle">Proofing compliance</div>
            <div style={{ marginTop: 8 }}>
              <DataTable
                ariaLabel="Proofing compliance"
                columns={proofingColumns}
                rows={insights.proofing.batches}
                getRowKey={batch => batch.id}
                empty={<EmptyReportHint title="No proofing rows" message="No batch proofing rows were returned for this run." />}
              />
            </div>
          </div>

          <div className="cardSub" style={{ marginTop: 12 }}>
            <div className="cardTitle reportsSubTitle">Recipe variance (per batch)</div>
            <div style={{ marginTop: 8 }}>
              <DataTable
                ariaLabel="Recipe variance by batch"
                columns={recipeColumns}
                rows={insights.recipeVariance}
                getRowKey={batch => batch.batchId}
                empty={<EmptyReportHint title="No recipe variance" message="No recipe variance rows were returned for this run." />}
              />
            </div>
          </div>
        </>
      )}
    </div>
  )
}

export function ChangeoversView({ changeovers }:{ changeovers: ChangeoversResp | null }){
  const changeoverColumns: DataTableColumn<any>[] = [
    { key: 'from', header: 'From run', width: '14%', render: item => <span className="muted">{String(item.fromRunId).slice(0,8)}</span> },
    { key: 'to', header: 'To run', width: '14%', render: item => <span className="muted">{String(item.toRunId).slice(0,8)}</span> },
    { key: 'end', header: 'End', width: '24%', render: item => fmtLocal(item.fromEndUtc) },
    { key: 'start', header: 'Start', width: '24%', render: item => fmtLocal(item.toStartUtc) },
    { key: 'duration', header: 'Duration', width: '24%', render: item => <><b>{item.durationMin} min</b> <span className="muted">grey {item.greyZoneSec}s</span></> },
  ]

  return (
    <div className="card">
      <SectionIntro title="Changeover performance" />
      {!changeovers && <div style={{ marginTop: 10 }}><SkeletonCard lines={5} /></div>}
      {changeovers && (
        <div style={{ marginTop: 12 }}>
          <DataTable
            ariaLabel="Changeover performance"
            columns={changeoverColumns}
            rows={changeovers.items}
            getRowKey={(item, idx) => `${item.fromRunId}-${item.toRunId}-${idx}`}
            empty={<EmptyReportHint title="No changeovers" message="No changeover windows were found in the selected range." />}
          />
        </div>
      )}
    </div>
  )
}


export function ImprovementView({
  giveaway,
  recipeCompliance,
  productBenchmark,
}: {
  giveaway: GiveawayResp | null
  recipeCompliance: RecipeComplianceResp | null
  productBenchmark: ProductBenchmarkResp | null
}){
  const giveawayColumns: DataTableColumn<any>[] = [
    { key: 'start', header: 'Run start', width: '22%', render: item => fmtLocal(item.startUtc) },
    { key: 'product', header: 'Product', width: '24%', render: item => <b>{item.product?.code ?? '—'}</b> },
    { key: 'avg', header: 'Avg P3 g', align: 'right', width: '14%', render: item => Number(item.avgP3WeightG ?? 0).toFixed(2) },
    { key: 'giveaway', header: 'Giveaway kg', align: 'right', width: '14%', render: item => <b>{Number(item.giveawayKg ?? 0).toFixed(3)}</b> },
    { key: 'cost', header: 'Giveaway €', align: 'right', width: '14%', render: item => `€${Number(item.giveawayCost ?? 0).toFixed(2)}` },
    { key: 'status', header: 'Status', width: '12%', render: item => <Pill tone={item.status === 'OK' ? 'good' : 'warn'}>{item.status}</Pill> },
  ]

  const recipeColumns: DataTableColumn<any>[] = [
    { key: 'ingredient', header: 'Ingredient', width: '30%', render: item => <><b>{item.ingredientCode}</b> <span className="muted">{item.ingredientName}</span></> },
    { key: 'mean', header: 'Mean deviation %', align: 'right', width: '18%', render: item => <b>{Number(item.meanDeviationPct ?? 0).toFixed(2)}%</b> },
    { key: 'std', header: 'Stddev %', align: 'right', width: '14%', render: item => Number(item.stddevDeviationPct ?? 0).toFixed(2) },
    { key: 'samples', header: 'Samples', align: 'right', width: '12%', render: item => item.sampleCount },
    { key: 'worst', header: 'Worst batch', width: '26%', render: item => <span className="muted">{String(item.worstBatchId).slice(0,8)} · {Number(item.worstDeviationPct ?? 0).toFixed(2)}%</span> },
  ]

  const benchmarkColumns: DataTableColumn<any>[] = [
    { key: 'start', header: 'Run start', width: '20%', render: item => fmtLocal(item.startUtc) },
    { key: 'oee', header: 'OEE', align: 'right', width: '11%', render: item => <b>{Number(item.oee ?? 0).toFixed(3)}</b> },
    { key: 'rolling', header: 'Rolling 5', align: 'right', width: '11%', render: item => Number(item.rolling5RunOee ?? 0).toFixed(3) },
    { key: 'defect', header: 'Defect rate', align: 'right', width: '14%', render: item => `${(Number(item.defectRate ?? 0)*100).toFixed(1)}%` },
    { key: 'giveaway', header: 'Giveaway kg', align: 'right', width: '14%', render: item => Number(item.giveawayKg ?? 0).toFixed(3) },
    { key: 'scrap', header: 'Mix scrap u', align: 'right', width: '14%', render: item => Number(item.mixScrapUnits ?? 0).toFixed(2) },
    { key: 'top', header: 'Top defect', width: '16%', render: item => item.topDefect?.code ?? '—' },
  ]

  return <div className="grid">
    {giveaway && recipeCompliance && <ImprovementSummaryPanel giveaway={giveaway} recipeCompliance={recipeCompliance} productBenchmark={productBenchmark} />}

    <div className="card">
      <SectionIntro title="Giveaway trend" hint="Per-run P3 weight giveaway, tolerance-aware, with estimated value loss." />
      {!giveaway && <div style={{ marginTop: 10 }}><SkeletonCard lines={5} /></div>}
      {giveaway && <div style={{ marginTop: 12 }}><DataTable ariaLabel="Giveaway trend" columns={giveawayColumns} rows={giveaway.items.slice(-50).reverse()} getRowKey={(item, idx)=>`${item.runId}-${idx}`} empty={<EmptyReportHint title="No giveaway rows" message="No P3 giveaway rows were returned for this range." />} /></div>}
    </div>

    <div className="card">
      <SectionIntro title="Recipe compliance" hint="Ranks ingredients by average deviation from the standard recipe across recent batches." />
      {!recipeCompliance && <div style={{ marginTop: 10 }}><SkeletonCard lines={5} /></div>}
      {recipeCompliance && <div style={{ marginTop: 12 }}><DataTable ariaLabel="Recipe compliance" columns={recipeColumns} rows={recipeCompliance.items.slice(0,20)} getRowKey={(item)=>item.ingredientId} empty={<EmptyReportHint title="No recipe compliance rows" message="No batch ingredient deviations were returned for this range." />} /></div>}
    </div>

    <div className="card">
      <SectionIntro title="Product benchmark" hint={productBenchmark ? `${productBenchmark.product.code} — ${productBenchmark.product.name}` : 'Uses the first product found in the selected period.'} />
      {!productBenchmark && <div className="hint" style={{ marginTop: 10 }}>No product benchmark available for the selected range.</div>}
      {productBenchmark && <div style={{ marginTop: 12 }}><DataTable ariaLabel="Product benchmark" columns={benchmarkColumns} rows={productBenchmark.items.slice(-50).reverse()} getRowKey={(item)=>item.runId} empty={<EmptyReportHint title="No benchmark rows" message="No product benchmark rows were returned for the first product in this range." />} /></div>}
    </div>
  </div>
}
