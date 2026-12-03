import React from 'react'
import { Pill, SkeletonCard, UiChip } from '../components/ui'
import type {
  AnalyticsTab,
  Tol,
  PerBreadResp,
  Bucket20Resp,
  BucketMeasure,
  BucketParetoItem,
  LiveBucketPackaging,
  LiveBucketPiecesPerHour,
} from './analytics.types'
import {
  fmtTime,
  outState,
  arrow,
  hasBucketMeasure,
  fmtMetricValue,
} from './analytics.types'

type Status = 'low' | 'high' | 'ok'

function fmtLiveNumber(value: number | null | undefined, digits = 0, suffix = '') {
  if (value == null || Number.isNaN(Number(value))) return '—'
  return `${Number(value).toFixed(digits)}${suffix}`
}

function compactStatus(status?: string | null) {
  if (!status) return '—'
  return status.replace(/([a-z])([A-Z])/g, '$1 $2')
}

function isPackagingPartial(packaging?: LiveBucketPackaging | null) {
  if (!packaging) return true
  return packaging.metricsFinal !== true || packaging.selectedBoxCount < Number(packaging.expectedFullBoxCount ?? 0)
}

function packagingBadgeClass(packaging?: LiveBucketPackaging | null) {
  if (!packaging) return 'iaBadge iaBadgeWarn'
  if (packaging.packagingStatus === 'Complete' && !isPackagingPartial(packaging)) return 'iaBadge'
  if (packaging.packagingStatus === 'PartialMissingWeights') return 'iaBadge iaBadgeWarn'
  if (packaging.packagingStatus === 'MissingProductsPerBox' || packaging.packagingStatus === 'MissingMinimumBoxWeight') return 'iaBadge iaBadgeWarn'
  if (packaging.underweightBoxCount != null && packaging.underweightBoxCount > 0) return 'iaBadge iaBadgeBad'
  return 'iaBadge iaBadgeWarn'
}

function latestPackaging(bucket?: { packaging?: LiveBucketPackaging | null, p3?: { packaging?: LiveBucketPackaging | null } | null } | null) {
  return bucket?.packaging ?? bucket?.p3?.packaging ?? null
}

function latestPieces(bucket?: { piecesPerHour?: LiveBucketPiecesPerHour | null, p3?: { piecesPerHour?: LiveBucketPiecesPerHour | null } | null } | null) {
  return bucket?.piecesPerHour ?? bucket?.p3?.piecesPerHour ?? null
}

function LiveMetricCard({ label, value, hint, warn = false }:{ label: string, value: string, hint?: string, warn?: boolean }) {
  return (
    <div className={`tile iaLiveMetric ${warn ? 'iaLiveMetricWarn' : ''}`.trim()}>
      <div className="muted iaMetricLabel">{label}</div>
      <div className="iaLiveMetricValue">{value}</div>
      {hint && <div className="muted iaMetricHint">{hint}</div>}
    </div>
  )
}

function MiniTrend({ title, values }:{ title: string, values: string[] }) {
  return (
    <div className="tile iaMiniTrend">
      <div className="tileTop"><span className="iaPositionLabel">{title}</span><span className="muted">20-min buckets</span></div>
      <div className="iaTrendLine">{values.length === 0 ? '—' : values.join(' → ')}</div>
    </div>
  )
}

function MetricCompareLineRange({ label, p1, p2, s1, s2 }:{
  label: string
  p1: string
  p2: string
  s1: Status
  s2: Status
}) {
  const renderCell = (value: string, state: Status) => {
    const show = !!value
    const bad = show && state !== 'ok'
    return (
      <span className={`iaMetricValue ${bad ? 'iaMetricValueBad' : ''}`.trim()}>
        {show ? `${value}${arrow(state)}` : ''}
      </span>
    )
  }

  return (
    <>
      <span className="muted iaMetricLabel">{label}</span>
      {renderCell(p1, s1)}
      {renderCell(p2, s2)}
    </>
  )
}

function MetricCompareLineTriple({ label, p1, p2, p3, s1, s2, s3 }:{
  label: string
  p1: string
  p2: string
  p3: string
  s1: Status
  s2: Status
  s3: Status
}) {
  const renderCell = (value: string, state: Status) => {
    const show = !!value
    const bad = show && state !== 'ok'
    return (
      <span className={`iaMetricValue ${bad ? 'iaMetricValueBad' : ''}`.trim()}>
        {show ? `${value}${arrow(state)}` : ''}
      </span>
    )
  }

  return (
    <>
      <span className="muted iaMetricLabel">{label}</span>
      {renderCell(p1, s1)}
      {renderCell(p2, s2)}
      {renderCell(p3, s3)}
    </>
  )
}

