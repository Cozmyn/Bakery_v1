from pathlib import Path
p=Path('frontend/src/pages/aiAdvisor.tsx')
s=p.read_text()
# Add types
s=s.replace('''type FineTuneReview = {
  status?: string
  advisoryOnly?: boolean
  cohort?: Cohort
  canCreateAdvice?: boolean
  maturity?: string
  noAdviceReasons?: string[]
  reason?: string
}

type FineTuneResponse = { status?: string, advisoryOnly?: boolean, recommendation?: FineTuneRecommendation, reason?: string }
''', '''type ServerMaturityState = {
  label?: string
  bucketAgeMinutes?: number
  isMatured?: boolean
  isPartial?: boolean
  expectedDownstreamReadyAtUtc?: string | null
  downstreamReady?: boolean
  staleIncomplete?: boolean
  explanation?: string
}

type FineTuneReview = {
  status?: string
  advisoryOnly?: boolean
  cohort?: Cohort
  selectedCohortFlowWindowId?: string
  evidenceSelectionMode?: string
  canCreateAdvice?: boolean
  maturity?: string
  maturityState?: ServerMaturityState
  noAdviceReasons?: string[]
  reason?: string
  evidenceBoundary?: string
}

type FineTuneResponse = {
  status?: string
  advisoryOnly?: boolean
  recommendation?: FineTuneRecommendation
  selectedCohortFlowWindowId?: string
  evidenceSelectionMode?: string
  maturityState?: ServerMaturityState
  reason?: string
}
''')
# Summary types
s=s.replace('''  latestFineTuneReady?: Cohort | null
  maturityGuidance?: Record<string, string>
''', '''  latestFineTuneReady?: Cohort | null
  latestMaturityState?: ServerMaturityState | null
  latestPartialMaturityState?: ServerMaturityState | null
  latestMatureMaturityState?: ServerMaturityState | null
  latestFineTuneReadyMaturityState?: ServerMaturityState | null
  maturityGuidance?: Record<string, string>
''')
# Replace parseJson + minutes functions
s=s.replace('''function parseJson<T>(value: string | null | undefined, fallback: T): T{
  if(!value) return fallback
  try{ return JSON.parse(value) as T}catch{ return fallback }
}

function minutesSinceStart(cohort: Cohort | null | undefined){
  if(!cohort?.bucketStartUtc) return null
  const start = new Date(cohort.bucketStartUtc).getTime()
  if(Number.isNaN(start)) return null
  return Math.max(0, Math.round((Date.now() - start) / 60000))
}

function maturityTier(cohort: Cohort | null | undefined){
  const age = minutesSinceStart(cohort)
  if(age === null) return 'unknown'
  if(age < 20) return '<20m early signal'
  if(age < 40) return '20-40m review'
  if(age < 60) return '40-60m maturing'
  if(age < 80) return '60-80m mature if packaging complete'
  return '80m+ matured review'
}
''', '''function parseJsonResult<T>(value: string | null | undefined, fallback: T, label: string): { value: T, error: string | null }{
  if(!value) return { value: fallback, error: null }
  try{ return { value: JSON.parse(value) as T, error: null } }
  catch(e){ return { value: fallback, error: `${label}: ${e instanceof Error ? e.message : 'invalid JSON'}` } }
}

function maturityTier(cohort: Cohort | null | undefined, state?: ServerMaturityState | null){
  const serverLabel = (state?.label || '').toLowerCase()
  if(serverLabel === 'mature') return 'mature'
  if(serverLabel === 'stale_incomplete') return 'stale incomplete'
  if(serverLabel === 'partial_waiting_downstream') return 'partial / waiting downstream'
  if(serverLabel === 'early_signal') return '<20m early signal'
  if(serverLabel === 'not_mature') return 'not mature'
  if(!cohort) return 'unknown'
  if(cohort.isMatured && !cohort.isPartial) return 'mature'
  if(cohort.isPartial && cohort.expectedDownstreamReadyAtUtc){
    const readyAt = new Date(cohort.expectedDownstreamReadyAtUtc).getTime()
    if(!Number.isNaN(readyAt) && Date.now() >= readyAt) return 'stale incomplete'
  }
  if(cohort.isPartial) return 'partial / incomplete'
  return cohort.isMatured ? 'mature' : 'not mature'
}
''')
# noAdvice add hysteresis and new reasons
s=s.replace("case 'inside_deadband': return 'The deviation is inside the hysteresis deadband; no change is justified.'", "case 'inside_deadband':\n    case 'hysteresis_deadband': return 'The deviation is inside the hysteresis deadband; no change is justified.'")
s=s.replace("case 'deviation_not_actionable': return 'The signal is not material or stable enough for action.'", "case 'cohort_not_mature': return 'The selected cohort is not mature yet; review is allowed, but advice is blocked.'\n    case 'cohort_partial': return 'The selected cohort is partial or has unresolved downstream evidence.'\n    case 'packaging_match_weak': return 'Packaging evidence is partial, ambiguous, weights-only, load-only, or not yet available.'\n    case 'packaging_quality_too_low': return 'Packaging quality score is too low for safe fine-tuning advice.'\n    case 'signal_unstable_or_benchmark_not_ready': return 'The signal is unstable or benchmark evidence is not ready.'\n    case 'predicted_underweight_risk_too_high': return 'The predicted underweight risk after adjustment would exceed the safe threshold.'\n    case 'deviation_not_actionable': return 'The signal is not material or stable enough for action.'")
# Use parseJsonResult hooks
old='''  const alerts = useMemo(() => parseJson<CohortAlert[]>(cohort?.alertJson, []), [cohort])
  const rowBalance = useMemo(() => parseJson<Record<string, unknown>>(cohort?.rowBalanceJson, {}), [cohort])
  const packagingMatch = useMemo(() => parseJson<Record<string, unknown>>(cohort?.packagingMatchJson, {}), [cohort])
  const benchmark = useMemo(() => parseJson<Record<string, unknown>>(cohort?.benchmarkComparisonJson, {}), [cohort])
  const prediction = useMemo(() => parseJson<Record<string, unknown>>(cohort?.predictionJson, {}), [cohort])
  const expectedAfter = useMemo(() => parseJson<Record<string, unknown>>(advice?.expectedAfterAdjustmentJson, {}), [advice])
  const currentSnapshot = useMemo(() => parseJson<Record<string, unknown>>(advice?.currentJson, {}), [advice])
  const suggestion = useMemo(() => parseJson<Record<string, unknown>>(advice?.suggestionJson, {}), [advice])
  const delta = useMemo(() => parseJson<Record<string, unknown>>(advice?.deltaJson, {}), [advice])
  const limitations = useMemo(() => parseJson<string[]>(advice?.limitationsJson, []), [advice])
'''
new='''  const parsedAlerts = useMemo(() => parseJsonResult<CohortAlert[]>(cohort?.alertJson, [], 'alerts'), [cohort])
  const parsedRowBalance = useMemo(() => parseJsonResult<Record<string, unknown>>(cohort?.rowBalanceJson, {}, 'row/lane balance'), [cohort])
  const parsedPackagingMatch = useMemo(() => parseJsonResult<Record<string, unknown>>(cohort?.packagingMatchJson, {}, 'packaging match'), [cohort])
  const parsedBenchmark = useMemo(() => parseJsonResult<Record<string, unknown>>(cohort?.benchmarkComparisonJson, {}, 'benchmark comparison'), [cohort])
  const parsedPrediction = useMemo(() => parseJsonResult<Record<string, unknown>>(cohort?.predictionJson, {}, 'prediction'), [cohort])
  const parsedExpectedAfter = useMemo(() => parseJsonResult<Record<string, unknown>>(advice?.expectedAfterAdjustmentJson, {}, 'expected output'), [advice])
  const parsedCurrentSnapshot = useMemo(() => parseJsonResult<Record<string, unknown>>(advice?.currentJson, {}, 'current snapshot'), [advice])
  const parsedSuggestion = useMemo(() => parseJsonResult<Record<string, unknown>>(advice?.suggestionJson, {}, 'suggestion'), [advice])
  const parsedDelta = useMemo(() => parseJsonResult<Record<string, unknown>>(advice?.deltaJson, {}, 'delta'), [advice])
  const parsedLimitations = useMemo(() => parseJsonResult<string[]>(advice?.limitationsJson, [], 'limitations'), [advice])
  const alerts = parsedAlerts.value
  const rowBalance = parsedRowBalance.value
  const packagingMatch = parsedPackagingMatch.value
  const benchmark = parsedBenchmark.value
  const prediction = parsedPrediction.value
  const expectedAfter = parsedExpectedAfter.value
  const currentSnapshot = parsedCurrentSnapshot.value
  const suggestion = parsedSuggestion.value
  const delta = parsedDelta.value
  const limitations = Array.isArray(parsedLimitations.value) ? parsedLimitations.value : []
  const jsonParseErrors = [parsedAlerts.error, parsedRowBalance.error, parsedPackagingMatch.error, parsedBenchmark.error, parsedPrediction.error, parsedExpectedAfter.error, parsedCurrentSnapshot.error, parsedSuggestion.error, parsedDelta.error, parsedLimitations.error].filter(Boolean) as string[]
'''
if old not in s:
    raise SystemExit('hook block not found')