function PieceCompareTile({
  pos,
  p1,
  p2,
  tol1,
  tol2,
}: {
  pos: number
  p1: BucketMeasure | null | undefined
  p2: BucketMeasure | null | undefined
  tol1: Tol | null | undefined
  tol2: Tol | null | undefined
}) {
  const p1Ready = !!p1
  const p2Ready = !!p2

  const w1 = p1Ready ? outState(p1.widthMm, tol1?.widthMinMm, tol1?.widthMaxMm) : 'ok'
  const l1 = p1Ready ? outState(p1.lengthMm, tol1?.lengthMinMm, tol1?.lengthMaxMm) : 'ok'
  const h1 = p1Ready ? outState(p1.heightMm, tol1?.heightMinMm, tol1?.heightMaxMm) : 'ok'
  const wt1 = p1Ready ? outState(p1.weightG, tol1?.weightMinG, tol1?.weightMaxG) : 'ok'
  const v1 = p1Ready ? outState(p1.volumeL * 1_000_000, tol1?.volumeMinMm3 as number | undefined, tol1?.volumeMaxMm3 as number | undefined) : 'ok'

  const w2 = p2Ready ? outState(p2.widthMm, tol2?.widthMinMm, tol2?.widthMaxMm) : 'ok'
  const l2 = p2Ready ? outState(p2.lengthMm, tol2?.lengthMinMm, tol2?.lengthMaxMm) : 'ok'
  const h2 = p2Ready ? outState(p2.heightMm, tol2?.heightMinMm, tol2?.heightMaxMm) : 'ok'
  const wt2 = p2Ready ? outState(p2.weightG, tol2?.weightMinG, tol2?.weightMaxG) : 'ok'
  const v2 = p2Ready ? outState(p2.volumeL * 1_000_000, tol2?.volumeMinMm3 as number | undefined, tol2?.volumeMaxMm3 as number | undefined) : 'ok'

  const anyBad = [w1, l1, h1, wt1, v1, w2, l2, h2, wt2, v2].some(state => state !== 'ok')

  const p1W = fmtMetricValue(p1?.widthMm, 1, p1Ready)
  const p1L = fmtMetricValue(p1?.lengthMm, 1, p1Ready)
  const p1H = fmtMetricValue(p1?.heightMm, 1, p1Ready)
  const p1Wt = fmtMetricValue(p1?.weightG, 1, p1Ready)
  const p1V = fmtMetricValue(p1?.volumeL, 3, p1Ready)

  const p2W = fmtMetricValue(p2?.widthMm, 1, p2Ready)
  const p2L = fmtMetricValue(p2?.lengthMm, 1, p2Ready)
  const p2H = fmtMetricValue(p2?.heightMm, 1, p2Ready)
  const p2Wt = fmtMetricValue(p2?.weightG, 1, p2Ready)
  const p2V = fmtMetricValue(p2?.volumeL, 3, p2Ready)

  return (
    <div className={`tile iaCompareTile ${anyBad ? 'iaCompareTileBad' : ''}`.trim()}>
      <div className="tileTop">
        <span className="iaPositionLabel">#{pos}</span>
        <span className="muted">{p2 ? 'P2 ready' : 'waiting'}</span>
      </div>
      <div className="iaMetricGrid iaMetricGrid2">
        <span />
        <span className="muted iaMetricHeading">P1</span>
        <span className="muted iaMetricHeading">P2</span>

        <MetricCompareLineRange label="W" p1={p1W} p2={p2W} s1={w1} s2={w2} />
        <MetricCompareLineRange label="L" p1={p1L} p2={p2L} s1={l1} s2={l2} />
        <MetricCompareLineRange label="H" p1={p1H} p2={p2H} s1={h1} s2={h2} />
        <MetricCompareLineRange label="Wt" p1={p1Wt} p2={p2Wt} s1={wt1} s2={wt2} />
        <MetricCompareLineRange label="Vol" p1={p1V} p2={p2V} s1={v1} s2={v2} />
      </div>
    </div>
  )
}

function BucketTripleTile({
  pos,
  p1,
  p2,
  p3,
  tol1,
  tol2,
  tol3,
}: {
  pos: number
  p1: BucketMeasure | null | undefined
  p2: BucketMeasure | null | undefined
  p3: BucketMeasure | null | undefined
  tol1: Tol | null | undefined
  tol2: Tol | null | undefined
  tol3: Tol | null | undefined
}) {
  const p1Ready = hasBucketMeasure(p1)
  const p2Ready = hasBucketMeasure(p2)
  const p3Ready = hasBucketMeasure(p3)

  const w1 = p1Ready ? outState(p1!.widthMm, tol1?.widthMinMm, tol1?.widthMaxMm) : 'ok'
  const l1 = p1Ready ? outState(p1!.lengthMm, tol1?.lengthMinMm, tol1?.lengthMaxMm) : 'ok'
  const h1 = p1Ready ? outState(p1!.heightMm, tol1?.heightMinMm, tol1?.heightMaxMm) : 'ok'
  const wt1 = p1Ready ? outState(p1!.weightG, tol1?.weightMinG, tol1?.weightMaxG) : 'ok'
  const v1 = p1Ready ? outState(p1!.volumeL * 1_000_000, tol1?.volumeMinMm3 as number | undefined, tol1?.volumeMaxMm3 as number | undefined) : 'ok'

  const w2 = p2Ready ? outState(p2!.widthMm, tol2?.widthMinMm, tol2?.widthMaxMm) : 'ok'
  const l2 = p2Ready ? outState(p2!.lengthMm, tol2?.lengthMinMm, tol2?.lengthMaxMm) : 'ok'
  const h2 = p2Ready ? outState(p2!.heightMm, tol2?.heightMinMm, tol2?.heightMaxMm) : 'ok'
  const wt2 = p2Ready ? outState(p2!.weightG, tol2?.weightMinG, tol2?.weightMaxG) : 'ok'
  const v2 = p2Ready ? outState(p2!.volumeL * 1_000_000, tol2?.volumeMinMm3 as number | undefined, tol2?.volumeMaxMm3 as number | undefined) : 'ok'

  const w3 = p3Ready ? outState(p3!.widthMm, tol3?.widthMinMm, tol3?.widthMaxMm) : 'ok'
  const l3 = p3Ready ? outState(p3!.lengthMm, tol3?.lengthMinMm, tol3?.lengthMaxMm) : 'ok'
  const h3 = p3Ready ? outState(p3!.heightMm, tol3?.heightMinMm, tol3?.heightMaxMm) : 'ok'
  const wt3 = p3Ready ? outState(p3!.weightG, tol3?.weightMinG, tol3?.weightMaxG) : 'ok'
  const v3 = p3Ready ? outState(p3!.volumeL * 1_000_000, tol3?.volumeMinMm3 as number | undefined, tol3?.volumeMaxMm3 as number | undefined) : 'ok'

  const anyBad = [w1, l1, h1, wt1, v1, w2, l2, h2, wt2, v2, w3, l3, h3, wt3, v3].some(state => state !== 'ok')

  const p1W = fmtMetricValue(p1?.widthMm, 1, p1Ready)
  const p1L = fmtMetricValue(p1?.lengthMm, 1, p1Ready)
  const p1H = fmtMetricValue(p1?.heightMm, 1, p1Ready)
  const p1Wt = fmtMetricValue(p1?.weightG, 1, p1Ready)
  const p1V = fmtMetricValue(p1?.volumeL, 3, p1Ready)

  const p2W = fmtMetricValue(p2?.widthMm, 1, p2Ready)
  const p2L = fmtMetricValue(p2?.lengthMm, 1, p2Ready)
  const p2H = fmtMetricValue(p2?.heightMm, 1, p2Ready)
  const p2Wt = fmtMetricValue(p2?.weightG, 1, p2Ready)
  const p2V = fmtMetricValue(p2?.volumeL, 3, p2Ready)

  const p3W = fmtMetricValue(p3?.widthMm, 1, p3Ready)
  const p3L = fmtMetricValue(p3?.lengthMm, 1, p3Ready)
  const p3H = fmtMetricValue(p3?.heightMm, 1, p3Ready)
  const p3Wt = fmtMetricValue(p3?.weightG, 1, p3Ready)
  const p3V = fmtMetricValue(p3?.volumeL, 3, p3Ready)

  const n1 = p1?.count ?? 0
  const n2 = p2?.count ?? 0
  const n3 = p3?.count ?? 0

  return (
    <div className={`tile iaCompareTile ${anyBad ? 'iaCompareTileBad' : ''}`.trim()}>
      <div className="tileTop">
        <span className="iaPositionLabel">#{pos}</span>
        <span className="muted">n {n1}/{n2}/{n3}</span>
      </div>
      <div className="iaMetricGrid iaMetricGrid3">
        <span />
        <span className="muted iaMetricHeading">P1</span>
        <span className="muted iaMetricHeading">P2</span>
        <span className="muted iaMetricHeading">P3</span>

        <MetricCompareLineTriple label="W" p1={p1W} p2={p2W} p3={p3W} s1={w1} s2={w2} s3={w3} />
        <MetricCompareLineTriple label="L" p1={p1L} p2={p2L} p3={p3L} s1={l1} s2={l2} s3={l3} />
        <MetricCompareLineTriple label="H" p1={p1H} p2={p2H} p3={p3H} s1={h1} s2={h2} s3={h3} />
        <MetricCompareLineTriple label="Wt" p1={p1Wt} p2={p2Wt} p3={p3Wt} s1={wt1} s2={wt2} s3={wt3} />
        <MetricCompareLineTriple label="Vol" p1={p1V} p2={p2V} p3={p3V} s1={v1} s2={v2} s3={v3} />
      </div>
    </div>
  )
}