s=s.replace(old,new)
# Payloads with cohort id
s=s.replace("const payload = cohort?.runId ? { runId: cohort.runId } : {}", "const payload = cohort?.id ? { cohortFlowWindowId: cohort.id, runId: cohort.runId } : (cohort?.runId ? { runId: cohort.runId } : {})", 2)
# Review notice text
s=s.replace("Fine-tune review loaded from the selected mature cohort. No hidden refresh was performed.", "Fine-tune review loaded for the selected cohort evidence. No hidden refresh was performed.")
# Create notice include id no need
# Maturity const
s=s.replace('''  const maturity = maturityTier(cohort)
''', '''  const currentMaturityState = cohort?.id === review?.cohort?.id ? review?.maturityState : summary?.latest?.id === cohort?.id ? summary?.latestMaturityState : null
  const maturity = maturityTier(cohort, currentMaturityState)
''')
# Display JSON parse errors after error/notice? find area after action buttons maybe status banners
insert_after='''      {notice ? <StatusBanner tone="info" title="AI Advisor" message={notice} /> : null}
'''
if insert_after in s:
    s=s.replace(insert_after, insert_after+'''      {jsonParseErrors.length ? <StatusBanner tone="warn" title="Audit data parse warning" message={`Some stored AI JSON fields could not be parsed: ${jsonParseErrors.join('; ')}`} /> : null}
''')
else:
    print('notice block not found')