function ParetoTile({ pareto }:{ pareto: BucketParetoItem[] }) {
  const top = pareto.slice(0, 8)
  const max = top.reduce((acc, item) => Math.max(acc, Number(item.count ?? 0)), 0)

  return (
    <div className="tile iaParetoTile">
      <div className="tileTop">
        <span className="iaPositionLabel">VIS</span>
        <span className="muted">Pareto</span>
      </div>
      <div className="iaParetoList">
        {top.length === 0 ? (
          <div className="muted">No defects.</div>
        ) : top.map(item => {
          const count = Number(item.count ?? 0)
          const width = max > 0 ? Math.round((count / max) * 100) : 0
          return (
            <div key={`${item.defectType}-${count}`} className="iaParetoRow">
              <div className="iaParetoLabel">{item.defectType}</div>
              <div className="iaBarBg"><div className="iaBarFill" style={{ width: `${width}%` }} /></div>
              <div className="muted iaParetoCount">{count}</div>
            </div>
          )
        })}
      </div>
    </div>
  )
}

function AnalyticsCardShell({ title, subtitle, children }:{ title: string, subtitle: string, children: React.ReactNode }) {
  return (
    <div className="card">
      <div className="cardHeader analyticsCardHeader">
        <div>
          <h2>{title}</h2>
          <div className="analyticsCardSubtitle">{subtitle}</div>
        </div>
      </div>
      {children}
    </div>
  )
}

export function AnalyticsHeader({ tab, onTabChange }:{ tab: AnalyticsTab, onTabChange: (tab: AnalyticsTab) => void }) {
  return (
    <div className="pageHeader analyticsHeader">
      <div>
        <div className="pageTitle">Analytics</div>
        <div className="pageSubtitle analyticsSubtitle">
          Live review pe bucketuri de 20 minute ancorate în P1: P2/VIS urmează același flux de produs, P3 vine după sortarea manuală, iar packaging este derivat din P3Count / ProductsPerBox.
        </div>
      </div>
      <div className="analyticsHeaderControls">
        <Pill tone="info">View</Pill>
        <UiChip selected={tab === 'per'} onClick={() => onTabChange('per')}>Per pâine (P1→P2)</UiChip>
        <UiChip selected={tab === 'buckets'} onClick={() => onTabChange('buckets')}>Live buckets (20 min)</UiChip>
      </div>
    </div>
  )
}

export function AnalyticsPerSection({ data, error }:{ data: PerBreadResp | null, error: string | null }) {
  const readyRows = data?.instances.filter(instance => !!instance.p2TimeUtc).length ?? 0
  const pendingRows = Math.max((data?.instances.length ?? 0) - readyRows, 0)

  return (
    <AnalyticsCardShell
      title="Per pâine — P1 ↔ P2"
      subtitle="La fiecare 3 minute se adaugă o instanță P1. P2 se completează când ajung aceleași piese, strict pe numărătoare și poziție."
    >
      {error && <div className="error">{error}</div>}

      {!data ? (
        <SkeletonCard lines={10} />
      ) : !data.running ? (
        <div className="analyticsEmpty">No active run.</div>
      ) : (
        <div className="iaRoot analyticsSectionRoot">
          <div className="iaPanel">
            <div className="iaToolbar">
              <span className="iaTitle">P1 ↔ P2 · per pâine</span>
              <div className="analyticsStats">
                <span className="iaBadge">{data.instances.length} rows</span>
                <span className="iaBadge">{data.positions} positions</span>
                <span className="iaBadge">{readyRows} matched</span>
                {pendingRows > 0 && <span className="iaBadge iaBadgeWarn">{pendingRows} pending</span>}
              </div>
            </div>
            <div className="iaLegend">
              <span className="muted">
                Fiecare tile compară aceeași poziție între P1 și P2. Depășirile de toleranță sunt marcate în roșu cu săgeată de direcție.
              </span>
            </div>
            <div className="iaList">
              {data.instances.map(instance => (
                <div key={instance.rowIndex} className="iaRow">
                  <div className="iaFrozen">
                    <div className="iaFrozenTop">
                      <span className="mono iaFrozenMain">row {instance.rowIndex}</span>
                      <span className="iaBadge">{data.positions} pos</span>
                    </div>
                    <div className="iaFrozenSub">
                      <div className="iaStamp">
                        <span className="k">P1</span>
                        <span className="v">{fmtTime(instance.p1TimeUtc)}</span>
                      </div>
                      <div className="iaStamp">
                        <span className="k">P2</span>
                        <span className="v">{fmtTime(instance.p2TimeUtc ?? null)}</span>
                      </div>
                      {!instance.p2TimeUtc && <span className="iaBadge iaBadgeWarn">în așteptare</span>}
                    </div>
                  </div>
                  <div className="iaTiles">
                    {instance.cells.map(cell => (
                      <div key={`cmp-${instance.rowIndex}-${cell.pos}`} className={`iaTileWrap ${cell.p2 ? '' : 'iaPend'}`.trim()}>
                        <PieceCompareTile
                          pos={cell.pos}
                          p1={cell.p1}
                          p2={cell.p2}
                          tol1={data.tolerances?.p1}
                          tol2={data.tolerances?.p2}
                        />
                      </div>
                    ))}
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>
      )}
    </AnalyticsCardShell>
  )
}

export function AnalyticsBucketsSection({ data, error }:{ data: Bucket20Resp | null, error: string | null }) {
  const positions = data?.buckets?.[0]?.positions ?? 0
  const finalBuckets = data?.buckets.filter(bucket => !!bucket.isFinal).length ?? 0
  const liveBuckets = Math.max((data?.buckets.length ?? 0) - finalBuckets, 0)
  const latestBucket = data?.buckets?.[0]
  const latestPack = latestPackaging(latestBucket)
  const latestPph = latestPieces(latestBucket)
  const trendBuckets = data?.buckets ?? []
  const trendValues = {
    pieces: trendBuckets.map(bucket => fmtLiveNumber(latestPieces(bucket)?.p3PiecesPerHour, 0)),
    boxWeight: trendBuckets.map(bucket => fmtLiveNumber(latestPackaging(bucket)?.averageBoxWeightG, 1, 'g')),
    overMinimum: trendBuckets.map(bucket => fmtLiveNumber(latestPackaging(bucket)?.totalOverMinimumKg, 3, 'kg')),
    manualSort: trendBuckets.map(bucket => fmtLiveNumber(bucket.counts?.manualSortLossPct, 1, '%')),
    underweight: trendBuckets.map(bucket => fmtLiveNumber(latestPackaging(bucket)?.underweightBoxCount, 0)),
  }

  return (
    <AnalyticsCardShell
      title="Live buckets — 20 min P1-flow review"
      subtitle="Bucketul este ancorat în P1. P2/VIS sunt aliniate pe același flux de piese, P3 reprezintă fluxul după sortarea manuală, iar packaging se calculează din P3Count și ProductsPerBox."
    >
      {error && <div className="error">{error}</div>}

      {!data ? (
        <SkeletonCard lines={10} />
      ) : !data.running ? (
        <div className="analyticsEmpty">No active run.</div>
      ) : (
        <div className="iaRoot analyticsSectionRoot">
          <div className="iaPanel">
            <div className="iaToolbar">
              <span className="iaTitle">Live bucket review · 20 min</span>
              <div className="analyticsStats">
                <span className="iaBadge">{data.buckets.length} buckets</span>
                <span className="iaBadge">{positions} positions</span>
                <span className="iaBadge">{finalBuckets} final</span>
                {liveBuckets > 0 && <span className="iaBadge iaBadgeWarn">{liveBuckets} live</span>}
              </div>
            </div>
            <div className="iaLegend">
              <span className="muted">
                Main cards use the newest 20-minute P1-flow bucket. Missing packaging masterdata or weights are shown as status, not zero.
              </span>
            </div>

            <div className="iaLiveMetricGrid" aria-label="Main live bucket cards">
              <LiveMetricCard label="P1 pieces/hour" value={fmtLiveNumber(latestPph?.p1PiecesPerHour, 0)} hint={`avg ${fmtLiveNumber(data.summary?.piecesPerHour?.p1?.average, 0)} · target ${fmtLiveNumber(data.summary?.piecesPerHour?.p1?.target, 0)}`} />
              <LiveMetricCard label="P3 pieces/hour" value={fmtLiveNumber(latestPph?.p3PiecesPerHour, 0)} hint={`delta vs target ${fmtLiveNumber(latestPph?.p3DeltaVsTarget, 0)}`} />
              <LiveMetricCard label="Packaged pieces/hour" value={fmtLiveNumber(latestPph?.packagedPiecesPerHour, 0)} hint="from P3Count / ProductsPerBox" warn={isPackagingPartial(latestPack)} />
              <LiveMetricCard label="Manual sort loss" value={`${fmtLiveNumber(latestBucket?.counts?.manualSortLossCount, 0)} / ${fmtLiveNumber(latestBucket?.counts?.manualSortLossPct, 1, '%')}`} hint="VISCount - P3Count" />
              <LiveMetricCard label="Average box weight" value={fmtLiveNumber(latestPack?.averageBoxWeightG, 1, 'g')} hint={`selected ${fmtLiveNumber(latestPack?.selectedBoxCount, 0)} / expected ${fmtLiveNumber(latestPack?.expectedFullBoxCount, 0)}`} warn={isPackagingPartial(latestPack)} />
              <LiveMetricCard label="Average over minimum" value={fmtLiveNumber(latestPack?.averageOverMinimumG, 1, 'g')} hint={`minimum ${fmtLiveNumber(latestPack?.minimumRequiredBoxWeightG, 1, 'g')}`} warn={latestPack?.averageOverMinimumG != null && latestPack.averageOverMinimumG < 0} />
              <LiveMetricCard label="Total over minimum" value={fmtLiveNumber(latestPack?.totalOverMinimumKg, 3, 'kg')} hint="sum max(0, box - minimum)" />
              <LiveMetricCard label="Underweight boxes" value={fmtLiveNumber(latestPack?.underweightBoxCount, 0)} hint={fmtLiveNumber(latestPack?.underweightBoxPct, 1, '%')} warn={(latestPack?.underweightBoxCount ?? 0) > 0} />
              <LiveMetricCard label="Packaging completeness" value={compactStatus(latestPack?.packagingStatus)} hint={`missing weights ${fmtLiveNumber(latestPack?.missingBoxWeights, 0)} · loose ${fmtLiveNumber(latestPack?.remainingLooseProducts, 0)}`} warn={isPackagingPartial(latestPack)} />
            </div>

            <div className="iaLiveTrendGrid" aria-label="Live bucket trend tables">
              <MiniTrend title="Pieces/hour trend" values={trendValues.pieces} />
              <MiniTrend title="Average box weight trend" values={trendValues.boxWeight} />
              <MiniTrend title="Over-minimum kg trend" values={trendValues.overMinimum} />
              <MiniTrend title="Manual sort loss trend" values={trendValues.manualSort} />
              <MiniTrend title="Underweight boxes trend" values={trendValues.underweight} />
            </div>

            <div className="iaList">
              {data.buckets.map(bucket => {
                const p1ByPos = new Map<number, BucketMeasure>()
                const p2ByPos = new Map<number, BucketMeasure>()
                const p3ByPos = new Map<number, BucketMeasure>()

                bucket.p1?.perPos?.forEach(item => { if (typeof item.pos === 'number') p1ByPos.set(item.pos, item) })
                bucket.p2?.perPos?.forEach(item => { if (typeof item.pos === 'number') p2ByPos.set(item.pos, item) })
                bucket.p3?.perPos?.forEach(item => { if (typeof item.pos === 'number') p3ByPos.set(item.pos, item) })

                return (
                  <div key={bucket.id} className="iaRow">
                    <div className="iaFrozen">
                      <div className="iaFrozenTop">
                        <div className="analyticsBucketTitle">
                          <span className="mono iaFrozenMain">PCS {bucket.p1StartPieceSeq}-{bucket.p1EndPieceSeq}</span>
                          <span className="mono muted">P1/P2/VIS/P3 {bucket.counts?.p1Count ?? bucket.p1PieceCount}/{bucket.counts?.p2Count ?? bucket.p2PieceCount}/{bucket.counts?.visCount ?? 0}/{bucket.counts?.p3Count ?? 0}</span>
                        </div>
                        <span className={`iaBadge ${bucket.isFinal ? '' : 'iaBadgeWarn'}`.trim()}>{bucket.isFinal ? 'final' : 'LIVE'}</span>
                      </div>
                      <div className="iaFrozenSub">
                        <div className="iaStamp">
                          <span className="k">P1</span>
                          <span className="v">{fmtTime(bucket.bucketStartUtc)}→{fmtTime(bucket.bucketEndUtc)}</span>
                        </div>
                        <div className="iaStamp">
                          <span className="k">P2</span>
                          <span className="v">{fmtTime(bucket.p2?.p2FirstUtc)}→{fmtTime(bucket.p2?.p2LastUtc)}</span>
                        </div>
                        <div className="iaStamp">
                          <span className="k">VIS</span>
                          <span className="v">{fmtTime(bucket.vis?.visFirstUtc)}→{fmtTime(bucket.vis?.visLastUtc)}</span>
                        </div>
                        <div className="iaStamp">
                          <span className="k">P3</span>
                          <span className="v">{fmtTime(bucket.p3?.p3WindowStartUtc)}→{fmtTime(bucket.p3?.p3WindowEndUtc)}</span>
                        </div>
                      </div>
                      <div className="iaBucketFacts">
                        <span>P1/h <b>{fmtLiveNumber(latestPieces(bucket)?.p1PiecesPerHour, 0)}</b></span>
                        <span>P3/h <b>{fmtLiveNumber(latestPieces(bucket)?.p3PiecesPerHour, 0)}</b></span>
                        <span>Packaged/h <b>{fmtLiveNumber(latestPieces(bucket)?.packagedPiecesPerHour, 0)}</b></span>
                        <span>Manual sort <b>{fmtLiveNumber(bucket.counts?.manualSortLossCount, 0)}</b> ({fmtLiveNumber(bucket.counts?.manualSortLossPct, 1, '%')})</span>
                        <span>Avg box <b>{fmtLiveNumber(latestPackaging(bucket)?.averageBoxWeightG, 1, 'g')}</b></span>
                        <span>Over min <b>{fmtLiveNumber(latestPackaging(bucket)?.averageOverMinimumG, 1, 'g')}</b></span>
                        <span>Total over min <b>{fmtLiveNumber(latestPackaging(bucket)?.totalOverMinimumKg, 3, 'kg')}</b></span>
                        <span>Underweight <b>{fmtLiveNumber(latestPackaging(bucket)?.underweightBoxCount, 0)}</b></span>
                        <span className={packagingBadgeClass(latestPackaging(bucket))}>{compactStatus(latestPackaging(bucket)?.packagingStatus)}</span>
                      </div>
                    </div>

                    <div className="iaTiles">
                      {Array.from({ length: bucket.positions }, (_, index) => index + 1).map(pos => (
                        <BucketTripleTile
                          key={`bucket-${bucket.id}-${pos}`}
                          pos={pos}
                          p1={p1ByPos.get(pos)}
                          p2={p2ByPos.get(pos)}
                          p3={p3ByPos.get(pos)}
                          tol1={data.tolerances?.p1}
                          tol2={data.tolerances?.p2}
                          tol3={data.tolerances?.p3}
                        />
                      ))}

                      <div className="iaParetoWrap">
                        <ParetoTile pareto={bucket.vis?.pareto ?? []} />
                      </div>
                    </div>
                  </div>
                )
              })}
            </div>
          </div>
        </div>
      )}
    </AnalyticsCardShell>
  )
}