# Replace maturityTier usages
s=s.replace('maturityTier(cohort)', 'maturityTier(cohort, currentMaturityState)')
s=s.replace('maturityTier(readiness)', 'maturityTier(readiness, review?.maturityState || summary?.latestFineTuneReadyMaturityState || summary?.latestMatureMaturityState)')
s=s.replace("h.isMatured && !h.isPartial ? 'mature' : maturityTier(h)", "maturityTier(h)")
# In Fine-tune review add selected id/evidence mode maybe replace MetricCard block
s=s.replace('''<MetricCard label="Selected evidence" value={readiness ? fmtDate(readiness.bucketEndUtc) : '-'} hint={readiness ? `${maturityTier(readiness, review?.maturityState || summary?.latestFineTuneReadyMaturityState || summary?.latestMatureMaturityState)} · Trust ${fmt(readiness.trustRate,0)}%` : 'No cohort selected'} />''', '''<MetricCard label="Selected evidence" value={readiness ? fmtDate(readiness.bucketEndUtc) : '-'} hint={readiness ? `${maturityTier(readiness, review?.maturityState || summary?.latestFineTuneReadyMaturityState || summary?.latestMatureMaturityState)} · Trust ${fmt(readiness.trustRate,0)}% · ${review?.evidenceSelectionMode || 'selected in UI'}` : 'No cohort selected'} />''')
# Add status banner for review evidence boundary after kpiGrid
s=s.replace('''            <MetricCard label="Advisory boundary" value="Text only" hint="No PLC/SCADA/HMI/recipe/setting write path." tone="info" />
          </div>
        </section>
''', '''            <MetricCard label="Advisory boundary" value="Text only" hint="No PLC/SCADA/HMI/recipe/setting write path." tone="info" />
          </div>
          <StatusBanner tone="info" title="Evidence selection" message={review.evidenceBoundary || `Advice/review uses selected cohort ${review.selectedCohortFlowWindowId || readiness?.id || '-'}.`} />
        </section>
''')
p.write_text(s)
