import React, { useEffect, useMemo, useState } from 'react'
import { api } from '../components/api'
import { Button, EmptyState, Pill, SectionHeader, StatusBanner } from '../components/ui'

type Props = { token: string | null, role?: string | null }

type AlertSeverity = 'info' | 'watch' | 'warning' | 'critical' | string

type CohortAlert = {
  code?: string
  severity?: AlertSeverity
  message?: string
}

type Cohort = {
  id?: string
  runId?: string
  productId?: string
  bucketStartUtc?: string
  bucketEndUtc?: string
  windowMinutes?: number
  pieceSeqStart?: number
  pieceSeqEnd?: number
  p1Count?: number
  p2Count?: number
  visTotalCount?: number
  visCount?: number
  visDefectCount?: number
  visDefectRatePct?: number | null
  p3Count?: number
  p3RejectCount?: number
  p3RejectRatePct?: number | null
  packagingMatchedProductCount?: number
  packagingMatchedBoxCount?: number
  averageP1EstimatedWeightG?: number | null
  averageP2EstimatedWeightG?: number | null
  averageP3EstimatedWeightG?: number | null
  averageBoxWeightG?: number | null
  minimumBoxWeightG?: number | null
  maximumBoxWeightG?: number | null
  boxWeightStdDevG?: number | null
  underweightBoxCount?: number
  underweightBoxPct?: number | null
  averageOverMinimumG?: number | null
  totalOverMinimumKg?: number | null
  underweightRiskPct?: number | null
  giveawayKg?: number | null
  giveawayValue?: number | null
  underweightFullBoxLossKg?: number | null
  underweightFullBoxLossValue?: number | null
  packagingRejectValue?: number | null
  netPackagingLossValue?: number | null
  knownPackagingLossValue?: number | null
  packagingLossValueCompleteness?: string | null
  productsPerHour?: number | null
  sellableProductsPerHour?: number | null
  producedProductsPerHour?: number | null
  p2ConfirmedProductsPerHour?: number | null
  visInspectedProductsPerHour?: number | null
  preManualSortSellableProductsPerHour?: number | null
  manualSortLossEstimate?: number | null
  manualSortLossPct?: number | null
  inferredP3OutputPerHour?: number | null
  inferredPackagedSellableProductsPerHour?: number | null
  dataCompletenessScore?: number
  trustRate?: number
  trustExplanation?: string
  matchingMode?: string
  isMatured?: boolean
  isPartial?: boolean
  expectedDownstreamReadyAtUtc?: string | null
  evidenceJson?: string
  rowBalanceJson?: string
  packagingMatchJson?: string
  benchmarkComparisonJson?: string
  predictionJson?: string
  dominantProblemCode?: string | null
  dominantProblemSummary?: string | null
  decisionPriorityJson?: string
  alertJson?: string
}

type CohortResponse = { status?: string, advisoryOnly?: boolean, cohort?: Cohort, message?: string }
type RefreshResponse = { status?: string, advisoryOnly?: boolean, refreshedCount?: number, refreshed?: unknown[], boundary?: string }

type LearningCohort = {
  cohortId?: string
  runId?: string
  productId?: string
  p1StartUtc?: string
  p1EndUtc?: string
  p1FirstSeq?: number | null
  p1LastSeq?: number | null
  p1Count?: number
  p2Count?: number
  p1ToP2MatchedCount?: number
  visFirstTsUtc?: string | null
  visLastTsUtc?: string | null
  visCount?: number
  visDefectCount?: number
  visDefectRatePct?: number | null
  p3StartTsComputedUtc?: string | null
  p3EndTsComputedUtc?: string | null
  p3Count?: number
  manualSortLossCount?: number
  manualSortLossPct?: number | null
  productsPerBox?: number | null
  expectedFullBoxCount?: number
  remainingLooseProducts?: number
  selectedBoxCount?: number
  averageBoxWeightG?: number | null
  minimumBoxWeightG?: number | null
  maximumBoxWeightG?: number | null
  boxWeightStdDevG?: number | null
  underweightBoxCount?: number
  underweightBoxPct?: number | null
  averageOverMinimumG?: number | null
  totalOverMinimumKg?: number | null
  underweightFullBoxLossUnits?: number | null
  giveawayKg?: number | null
  knownPackagingLossValue?: number | null
  producedProductsPerHour?: number | null
  p3ProductsPerHour?: number | null
  packagedProductsPerHour?: number | null
  expectedProductsPerHourFromMasterdata?: number | null
  expectedProductsPerHourFromHistoricalBaseline?: number | null
  productivityLossPct?: number | null
  oeeTotal?: number | null
  p1ToP2GrowthLength?: number | null
  p1ToP2GrowthWidth?: number | null
  p1ToP2GrowthHeight?: number | null
  p1ToP2GrowthVolume?: number | null
  p3OutOfSpecCount?: number
  p3OutOfSpecPct?: number | null
  dominantProblemCode?: string | null
  dominantProblemSummary?: string | null
  lineModelConfidence?: number
  dataCompletenessScore?: number
  actionReadinessStatus?: string
  recommendationAllowed?: boolean
  recommendationBlockedReason?: string | null
  dataQualityStatus?: string
  decisionPolicyStatus?: string
  evidenceJson?: string
  decisionPriorityJson?: string
}

type NumericRecommendationCandidate = {
  id?: string
  cohortId?: string
  recommendationType?: string
  parameterCode?: string
  currentObservedValue?: number | null
  targetValue?: number | null
  proposedAdjustment?: number | null
  unit?: string | null
  historicalSampleSize?: number
  confidence?: number
  expectedOeeImprovement?: number | null
  expectedProductivityImprovement?: number | null
  expectedManualSortLossReduction?: number | null
  expectedVISDefectReduction?: number | null
  expectedPackagingGiveawayReductionKg?: number | null
  expectedEconomicValue?: number | null
  expectedP3ComplianceChange?: number | null
  expectedAverageBoxWeightChangeG?: number | null
  expectedUnderweightRiskChangePct?: number | null
  successProbability?: number | null
  operatorSummary?: string | null
  engineerAuditSummary?: string | null
  underweightSafetyStatus?: string
  riskLevel?: string
  status?: string
  blockedReason?: string | null
  verificationWindowCohorts?: number
  historicalBasisJson?: string
  riskJson?: string
  evidenceJson?: string
}

type RecommendationSimulation = {
  expectedOeeChangeMin?: number | null
  expectedOeeChangeMax?: number | null
  expectedProductsPerHourChange?: number | null
  expectedManualSortLossChangePct?: number | null
  expectedVISDefectRateChangePct?: number | null
  expectedP3ComplianceChangePct?: number | null
  expectedAverageBoxWeightChangeG?: number | null
  expectedGiveawayChangeKg?: number | null
  expectedUnderweightRiskChangePct?: number | null
  expectedEconomicValue?: number | null
  confidence?: number
  verificationWindowCohorts?: number
  simulationJson?: string
}

type RecommendationVerification = {
  verificationStatus?: string
  completedVerificationCohorts?: number
  plannedVerificationCohorts?: number
  success?: boolean
  observedOeeChange?: number | null
  observedManualSortLossChangePct?: number | null
  observedVISDefectRateChangePct?: number | null
  observedGiveawayChangeKg?: number | null
}

type LearningResponse = { status?: string, advisoryOnly?: boolean, cohort?: LearningCohort, candidates?: NumericRecommendationCandidate[], simulations?: RecommendationSimulation[], message?: string, messages?: string[] }
type BaselineResponse = { status?: string, advisoryOnly?: boolean, comparableSampleSize?: number, matureApprovedSampleSize?: number, expectations?: Record<string, unknown>, bestStableBaseline?: LearningCohort | null, filterPolicy?: string }
type NumericRecommendationResponse = { status?: string, advisoryOnly?: boolean, noMachineControl?: boolean, candidates?: NumericRecommendationCandidate[] }
type SimulationResponse = { status?: string, advisoryOnly?: boolean, simulation?: RecommendationSimulation }
type VerificationResponse = { status?: string, advisoryOnly?: boolean, verification?: RecommendationVerification, outcome?: Record<string, unknown> }

type LlamaReasoningOutput = {
  dominantIssue?: string
  rootCauseHypotheses?: unknown[]
  recommendedAction?: string
  numericAdjustments?: unknown[]
  expectedImpact?: {
    oeePoints?: number | null
    productsPerHour?: number | null
    manualSortLossPct?: number | null
    visDefectRatePct?: number | null
    p3CompliancePct?: number | null
    averageBoxWeightG?: number | null
    giveawayKg?: number | null
    underweightRiskPct?: number | null
    economicValue?: number | null
  }
  confidence?: number | null
  successProbability?: number | null
  riskIfApplied?: string
  riskIfNotApplied?: string
  verificationPlan?: string
  requiredHumanApproval?: boolean
  reasonsForBlockingAction?: string[]
  missingEvidence?: string[]
  operatorSummary?: string
  engineerAuditSummary?: string
}

type LlamaReasoningTrace = {
  id?: string
  validationStatus?: string
  safetyStatus?: string
  fallbackUsed?: boolean
  usedInDecision?: boolean
  parsedResponseJson?: string
  parsedReasoning?: LlamaReasoningOutput
  rejectionReason?: string | null
  evidenceGovernanceVersion?: string
  evidenceQualityScore?: number | null
  poisoningRiskScore?: number | null
  llmDerivedEvidenceCount?: number
  reviewEvidenceCount?: number
  reviewEvidenceIncluded?: boolean
  primaryEvidenceEligible?: boolean
  evidenceGovernanceWarnings?: string[]
  evidenceSourceBreakdown?: Array<{ source?: string, count?: number, primaryEvidenceEligible?: boolean, description?: string }>
}

type LlamaReasoningResponse = { status?: string, advisoryOnly?: boolean, noMachineControl?: boolean, reasoning?: LlamaReasoningOutput, traceId?: string, reason?: string }
type LlamaLatestResponse = { status?: string, advisoryOnly?: boolean, trace?: LlamaReasoningTrace }

type CohortSummary = {
  total?: number
  matured?: number
  partial?: number
  lowTrust?: number
  unstableSignal?: number
  dataQuality?: {
    cohortsWithWarnings?: number
    weakPackagingCohorts?: number
    staleIncompleteCohorts?: number
    noAdviceAnalyticsEndpoint?: string
    pilotGuidance?: string
  }
  latest?: Cohort | null
  latestPartial?: Cohort | null
  latestMature?: Cohort | null
  latestReviewReady?: Cohort | null
  latestFineTuneReady?: Cohort | null
  fineTunePolicy?: { p3Policy?: string; adviceAllowedByDefault?: boolean; label?: string } | null
  latestMaturityState?: ServerMaturityState | null
  latestPartialMaturityState?: ServerMaturityState | null
  latestMatureMaturityState?: ServerMaturityState | null
  latestReviewReadyMaturityState?: ServerMaturityState | null
  latestFineTuneReadyMaturityState?: ServerMaturityState | null
  maturityGuidance?: Record<string, string>
  refreshEndpoint?: string
  advisoryOnlyBoundary?: string
  status?: string
  message?: string
}

type FineTuneRecommendation = {
  id?: string
  problem?: string
  probableCause?: string
  suggestedParameter?: string | null
  currentValue?: number | null
  suggestedValue?: number | null
  masterdataMin?: number | null
  masterdataMax?: number | null
  isOutsideMasterdataLimit?: boolean
  masterdataLimitBreached?: boolean
  overrideReason?: string | null
  overrideApprovalRequired?: boolean
  approvalRequired?: boolean
  advisoryOnly?: boolean
  adviceAvailable?: boolean
  noAdviceReason?: string | null
  trustRate?: number
  verificationWindowMinutes?: number
  trustExplanation?: string
  currentJson?: string
  suggestionJson?: string
  expectedAfterAdjustmentJson?: string
  deltaJson?: string
  limitationsJson?: string
  evidenceJson?: string
}

type ServerMaturityState = {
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

type AIReadiness = {
  enabled?: boolean
  status?: string
  stage?: string
  generatedAtUtc?: string
  advisoryOnlyBoundary?: string
  configuration?: {
    advisorEnabled?: boolean
    llmProviderConfigured?: boolean
    explanationLlmEnabled?: boolean
    deterministicTemplatesOnly?: boolean
    sensorApiKeyConfigured?: boolean
  }
  productionAiPolicy?: {
    deterministicRecommendations?: boolean
    explanationLlmOnControlPath?: boolean
    machineControlAllowed?: boolean
    humanAuthorityRequired?: boolean
  }
  dataContract?: {
    unavailableInputs?: Record<string, unknown>[]
    unavailableFieldRule?: string
    prohibitedClaims?: string[]
  }
  productionGovernanceSummary?: Record<string, unknown>
  cohortFlowSummary?: Record<string, unknown>
}

function fmt(value: number | null | undefined, digits = 2){
  if(value === null || value === undefined || Number.isNaN(value)) return '-'
  return value.toLocaleString(undefined, { maximumFractionDigits: digits })
}

function fmtDate(value: string | null | undefined){
  if(!value) return '-'
  const date = new Date(value)
  if(Number.isNaN(date.getTime())) return '-'
  return date.toLocaleString()
}

function parseJsonResult<T>(value: string | null | undefined, fallback: T, label: string): { value: T, error: string | null }{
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

function trustTone(trust: number | null | undefined): 'good' | 'warn' | 'bad' | 'info' | 'neutral'{
  const value = trust ?? 0
  if(value >= 70) return 'good'
  if(value >= 45) return 'warn'
  if(value > 0) return 'bad'
  return 'neutral'
}

function alertTone(severity: AlertSeverity | undefined): 'info' | 'warn' | 'error'{
  const normalized = (severity || '').toLowerCase()
  if(normalized === 'critical') return 'error'
  if(normalized === 'warning' || normalized === 'watch') return 'warn'
  return 'info'
}

function noAdviceExplanation(code: string | null | undefined){
  switch((code || '').toLowerCase()){
    case 'low_trust': return 'Insufficient data or weak matching; the recommendation would have low trust.'
    case 'underweight_risk_too_high': return 'Underweight risk is too high; AI does not recommend lowering the target.'
    case 'masterdata_missing': return 'Required masterdata limits are missing, so safe advice cannot be generated.'
    case 'cooldown_active': return 'A similar recommendation already exists recently; cooldown is active.'
    case 'inside_deadband':
    case 'hysteresis_deadband': return 'The deviation is inside the hysteresis deadband; no change is justified.'
    case 'vies_defects_elevated': return 'VIS/VIES defect rate is elevated; aggressive changes are blocked.'
    case 'cohort_not_mature': return 'The selected cohort is not mature yet; review is allowed, but advice is blocked.'
    case 'cohort_partial': return 'The selected cohort is partial or has unresolved downstream evidence.'
    case 'packaging_match_weak': return 'Packaging evidence is partial, ambiguous, weights-only, load-only, or not yet available.'
    case 'packaging_quality_too_low': return 'Packaging quality score is too low for a safe advice draft.'
    case 'trust_below_advice_threshold': return 'Trust is below the configured threshold for an advice draft.'
    case 'p3_inferred_review_only_policy': return 'Advice draft is disabled by policy because P3 is inferred-only on this line; review remains available.'
    case 'vis_cohort_evidence_too_weak': return 'VIS/VIES time-count cohort coverage is too weak for conservative advice.'
    case 'p3_inference_quality_too_low': return 'P3 count/window plausibility is too low, contaminated, or ambiguous.'
    case 'data_quality_risk': return 'Severe data-quality warnings block advice drafts.'
    case 'signal_unstable_or_benchmark_not_ready': return 'The signal is unstable or benchmark evidence is not ready.'
    case 'predicted_underweight_risk_too_high': return 'The predicted underweight risk after adjustment would exceed the safe threshold.'
    case 'dominant_upstream_issue_blocks_packaging_target_change': return 'A higher-priority upstream dimensional, sorting, quality, or underweight issue blocks packaging target changes.'
    case 'deviation_not_actionable': return 'The signal is not material or stable enough for action.'
    default: return code || 'No recommendation is available.'
  }
}

function JsonBlock({ value }: { value: unknown }){
  return <pre className="codeBlock" style={{ whiteSpace:'pre-wrap', overflowX:'auto', maxHeight: 360 }}>{JSON.stringify(value, null, 2)}</pre>
}

function asRecord(value: unknown): Record<string, unknown>{
  return value && typeof value === 'object' && !Array.isArray(value) ? value as Record<string, unknown> : {}
}

function asArray(value: unknown): unknown[]{
  return Array.isArray(value) ? value : []
}

function asStringArray(value: unknown): string[]{
  return asArray(value).map(x => String(x)).filter(Boolean)
}

function asNumber(value: unknown): number | null{
  if(typeof value === 'number' && Number.isFinite(value)) return value
  if(typeof value === 'string' && value.trim() !== ''){
    const parsed = Number(value)
    if(Number.isFinite(parsed)) return parsed
  }
  return null
}


function downstreamIdentityWarning(evidence: Record<string, unknown>){
  return '10-minute P1-anchored cohort model: P2 is strict one-to-one by sequence. VIS is aligned by count/flow with shuffled order allowed. P3 uses VIS timestamps plus encoder-speed travel time. Packaging is derived from P3Count / ProductsPerBox and box weights.'
}

function metricValue(value: unknown, digits = 2, suffix = ''){
  const n = asNumber(value)
  return n === null ? '-' : `${fmt(n, digits)}${suffix}`
}

function niceKey(value: string){
  return value.replace(/([A-Z])/g, ' $1').replace(/_/g, ' ').replace(/^./, x => x.toUpperCase())
}

function trustDecisionLabel(trust: number | null | undefined){
  const value = trust ?? 0
  if(value >= 75) return 'High trust - use with normal human review'
  if(value >= 55) return 'Medium trust - review evidence before acting'
  if(value >= 35) return 'Low trust - wait for more downstream data'
  return 'Very low trust - advisory signal only'
}

function MetricCard({ label, value, hint, tone }: { label: string, value: React.ReactNode, hint?: React.ReactNode, tone?: 'good'|'warn'|'bad'|'info'|'neutral' }){
  return <div className="kpiCard"><div className="kpiLabel">{label}</div><div className="kpiValue">{value}</div>{hint ? <div className="kpiSub">{hint}</div> : null}{tone ? <div style={{ marginTop: 8 }}><Pill tone={tone}>{tone}</Pill></div> : null}</div>
}

function MiniCohortCard({ title, cohort }: { title: string, cohort?: Cohort | null }){
  if(!cohort) return <div className="cardSub"><div className="cardTitle">{title}</div><div className="hint">No cohort available.</div></div>
  return (
    <div className="cardSub">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div className="cardTitle">{title}</div>
        <Pill tone={cohort.isMatured && !cohort.isPartial ? 'good' : 'warn'}>{cohort.isMatured && !cohort.isPartial ? 'mature' : 'partial/early'}</Pill>
      </div>
      <div className="hint" style={{ marginTop: 6 }}>{fmtDate(cohort.bucketEndUtc)} · {maturityTier(cohort)} · Trust {fmt(cohort.trustRate, 0)}%</div>
      <div className="row" style={{ marginTop: 8 }}>
        <span className="badge">P1 {cohort.p1Count ?? 0}</span>
        <span className="badge">P3 {cohort.p3Count ?? 0}</span>
        <span className="badge">Boxes {cohort.packagingMatchedBoxCount ?? 0}</span>
        <span className="badge">Mode {cohort.matchingMode || '-'}</span>
      </div>
    </div>
  )
}


function valueOrFallback(value: unknown, fallback: string){
  if(value === null || value === undefined || value === '') return fallback
  return String(value)
}

function dominantIssueText(code: string, title: string){
  const text = `${code} ${title}`.toLowerCase()
  if(text.includes('underweight')) return 'Underweight risk is the first safety check. Confirm box minimums before any target reduction.'
  if(text.includes('pack')) return 'Packaging flow or giveaway is the visible constraint. Check box counts, box weights, and packaging interruptions.'
  if(text.includes('vis') || text.includes('defect')) return 'Vision defects are elevated. Check defect class, camera/lighting, and upstream shaping before packaging changes.'
  if(text.includes('sort') || text.includes('p3')) return 'Loss appears after VIS and before or at P3. Check manual sorting, P3 rejects, and dimensional tolerance.'
  if(text.includes('row') || text.includes('lane') || text.includes('p1') || text.includes('p2')) return 'Upstream shape or lane balance may be limiting stable output. Check P1/P2 uniformity before packaging changes.'
  return 'Review the highlighted evidence before requesting advice. The AI is advisory-only and cannot change settings.'
}

function ReadinessRibbon({ value, cohort, summary }: { value: AIReadiness | null, cohort?: Cohort | null, summary?: CohortSummary | null }){
  const governance = asRecord(value?.productionGovernanceSummary)
  const policy = value?.productionAiPolicy
  const configuration = value?.configuration
  const enabled = value?.enabled ?? configuration?.advisorEnabled ?? false
  const llmText = configuration?.explanationLlmEnabled ? 'LLM wording allowed' : 'Deterministic wording'
  const machineControlBlocked = policy?.machineControlAllowed === false || !policy?.machineControlAllowed
  const trust = cohort?.trustRate
  const selectedTone = trustTone(trust)
  const dataQualityStatus = cohort ? (selectedTone === 'good' ? 'Ready' : selectedTone === 'warn' ? 'Review' : 'Limited') : (summary?.latest ? 'Select cohort' : 'No cohort')
  const governanceStatus = valueOrFallback(governance.status || value?.stage, 'Governance not loaded')
  return (
    <section className="aiReadinessRibbon" aria-label="AI readiness summary">
      <div className="aiReadinessRibbon__header">
        <div>
          <div className="aiEyebrow">AI readiness</div>
          <div className="aiReadinessRibbon__title">Advisory-only production support</div>
        </div>
        <Pill tone={enabled ? 'warn' : 'info'}>{enabled ? 'runtime enabled' : 'runtime gated'}</Pill>
      </div>
      <div className="aiReadinessRibbon__grid">
        <div className="aiReadinessItem"><span>Control mode</span><strong>Advisory only</strong><small>No PLC / SCADA / HMI writes</small></div>
        <div className="aiReadinessItem"><span>AI wording</span><strong>{llmText}</strong><small>{configuration?.llmProviderConfigured ? 'Provider configured' : 'No provider required'}</small></div>
        <div className="aiReadinessItem"><span>Machine control</span><strong>{machineControlBlocked ? 'Blocked' : 'Check policy'}</strong><small>Human authority required</small></div>
        <div className="aiReadinessItem"><span>Governance gate</span><strong>{governanceStatus}</strong><small>{value?.generatedAtUtc ? `Updated ${fmtDate(value.generatedAtUtc)}` : 'Readiness endpoint'}</small></div>
        <div className="aiReadinessItem"><span>Selected evidence</span><strong>{dataQualityStatus}</strong><small>{cohort ? `Trust ${fmt(trust,0)}% · ${maturityTier(cohort)}` : 'No cohort selected'}</small></div>
      </div>
      {value?.status ? <div className="aiReadinessRibbon__note">{value.status}</div> : null}
    </section>
  )
}

function MainDecisionCard({ cohort, value, advice, review }: { cohort: Cohort | null, value: Record<string, unknown>, advice: FineTuneRecommendation | null, review: FineTuneReview | null }){
  const dominant = asRecord(value.dominantProblem)
  const priorities = (asArray(value.priorities).map(asRecord) as Record<string, unknown>[]).sort((a,b) => (asNumber(a.rank) ?? 99) - (asNumber(b.rank) ?? 99))
  const firstPriority = priorities[0] || {}
  const code = String(dominant.code || firstPriority.code || cohort?.dominantProblemCode || 'review_needed')
  const title = String(dominant.title || firstPriority.title || advice?.problem || cohort?.dominantProblemSummary || 'Select or analyze a cohort')
  const evidence = String(firstPriority.evidence || dominant.evidence || advice?.probableCause || cohort?.trustExplanation || 'No dominant evidence loaded yet.')
  const action = String(firstPriority.action || dominant.action || dominantIssueText(code, title))
  const packagingAllowed = value.packagingOptimizationAllowed
  const blocked = packagingAllowed === false || code.toLowerCase().includes('underweight') || review?.canCreateAdvice === false || advice?.adviceAvailable === false
  const tone: 'good'|'warn'|'bad'|'info'|'neutral' = !cohort ? 'info' : code.toLowerCase().includes('underweight') ? 'bad' : blocked ? 'warn' : 'good'
  const noAdviceReason = advice?.noAdviceReason || review?.noAdviceReasons?.[0]
  return (
    <section className="aiDecisionHero" aria-label="Main AI decision">
      <div className="aiDecisionHero__main">
        <div className="aiEyebrow">Main decision</div>
        <h2>{title}</h2>
        <p>{cohort ? evidence : 'Use Analyze latest 10-minute cohort or select a recent cohort to load evidence.'}</p>
        <div className="aiDecisionHero__actions">
          <Pill tone={tone}>{niceKey(code)}</Pill>
          <Pill tone={trustTone(cohort?.trustRate)}>Trust {fmt(cohort?.trustRate, 0)}%</Pill>
          <Pill tone="info">Human review required</Pill>
        </div>
      </div>
      <div className="aiDecisionHero__checklist">
        <div className="aiDecisionStep">
          <span>What to check</span>
          <strong>{cohort ? action : 'Create or select a cohort first.'}</strong>
        </div>
        <div className="aiDecisionStep">
          <span>Do not do</span>
          <strong>{blocked ? 'Do not lower packaging target or change process settings until the blocking evidence is reviewed.' : 'Do not apply any recommendation automatically; use normal approval flow.'}</strong>
        </div>
        <div className="aiDecisionStep">
          <span>Status</span>
          <strong>{noAdviceReason ? noAdviceExplanation(noAdviceReason) : advice?.adviceAvailable ? 'Advice draft is available for human review.' : 'No machine-control action is possible from this page.'}</strong>
        </div>
      </div>
    </section>
  )
}

type ProcessStageTone = 'good' | 'warn' | 'bad' | 'neutral' | 'info'

function stageToneFor(stageKey: string, cohort: Cohort | null, decisionCode: string, decisionTitle: string): ProcessStageTone{
  if(!cohort) return 'neutral'
  const text = `${decisionCode} ${decisionTitle}`.toLowerCase()
  if(stageKey === 'packaging' && (text.includes('pack') || (cohort.underweightRiskPct ?? 0) > 0 || (cohort.giveawayKg ?? 0) > 0)) return text.includes('underweight') ? 'bad' : 'warn'
  if(stageKey === 'p3' && (text.includes('p3') || text.includes('sort') || (cohort.p3RejectRatePct ?? 0) > 0 || (cohort.manualSortLossEstimate ?? 0) > 0)) return 'warn'
  if(stageKey === 'vis' && (text.includes('vis') || text.includes('defect') || (cohort.visDefectRatePct ?? 0) >= 3)) return 'warn'
  if(stageKey === 'p2' && (text.includes('p2') || text.includes('lane') || text.includes('row'))) return 'warn'
  if(stageKey === 'p1' && (text.includes('p1') || text.includes('dough'))) return 'warn'
  if(stageKey === 'oven' && text.includes('oven')) return 'warn'
  if(stageKey === 'proofer' && text.includes('proofer')) return 'warn'
  return 'good'
}

function ProcessStageCausalMap({ cohort, decisionPriority, processContext }: { cohort: Cohort | null, decisionPriority: Record<string, unknown>, processContext: Record<string, unknown> }){
  const dominant = asRecord(decisionPriority.dominantProblem)
  const code = String(dominant.code || cohort?.dominantProblemCode || '')
  const title = String(dominant.title || cohort?.dominantProblemSummary || '')
  const hasTelemetry = processContext.hasTelemetry !== false && (asNumber(processContext.telemetryEvents) ?? 0) > 0
  const stages = [
    { key:'p1', label:'P1 dough', sub: cohort ? `${cohort.p1Count ?? 0} pcs` : 'not loaded' },
    { key:'proofer', label:'Proofer', sub: hasTelemetry ? 'telemetry' : 'limited data' },
    { key:'p2', label:'P2 shape', sub: cohort ? `${cohort.p2Count ?? 0} pcs` : 'not loaded' },
    { key:'oven', label:'Oven', sub: hasTelemetry ? 'telemetry' : 'limited data' },
    { key:'vis', label:'VIS quality', sub: cohort ? `${fmt(cohort.visDefectRatePct,1)}% defects` : 'not loaded' },
    { key:'cooler', label:'Cooler / freezer', sub: hasTelemetry ? 'telemetry' : 'limited data' },
    { key:'p3', label:'P3 weight', sub: cohort ? `${fmt(cohort.p3RejectRatePct,1)}% reject` : 'not loaded' },
    { key:'packaging', label:'Packaging', sub: cohort ? `${cohort.packagingMatchedBoxCount ?? 0} boxes` : 'not loaded' },
  ]
  return (
    <section className="aiProcessMapCard card" aria-label="Process-stage causal map">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div>
          <div className="cardTitle">Process-stage causal map</div>
          <div className="hint">Follow the product flow from dough to packaging. Grey means limited evidence; yellow/red means review priority.</div>
        </div>
        <Pill tone={cohort ? 'info' : 'warn'}>{cohort ? 'cohort evidence' : 'waiting for cohort'}</Pill>
      </div>
      <div className="aiProcessMap" role="list">
        {stages.map((stage, index) => {
          const tone = stageToneFor(stage.key, cohort, code, title)
          return (
            <React.Fragment key={stage.key}>
              <div className={`aiProcessStage aiProcessStage--${tone}`} role="listitem">
                <span>{index + 1}</span>
                <strong>{stage.label}</strong>
                <small>{stage.sub}</small>
              </div>
              {index < stages.length - 1 ? <div className="aiProcessArrow" aria-hidden="true">→</div> : null}
            </React.Fragment>
          )
        })}
      </div>
      <div className="aiProcessLegend">
        <span><i className="aiLegendGood" /> stable</span>
        <span><i className="aiLegendWarn" /> review</span>
        <span><i className="aiLegendBad" /> blocking risk</span>
        <span><i className="aiLegendNeutral" /> missing or not loaded</span>
      </div>
    </section>
  )
}

function WhatAiCannotSeeCard({ readiness }: { readiness: AIReadiness | null }){
  const dataContract = readiness?.dataContract
  const fromBackend = (dataContract?.unavailableInputs || []).map(asRecord)
  const fallback: Record<string, unknown>[] = [
    { domain:'Material', fieldGroup:'material lot / supplier lot', requiredBeforeUse:'Integrate material-lot traceability.', prohibitedClaim:'Do not claim material lot caused the issue.' },
    { domain:'Operator', fieldGroup:'operator or crew identity', requiredBeforeUse:'Add approved operator/crew fields.', prohibitedClaim:'Do not blame an operator or crew.' },
    { domain:'PLC / SCADA / HMI', fieldGroup:'fault codes, alarms, control state', requiredBeforeUse:'Integrate read-only fault/alarm history.', prohibitedClaim:'Do not claim equipment fault without evidence.' },
    { domain:'Checkweigher', fieldGroup:'per-piece checkweigher weight', requiredBeforeUse:'Integrate per-piece checkweigher events.', prohibitedClaim:'Do not treat box weight as per-piece weight.' },
    { domain:'Packaging faults', fieldGroup:'packaging machine fault code', requiredBeforeUse:'Integrate read-only packaging fault history.', prohibitedClaim:'Do not claim packaging machine fault code caused the issue.' },
    { domain:'Water temperature', fieldGroup:'water temperature', requiredBeforeUse:'Add a trusted water-temperature source.', prohibitedClaim:'Do not use water temperature as evidence yet.' },
  ]
  const inputs = (fromBackend.length ? fromBackend : fallback).slice(0, 7)
  return (
    <section className="card aiCannotSeeCard" aria-label="AI missing information">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div>
          <div className="cardTitle">What the AI cannot see</div>
          <div className="hint">These limits are shown on purpose. They protect operators from false root-cause claims.</div>
        </div>
        <Pill tone="warn">limitations visible</Pill>
      </div>
      <div className="aiMissingGrid">
        {inputs.map((item, index) => (
          <div className="aiMissingItem" key={`${String(item.domain || item.Domain || index)}-${index}`}>
            <span>{String(item.domain || item.Domain || 'Missing input')}</span>
            <strong>{String(item.fieldGroup || item.FieldGroup || 'Unavailable field')}</strong>
            <small>{String(item.prohibitedClaim || item.ProhibitedClaim || item.requiredBeforeUse || item.RequiredBeforeUse || 'Do not use as evidence until integrated.')}</small>
          </div>
        ))}
      </div>
      {dataContract?.unavailableFieldRule ? <div className="aiCannotSeeCard__rule">{dataContract.unavailableFieldRule}</div> : null}
    </section>
  )
}

function NoAdvicePanel({ advice, review }: { advice: FineTuneRecommendation | null, review: FineTuneReview | null }){
  const reasons = advice?.noAdviceReason ? [noAdviceExplanation(advice.noAdviceReason)] : review?.noAdviceReasons || []
  if(advice?.adviceAvailable) return null
  if(!advice && !review) return null
  return (
    <StatusBanner
      tone="warn"
      title="No advice draft available"
      message={
        <div>
          <div>{advice?.probableCause || review?.reason || 'AI Advisor does not hide no-advice; the reason is shown for audit.'}</div>
          {reasons.length ? <ul style={{ margin:'8px 0 0 18px' }}>{reasons.map((x, i) => <li key={`${x}-${i}`}>{x}</li>)}</ul> : null}
        </div>
      }
    />
  )
}


function TrustMeter({ trust, explanation }: { trust?: number | null, explanation?: string }){
  const value = Math.max(0, Math.min(100, Math.round(trust ?? 0)))
  const tone = trustTone(value)
  return (
    <div className="cardSub" style={{ marginTop: 12 }}>
      <div className="row" style={{ justifyContent:'space-between', alignItems:'center' }}>
        <div>
          <div className="cardTitle">Trust meter</div>
          <div className="hint">{trustDecisionLabel(value)}</div>
        </div>
        <Pill tone={tone}>Trust {value}%</Pill>
      </div>
      <div style={{ height: 12, borderRadius: 999, background:'#e5e7eb', overflow:'hidden', marginTop: 10 }} aria-label={`Trust ${value}%`}>
        <div style={{ width: `${value}%`, height:'100%', background: value >= 70 ? '#16a34a' : value >= 45 ? '#d97706' : '#dc2626' }} />
      </div>
      <div className="hint" style={{ marginTop: 8 }}>{explanation || 'No trust explanation available.'}</div>
    </div>
  )
}

function ZoneMiniTable({ data }: { data: Record<string, unknown> }){
  const zones = ['left', 'middle', 'right'].map(name => ({ name, value: asRecord(data[name]) }))
  return (
    <table className="table dataTable" style={{ marginTop: 10 }}>
      <thead><tr><th>Zone</th><th>Positions</th><th>Avg volume</th><th>Dimension deviation</th><th>Count</th></tr></thead>
      <tbody>
        {zones.map(z => <tr key={z.name}>
          <td>{niceKey(z.name)}</td>
          <td>{asArray(z.value.positions).join(', ') || '-'}</td>
          <td>{metricValue(z.value.averageVolumeMm3, 0, 'mm³')}</td>
          <td>{metricValue(z.value.deviationPct, 2, '%')}</td>
          <td>{metricValue(z.value.count, 0)}</td>
        </tr>)}
      </tbody>
    </table>
  )
}


function ProcessContextPanel({ value }: { value: Record<string, unknown> }){
  const metrics = asArray(value.metrics).map(asRecord) as Record<string, unknown>[]
  const warnings = asStringArray(value.warnings)
  const hasTelemetry = value.hasTelemetry !== false && (metrics.some(m => (asNumber(m.samples) ?? 0) > 0) || (asNumber(value.telemetryEvents) ?? 0) > 0)
  const outCount = asNumber(value.outOfRangeMetricCount) ?? 0
  const severe = value.hasSevereOutOfRange === true
  const tone: 'good'|'warn'|'bad'|'info'|'neutral' = !hasTelemetry ? 'neutral' : severe ? 'bad' : outCount > 0 ? 'warn' : 'good'
  const stageInfluence = asArray(value.stageInfluence).map(asRecord) as Record<string, unknown>[]
  const processFlowMap = asRecord(value.processFlowMap)
  const visibleMetrics = metrics.filter(m => (asNumber(m.samples) ?? 0) > 0 || String(m.severity || '') !== 'ok').slice(0, 12)
  return (
    <div className="card">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div>
          <div className="cardTitle">Process & environment context</div>
          <div className="hint">Proofer, oven, ambient, humidity, dough temperature, line speed and other telemetry are used as possible root-cause evidence only when actual readings exist and coincide with real losses.</div>
        </div>
        <Pill tone={tone}>{!hasTelemetry ? 'missing telemetry' : severe ? 'severe out-of-range' : outCount > 0 ? 'watch' : 'in range'}</Pill>
      </div>
      <StatusBanner tone="info" title="Stage-specific process map" message="Proofer is between P1 and P2 and can influence P2 dimensional growth. Oven is between P2 and VIS and can influence VIS defects. Cooler/freezer are after VIS and before P3 and can influence P3 dimensions. Use each factor only for the stage it can physically influence." />
      {!hasTelemetry ? <StatusBanner tone="warn" title="Process telemetry missing" message="The AI must not claim proofer, oven, ambient, humidity, line-speed, or dough-temperature causality without actual telemetry rows in the cohort window." /> : null}
      {hasTelemetry && outCount > 0 ? <StatusBanner tone={severe ? 'error' : 'warn'} title="Process factor out of range" message="Use this as possible root-cause evidence only if the factor belongs to the affected stage: proofer→P2 growth, oven→VIS defects, cooler/freezer→P3 dimensions. Do not change process settings automatically." /> : null}
      <div className="kpiGrid" style={{ marginTop: 12 }}>
        <MetricCard label="Telemetry events" value={metricValue(value.telemetryEvents, 0)} hint="LineTelemetryEvents in the cohort process window." />
        <MetricCard label="Out-of-range factors" value={metricValue(value.outOfRangeMetricCount, 0)} hint="Requires real loss correlation before recommendation." tone={outCount > 0 ? 'warn' : 'good'} />
        <MetricCard label="Severe factor" value={severe ? 'Yes' : 'No'} hint="Severe means high out-of-range sample share." tone={severe ? 'bad' : 'good'} />
        <MetricCard label="Policy" value="Context only" hint="Telemetry never overrides underweight/P3/dimensional evidence by itself." />
      </div>
      {stageInfluence.length ? <div className="tableWrap" style={{ marginTop: 10 }}>
        <table className="table dataTable"><thead><tr><th>Stage</th><th>Equipment</th><th>Observed issue</th><th>Out of range</th><th>Interpretation</th></tr></thead>
          <tbody>{stageInfluence.map((st, i) => <tr key={`${st.stage || i}`}><td>{String(st.stage || '-')}</td><td>{String(st.equipment || '-')}</td><td>{String(st.observedLossOrVariation ?? '-')}</td><td>{String(st.outOfRange ?? '-')}</td><td>{String(st.interpretation || '-')}</td></tr>)}</tbody>
        </table>
      </div> : null}
      {visibleMetrics.length ? <div className="tableWrap" style={{ marginTop: 10 }}>
        <table className="table dataTable"><thead><tr><th>Factor</th><th>Stage</th><th>Avg</th><th>Limits</th><th>Out of range</th><th>Impact</th></tr></thead>
          <tbody>{visibleMetrics.map((m, i) => <tr key={`${m.code || i}`}><td>{String(m.label || m.code || '-')}</td><td>{String(m.stagePath || m.stage || '-')}</td><td>{metricValue(m.average, 2, String(m.unit || ''))}</td><td>{`${metricValue(m.minLimit,2)} / ${metricValue(m.target,2)} / ${metricValue(m.maxLimit,2)}`}</td><td>{metricValue(m.outOfRangePct, 2, '%')}</td><td>{String(m.impact || '-')}</td></tr>)}</tbody>
        </table>
      </div> : null}
      {warnings.length ? <StatusBanner tone="info" title="Process context notes" message={<ul style={{ margin:'0 0 0 18px' }}>{warnings.slice(0,4).map((x, i) => <li key={`${x}-${i}`}>{x}</li>)}</ul>} /> : null}
    </div>
  )
}

function DecisionPriorityPanel({ cohort, value }: { cohort: Cohort, value: Record<string, unknown> }){
  const dominant = asRecord(value.dominantProblem)
  const priorities = (asArray(value.priorities).map(asRecord) as Record<string, unknown>[]).sort((a,b) => (asNumber(a.rank) ?? 99) - (asNumber(b.rank) ?? 99))
  const code = String(dominant.code || cohort.dominantProblemCode || 'unknown')
  const title = String(dominant.title || cohort.dominantProblemSummary || 'No dominant problem available')
  const allowed = value.packagingOptimizationAllowed
  const blocking = allowed === false || priorities.some(p => p.blocksPackagingOptimization === true && (asNumber(p.rank) ?? 99) <= 5)
  const observedVisCount = cohort.visTotalCount ?? cohort.visCount ?? 0
  const p3Pending = (cohort.p3Count ?? 0) === 0 && observedVisCount > 0
  const tone: 'good'|'warn'|'bad'|'info'|'neutral' = code === 'UNDERWEIGHT_RISK' ? 'bad' : blocking ? 'warn' : p3Pending ? 'info' : 'good'
  const bannerTone: 'warn'|'info'|'success'|'error' = code === 'UNDERWEIGHT_RISK' ? 'error' : blocking ? 'warn' : p3Pending ? 'info' : 'success'
  const priorityMessage = p3Pending
    ? 'This cohort has not reached P3/packaging yet. Review only observed P1/P2/VIS evidence; do not treat missing P3 as manual-sort loss.'
    : blocking
      ? 'A safety/evidence gate is blocking numeric action. Use only observed stage evidence; do not infer downstream loss from missing P3 or packaging data.'
      : 'Numeric recommendations can be reviewed only with human approval and safe evidence gates.'
  return (
    <div className="card">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div>
          <div className="cardTitle">Main priority for this 10-minute cohort</div>
          <div className="hint">AI decision policy combines P1/P2 uniformity, VIS defects, VIS→P3 sort loss, P3 dimensional compliance, and packaging giveaway.</div>
        </div>
        <Pill tone={tone}>{niceKey(code)}</Pill>
      </div>
      <StatusBanner tone={bannerTone} title={title} message={priorityMessage} />
      <div className="kpiGrid" style={{ marginTop: 12 }}>
        <MetricCard label="Underweight priority" value={`${fmt(cohort.underweightRiskPct,2)}%`} hint={`${cohort.underweightBoxCount ?? 0} boxes below minimum`} tone={(cohort.underweightBoxCount || 0) > 0 ? 'bad' : 'good'} />
        <MetricCard label="P3 dimensional non-compliance" value={`${fmt(cohort.p3RejectRatePct,2)}%`} hint="P3 must remain within masterdata dimensional min/max limits." tone={(cohort.p3RejectRatePct || 0) > 0 ? 'warn' : 'good'} />
        <MetricCard label="Manual sort loss" value={fmt(cohort.manualSortLossEstimate,0)} hint={`${fmt(cohort.manualSortLossPct,2)}% VIS→P3 loss`} tone={(cohort.manualSortLossPct || 0) >= 5 ? 'warn' : 'neutral'} />
        <MetricCard label="Packaging giveaway" value={`${fmt(cohort.giveawayKg,3)} kg`} hint="Only optimize after upstream priorities are stable." tone={(cohort.giveawayKg || 0) > 0 ? 'warn' : 'neutral'} />
      </div>
      {priorities.length ? <div className="tableWrap" style={{ marginTop: 10 }}>
        <table className="table dataTable"><thead><tr><th>Rank</th><th>Issue</th><th>Evidence</th><th>Action</th></tr></thead>
          <tbody>{priorities.slice(0,6).map((p,i) => <tr key={`${p.code || i}`}><td>{metricValue(p.rank,0)}</td><td>{String(p.title || p.code || '-')}</td><td>{String(p.evidence || '-')}</td><td>{String(p.action || '-')}</td></tr>)}</tbody>
        </table>
      </div> : null}
      <p className="hint" style={{ marginTop: 10 }}>{String(value.rule || 'Do not lower packaging target when upstream dimensional/sorting/underweight issues dominate.')}</p>
    </div>
  )
}

function RowBalancePanel({ value }: { value: Record<string, unknown> }){
  const positions = asNumber(value.positions) ?? 0
  const limitations = asStringArray(value.limitations)
  const worst = asArray(value.worstPositions).map(asRecord)
  const confirmedAt = asArray(value.confirmedAt).join(', ') || '-'
  const inferredAt = asArray(value.inferredAt).join(', ') || 'none'
  return (
    <div className="card">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div>
          <div className="cardTitle">Row/lane balance</div>
          <div className="hint">P1/P2 dimensional uniformity by row/lane. Large middle/side differences create packaging giveaway or underweight risk.</div>
        </div>
        <Pill tone={positions >= 3 ? 'info' : 'warn'}>{positions >= 3 ? 'structured' : 'limited data'}</Pill>
      </div>
      {positions > 0 && positions < 3 ? <StatusBanner tone="warn" title="Limited row analysis" message="Fewer than 3 positions are available, so left/middle/right grouping may not be meaningful." /> : null}
      <div className="kpiGrid" style={{ marginTop: 12 }}>
        <MetricCard label="Positions" value={metricValue(value.positions, 0)} hint={`Confirmed at: ${confirmedAt}`} />
        <MetricCard label="Dominant pattern" value={String(value.dominantPattern || '-')} hint={`Inferred at: ${inferredAt}`} tone={String(value.dominantPattern || '').includes('smaller') || String(value.dominantPattern || '').includes('drift') ? 'warn' : 'neutral'} />
        <MetricCard label="Dimension deviation" value={metricValue(value.rowToRowDimensionDeviationPct ?? value.rowToRowDeviationPct, 2, '%')} hint="Max position volume deviation versus global average." />
        <MetricCard label="Confidence" value={metricValue(asNumber(value.confidence) !== null ? (asNumber(value.confidence)! * 100) : null, 0, '%')} hint="Row/lane confidence is data-quality dependent." />
      </div>
      <ZoneMiniTable data={value} />
      {worst.length ? <div className="tableWrap" style={{ marginTop: 10 }}>
        <table className="table dataTable">
          <thead><tr><th>Worst position</th><th>Avg volume</th><th>Dimension deviation</th><th>Count</th></tr></thead>
          <tbody>{worst.slice(0,5).map((w, i) => <tr key={`${w.coordinate || w.position}-${i}`}><td>{String(w.coordinate || w.position || '-')}</td><td>{metricValue(w.averageVolumeMm3, 0, 'mm³')}</td><td>{metricValue(w.deviationPct, 2, '%')}</td><td>{metricValue(w.count, 0)}</td></tr>)}</tbody>
        </table>
      </div> : null}
      {limitations.length ? <StatusBanner tone="info" title="Row/lane limitations" message={<ul style={{ margin:'0 0 0 18px' }}>{limitations.map((x, i) => <li key={`${x}-${i}`}>{x}</li>)}</ul>} /> : null}
    </div>
  )
}

function PackagingMatchPanel({ value }: { value: Record<string, unknown> }){
  const losses = asRecord(value.losses)
  const limitations = asStringArray(value.limitations)
  const mode = String(value.mode || '-').toLowerCase()
  const partialOrInferred = mode.includes('partial') || mode.includes('inferred') || String(value.status || '').toLowerCase().includes('partial')
  return (
    <div className="card">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div>
          <div className="cardTitle">P3 → packaging match</div>
          <div className="hint">Packaging is count-based from P3 output: expected boxes = P3 count / masterdata products-per-box.</div>
        </div>
        <Pill tone={partialOrInferred ? 'warn' : 'info'}>{String(value.mode || value.status || 'unknown')}</Pill>
      </div>
      {partialOrInferred ? <StatusBanner tone="warn" title="Inferred packaging linkage" message="Packaging uses P3 count and masterdata products-per-box. Box weights are selected by expected box index; there is no per-bread identity; packaging is based on box count and weight records." /> : null}
      <div className="kpiGrid" style={{ marginTop: 12 }}>
        <MetricCard label="Coverage" value={metricValue(value.weightCoveragePct ?? value.coveragePct, 2, '%')} hint={`expected boxes: ${metricValue(value.expectedFullBoxCount,0)} · loose products: ${metricValue(value.remainingLooseProducts,0)}`} />
        <MetricCard label="Matched boxes" value={metricValue(value.matchedBoxes, 0)} hint={`${asArray(value.pairs).length || asArray(value.selectedWeights).length} selected box weights · ${asArray(value.selectedLoads).length} load records`} />
        <MetricCard label="Products per box" value={metricValue(value.productsPerBox, 0)} hint="From packaging masterdata." />
        <MetricCard label="Status" value={String(value.status || '-')} hint="Partial means wait for refresh/mature data before advice." tone={String(value.status || '').toLowerCase().includes('partial') ? 'warn' : 'info'} />
        <MetricCard label="Giveaway" value={`${metricValue(losses.giveawayKg, 3)} kg`} hint={`Value: ${metricValue(losses.giveawayValue,2)}`} tone={(asNumber(losses.giveawayKg) ?? 0) > 0 ? 'warn' : 'good'} />
        <MetricCard label="Underweight full-box loss" value={`${metricValue(losses.underweightFullBoxLossKg, 3)} kg`} hint={`Value: ${metricValue(losses.underweightFullBoxLossValue,2)}`} tone={(asNumber(losses.underweightFullBoxLossKg) ?? 0) > 0 ? 'bad' : 'good'} />
        <MetricCard label="Packaging reject value" value={metricValue(losses.packagingRejectValue, 2)} hint="Null means unavailable in schema, not zero loss." tone={losses.packagingRejectValue == null ? 'warn' : 'neutral'} />
        <MetricCard label="Known packaging loss" value={metricValue(losses.knownPackagingLossValue ?? losses.netPackagingLossValue, 2)} hint={`Value completeness: ${String(losses.valueCompleteness || 'unknown')}. Net is null unless all major value components are known.`} tone={(asNumber(losses.knownPackagingLossValue ?? losses.netPackagingLossValue) ?? 0) > 0 ? 'warn' : 'neutral'} />
      </div>
      {limitations.length ? <StatusBanner tone="info" title="Packaging limitations" message={<ul style={{ margin:'0 0 0 18px' }}>{limitations.map((x, i) => <li key={`${x}-${i}`}>{x}</li>)}</ul>} /> : null}
    </div>
  )
}

function OutputBreakdownPanel({ cohort, evidence }: { cohort: Cohort, evidence: Record<string, unknown> }){
  const throughput = asRecord(evidence.throughput)
  const output = asRecord(evidence.output || throughput.outputBreakdown)
  const produced = cohort.producedProductsPerHour ?? cohort.productsPerHour ?? asNumber(output.producedProductsPerHour)
  const p3Output = cohort.inferredP3OutputPerHour ?? asNumber(output.inferredP3OutputProductsPerHour)
  const packaged = cohort.inferredPackagedSellableProductsPerHour ?? asNumber(output.inferredPackagedSellableProductsPerHour)
  return (
    <div className="card">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div>
          <div className="cardTitle">Output / sellable breakdown</div>
          <div className="hint">Manual sorting before P3 means there is no single exact final sellable/hour KPI.</div>
        </div>
        <Pill tone="warn">downstream inferred</Pill>
      </div>
      <StatusBanner tone="warn" title="Final packaged output is count-derived" message="Produced/hour is measured at P1. P3 output is counted after manual sorting. Packaging output is derived from P3Count / ProductsPerBox and available box weights." />
      <div className="kpiGrid" style={{ marginTop: 12 }}>
        <MetricCard label="Produced at P1/hour" value={fmt(produced, 1)} hint="Physical cohort production rate at P1." />
        <MetricCard label="P2 confirmed/hour" value={fmt(cohort.p2ConfirmedProductsPerHour ?? asNumber(output.p2ConfirmedProductsPerHour), 1)} hint="Strict P1→P2 aligned count." />
        <MetricCard label="VIS inspected/hour" value={fmt(cohort.visInspectedProductsPerHour ?? asNumber(output.visInspectedProductsPerHour), 1)} hint="VIS/VIES count/time cohort after P2; order can shuffle but products are expected to pass VIS quickly." />
        <MetricCard label="Pre-manual-sort sellable/hour" value={fmt(cohort.preManualSortSellableProductsPerHour ?? asNumber(output.preManualSortSellableProductsPerHour), 1)} hint="P2/VIS-based estimate before manual sorting removes products." />
        <MetricCard label="Manual sort loss estimate" value={fmt(cohort.manualSortLossEstimate ?? asNumber(output.manualSortLossEstimate), 0)} hint={`${fmt(cohort.manualSortLossPct ?? asNumber(output.manualSortLossPct), 1)}% when P3 window is plausible`} tone={(cohort.manualSortLossEstimate || 0) > 0 ? 'warn' : 'neutral'} />
        <MetricCard label="Inferred P3 output/hour" value={fmt(p3Output, 1)} hint="Counted in the VIS-to-P3 cohort window after manual sorting." tone={p3Output == null ? 'warn' : 'neutral'} />
        <MetricCard label="Inferred packaged sellable/hour" value={fmt(packaged, 1)} hint="Count-based from P3Count / ProductsPerBox and available box weights." tone={packaged == null ? 'warn' : 'neutral'} />
        <MetricCard label="Legacy sellable/hour" value={fmt(cohort.sellableProductsPerHour, 1)} hint="Backward-compatible field; see split KPIs for operator decisions." />
      </div>
      {String(output.explanation || '').length ? <p className="hint" style={{ marginTop: 10 }}>{String(output.explanation)}</p> : null}
    </div>
  )
}

function BenchmarkPanel({ value }: { value: Record<string, unknown> }){
  const quality = asRecord(value.benchmarkQuality)
  const metrics = asRecord(value.metrics)
  const warnings = asStringArray(value.warnings)
  const rows = ['producedProductsPerHour','p2ConfirmedProductsPerHour','visInspectedProductsPerHour','preManualSortSellableProductsPerHour','inferredP3OutputPerHour','inferredPackagedSellableProductsPerHour','productsPerHour','sellableProductsPerHour','visDefectRatePct','p3RejectRatePct','averageBoxWeightG','underweightRiskPct'].filter((x, i, a) => a.indexOf(x) === i).map(k => ({ key: k, value: asRecord(metrics[k]) })).filter(x => Object.keys(x.value).length > 0)
  return (
    <div className="card">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div><div className="cardTitle">Benchmark comparison</div><div className="hint">Filtered baseline: mature, non-partial, sufficiently trusted cohorts.</div></div>
        <Pill tone={String(quality.grade || '').includes('insufficient') ? 'warn' : 'info'}>{String(quality.grade || 'unknown')}</Pill>
      </div>
      <div className="kpiGrid" style={{ marginTop: 12 }}>
        <MetricCard label="Usable cohorts" value={metricValue(value.historicalSampleCount,0)} hint={`${metricValue(value.filteredOutCount,0)} excluded by quality filter`} />
        <MetricCard label="Candidate cohorts" value={metricValue(value.totalCandidateCount,0)} hint={String(quality.explanation || 'Quality filter applied.')} />
        <MetricCard label="Best stable cohort" value={asRecord(value.bestStableCohort).bucketEndUtc ? fmtDate(String(asRecord(value.bestStableCohort).bucketEndUtc)) : '-'} hint="Best stable cohort, not best run median." />
        <MetricCard label="Signal stability" value={String(asRecord(value.signalStability).isStable ?? '-')} hint={String(asRecord(value.signalStability).classification || 'classified by multiple metrics')} tone={asRecord(value.signalStability).isStable === false ? 'warn' : 'neutral'} />
      </div>
      {rows.length ? <div className="tableWrap" style={{ marginTop: 10 }}>
        <table className="table dataTable">
          <thead><tr><th>Metric</th><th>Current</th><th>Median</th><th>P10</th><th>P90</th><th>Target</th></tr></thead>
          <tbody>{rows.map(r => <tr key={r.key}><td>{niceKey(r.key)}</td><td>{metricValue(r.value.current)}</td><td>{metricValue(r.value.median)}</td><td>{metricValue(r.value.p10)}</td><td>{metricValue(r.value.p90)}</td><td>{metricValue(r.value.target)}</td></tr>)}</tbody>
        </table>
      </div> : null}
      {warnings.length ? <StatusBanner tone="warn" title="Benchmark warnings" message={<ul style={{ margin:'0 0 0 18px' }}>{warnings.map((x, i) => <li key={`${x}-${i}`}>{x}</li>)}</ul>} /> : null}
    </div>
  )
}

function DataQualityPanel({ value, summary }: { value: Record<string, unknown>, summary?: CohortSummary | null }){
  const score = asNumber(value.score)
  const grade = String(value.grade || (score !== null ? (score >= 85 ? 'good' : score >= 65 ? 'watch' : score >= 45 ? 'weak' : 'blocked') : 'unknown'))
  const severe = asStringArray(value.severeFlags)
  const warnings = asStringArray(value.warnings)
  const stationScores = asRecord(value.stationScores)
  return (
    <section className="card">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div>
          <div className="cardTitle">Data quality & pilot readiness</div>
          <div className="hint">Explicit data-quality score for this cohort. Weak evidence blocks advice drafts; it should trigger evidence review, not aggressive tuning.</div>
        </div>
        <Pill tone={grade === 'good' ? 'good' : grade === 'watch' ? 'warn' : 'bad'}>{grade}</Pill>
      </div>
      <div className="kpiGrid" style={{ marginTop: 12 }}>
        <MetricCard label="Data quality score" value={score === null ? '-' : `${fmt(score,0)}%`} hint={String(value.interpretation || 'No interpretation available.')} tone={grade === 'good' ? 'good' : grade === 'watch' ? 'warn' : 'bad'} />
        <MetricCard label="Sequence coverage" value={`${metricValue(value.sequenceCoveragePct, 1, '%')}`} hint="P1 PieceSeqIndex coverage for strict P1→P2 alignment." />
        <MetricCard label="P2 coverage" value={`${metricValue(value.p2CoveragePct, 1, '%')}`} hint="Strict P1→P2 continuity." />
        <MetricCard label="VIS coverage" value={`${metricValue(value.visCoveragePct, 1, '%')}`} hint="VIS/VIES is a delayed time/count cohort after P2; no product loss is expected before VIS." />
        <MetricCard label="Packaging quality" value={`${metricValue(value.packagingQualityScore, 1, '%')}`} hint={String(value.packagingStatus || 'unknown')} tone={(asNumber(value.packagingQualityScore) || 0) >= 90 ? 'good' : 'warn'} />
        <MetricCard label="Stale incomplete" value={fmt(summary?.dataQuality?.staleIncompleteCohorts,0)} hint="Cohorts old enough for downstream data but still incomplete." tone={(summary?.dataQuality?.staleIncompleteCohorts || 0) > 0 ? 'warn' : 'good'} />
      </div>
      {Object.keys(stationScores).length ? <table className="table dataTable" style={{ marginTop: 10 }}><tbody>{Object.entries(stationScores).map(([k,v]) => <tr key={k}><td>{niceKey(k)}</td><td>{String(v)}</td></tr>)}</tbody></table> : null}
      {severe.length ? <StatusBanner tone="warn" title="Severe data-quality flags" message={severe.join(', ')} /> : null}
      {warnings.length ? <ul>{warnings.map((w, i) => <li key={`${w}-${i}`}>{w}</li>)}</ul> : <div className="hint" style={{ marginTop: 8 }}>No data-quality warnings stored for this cohort.</div>}
    </section>
  )
}

function PredictionPanel({ value }: { value: Record<string, unknown> }){
  const lowTrust = value.lowTrustPrediction === true
  return (
    <div className="card">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div><div className="cardTitle">Prediction readiness</div><div className="hint">Prediction is advisory and must be verified in later cohorts.</div></div>
        <Pill tone={lowTrust ? 'warn' : 'info'}>{lowTrust ? 'low trust' : 'ready'}</Pill>
      </div>
      <div className="kpiGrid" style={{ marginTop: 12 }}>
        <MetricCard label="Status" value={String(value.status || '-')} hint={String(value.maturity || 'maturity unknown')} />
        <MetricCard label="Trust" value={metricValue(value.trustRate,0,'%')} hint={trustDecisionLabel(asNumber(value.trustRate) ?? 0)} />
        <MetricCard label="P3 match" value={String(value.p3MatchingMode || '-')} hint={`Packaging: ${String(value.packagingStatus || '-')}`} />
        <MetricCard label="Downstream ready" value={fmtDate(String(value.expectedDownstreamReadyAtUtc || ''))} hint="Refresh mature cohorts after this point." />
      </div>
      <StatusBanner tone={lowTrust ? 'warn' : 'info'} title="Prediction note" message={String(value.message || 'No prediction message available.')} />
    </div>
  )
}

function ObjectSummaryPanel({ title, value, hint }: { title: string, value: Record<string, unknown>, hint?: string }){
  const rows = Object.entries(value || {}).filter(([, v]) => v !== null && v !== undefined && typeof v !== 'object').slice(0, 12)
  return <div className="cardSub"><div className="cardTitle">{title}</div>{hint ? <div className="hint">{hint}</div> : null}{rows.length ? <table className="table dataTable" style={{ marginTop: 8 }}><tbody>{rows.map(([k,v]) => <tr key={k}><td>{niceKey(k)}</td><td>{typeof v === 'number' ? fmt(v) : String(v)}</td></tr>)}</tbody></table> : <div className="hint">No structured fields available.</div>}</div>
}


type AdvisorTab = 'operator' | 'engineer' | 'audit'
type GovernanceSignoffsResponse = { releaseVersion?: string; items?: Record<string, unknown>[]; note?: string }

function isEmptyRecord(value: Record<string, unknown> | null | undefined){
  return !value || Object.keys(value).length === 0
}

function percentValue(value: unknown, digits = 0){
  const n = asNumber(value)
  if(n === null) return '-'
  const percent = Math.abs(n) <= 1 ? n * 100 : n
  return `${fmt(percent, digits)}%`
}

function nestedRecord(value: Record<string, unknown> | null | undefined, key: string){
  return asRecord(value?.[key])
}

function asRecordArray(value: unknown){
  return asArray(value).map(asRecord).filter(x => Object.keys(x).length > 0)
}

function toneFromGate(open: boolean | null | undefined): 'good' | 'warn' | 'bad' | 'info' | 'neutral'{
  if(open === true) return 'good'
  if(open === false) return 'bad'
  return 'info'
}

function SmartMetricGrid({ rows }: { rows: { label: string, value: React.ReactNode, hint?: React.ReactNode, tone?: 'good'|'warn'|'bad'|'info'|'neutral' }[] }){
  return <div className="kpiGrid" style={{ marginTop: 12 }}>{rows.map(row => <MetricCard key={String(row.label)} {...row} />)}</div>
}

function SimpleRecordTable({ value, maxRows = 12 }: { value: Record<string, unknown>, maxRows?: number }){
  const rows = Object.entries(value || {})
    .filter(([, v]) => v !== null && v !== undefined && typeof v !== 'object')
    .slice(0, maxRows)
  if(!rows.length) return <div className="hint">No simple fields available.</div>
  return (
    <table className="table dataTable" style={{ marginTop: 10 }}>
      <tbody>{rows.map(([k,v]) => <tr key={k}><td>{niceKey(k)}</td><td>{typeof v === 'number' ? fmt(v) : String(v)}</td></tr>)}</tbody>
    </table>
  )
}

function AdvisoryViewTabs({ active, onChange }: { active: AdvisorTab, onChange: (next: AdvisorTab) => void }){
  const tabs: { id: AdvisorTab, label: string, hint: string }[] = [
    { id: 'operator', label: 'Operator', hint: 'Decision, advice, and recent cohorts' },
    { id: 'engineer', label: 'Engineer', hint: 'Evidence, process, and predictions' },
    { id: 'audit', label: 'Audit', hint: 'Step 8/9/10 and raw JSON' },
  ]
  return (
    <nav className="aiAdvisorTabs" aria-label="AI Advisor views">
      {tabs.map(tab => (
        <button key={tab.id} type="button" className={`aiAdvisorTab ${active === tab.id ? 'aiAdvisorTab--active' : ''}`} aria-pressed={active === tab.id} onClick={() => onChange(tab.id)}>
          <strong>{tab.label}</strong>
          <span>{tab.hint}</span>
        </button>
      ))}
    </nav>
  )
}

function Step8WorkflowAuditPanel({ value, recommendationSummary }: { value: Record<string, unknown> | null, recommendationSummary: Record<string, unknown> | null }){
  if(isEmptyRecord(value)) return <section className="card"><div className="cardTitle">Step 8 - Workflow audit</div><div className="hint">Workflow audit summary is not loaded yet.</div></section>
  const latest = asRecordArray(value?.latest)
  const byTransition = asRecordArray(value?.byTransitionType)
  const policy = nestedRecord(value, 'policy')
  const machineControlRows = asNumber(value?.machineControlAllowedAuditRows) ?? 0
  return (
    <section className="card aiStepPanel">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div><div className="cardTitle">Step 8 - Recommendation workflow audit</div><div className="hint">Human review history, blocked attempts, and advisory-only workflow evidence.</div></div>
        <Pill tone={machineControlRows > 0 ? 'bad' : 'good'}>{machineControlRows > 0 ? 'machine-control flag found' : 'machine control blocked'}</Pill>
      </div>
      <SmartMetricGrid rows={[
        { label:'Audit rows', value: metricValue(value?.totalWorkflowAuditRows, 0), hint:'All stored workflow audit records.' },
        { label:'Transitions last 24h', value: metricValue(value?.transitionsLast24h, 0), hint:'Recent human workflow activity.' },
        { label:'External implementations', value: metricValue(value?.manualExternalImplementationRecords, 0), hint:'Manual/external records only.', tone: (asNumber(value?.manualExternalImplementationRecords) ?? 0) > 0 ? 'info' : 'neutral' },
        { label:'Blocked attempts', value: metricValue(value?.blockedWorkflowAttempts, 0), hint:'Policy blocked workflow actions.', tone: (asNumber(value?.blockedWorkflowAttempts) ?? 0) > 0 ? 'warn' : 'good' },
        { label:'Missing actor rows', value: metricValue(value?.missingActorAuditRows, 0), hint:'Should be zero for release evidence.', tone: (asNumber(value?.missingActorAuditRows) ?? 0) > 0 ? 'warn' : 'good' },
        { label:'Recommendations', value: metricValue(recommendationSummary?.totalRecommendations ?? recommendationSummary?.recommendations, 0), hint:'Recommendation summary from existing endpoint.' },
      ]} />
      {byTransition.length ? <div className="tableWrap" style={{ marginTop: 12 }}><table className="table dataTable"><thead><tr><th>Transition</th><th>Count</th></tr></thead><tbody>{byTransition.map((row, i) => <tr key={`${row.transitionType || i}`}><td>{String(row.transitionType || '-')}</td><td>{metricValue(row.count, 0)}</td></tr>)}</tbody></table></div> : null}
      {latest.length ? <div className="tableWrap" style={{ marginTop: 12 }}><table className="table dataTable"><thead><tr><th>When</th><th>Transition</th><th>Status</th><th>Actor</th><th>Policy</th><th>Machine control</th></tr></thead><tbody>{latest.slice(0, 8).map((row, i) => <tr key={`${row.id || i}`}><td>{fmtDate(String(row.transitionedAtUtc || ''))}</td><td>{String(row.transitionType || '-')}</td><td>{String(row.previousStatus || '-')} to {String(row.newStatus || '-')}</td><td>{String(row.actor || '-')}</td><td>{String(row.policyDecision || '-')}</td><td>{String(row.machineControlAllowed ?? false)}</td></tr>)}</tbody></table></div> : <div className="hint" style={{ marginTop: 10 }}>No workflow audit rows yet.</div>}
      {!isEmptyRecord(policy) ? <div className="cardSub"><div className="cardTitle">Workflow policy</div><SimpleRecordTable value={policy} maxRows={8} /></div> : null}
    </section>
  )
}

function Step9PilotPanel({ value }: { value: Record<string, unknown> | null }){
  if(isEmptyRecord(value)) return <section className="card"><div className="cardTitle">Step 9 - Pilot summary</div><div className="hint">Pilot summary is not loaded yet.</div></section>
  const metrics = nestedRecord(value, 'metrics')
  const rates = nestedRecord(value, 'rates')
  const calibration = nestedRecord(value, 'calibration')
  const calibrationReasons = asStringArray(calibration.calibrationReasons)
  const missingRoles = asStringArray(calibration.missingExpertRoles)
  const rejectionReasons = asRecordArray(value?.rejectionReasons)
  const postAction = asRecordArray(value?.postActionKpiChanges)
  const ready = calibration.readyForBroaderRollout === true
  return (
    <section className="card aiStepPanel">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div><div className="cardTitle">Step 9 - Controlled expert pilot</div><div className="hint">Compares AI suggestions with human decisions, feedback, and outcome KPIs.</div></div>
        <Pill tone={ready ? 'good' : 'warn'}>{ready ? 'pilot evidence ready' : 'calibration required'}</Pill>
      </div>
      <StatusBanner tone={ready ? 'success' : 'warn'} title={String(value?.status || 'Pilot status unavailable')} message={String(value?.safetyBoundary || 'Pilot does not add machine-control integration.')} />
      <SmartMetricGrid rows={[
        { label:'Pilot recommendations', value: metricValue(metrics.pilotRecommendations, 0), hint:'In configured pilot scope.' },
        { label:'Reviewed', value: metricValue(metrics.reviewedRecommendations, 0), hint:'Human-reviewed recommendations.' },
        { label:'Accepted', value: metricValue(metrics.acceptedRecommendations, 0), hint:'Accepted by workflow or feedback.' },
        { label:'Rejected', value: metricValue(metrics.rejectedRecommendations, 0), hint:'Rejected or false-positive tagged.', tone: (asNumber(metrics.rejectedRecommendations) ?? 0) > 0 ? 'warn' : 'neutral' },
        { label:'Outcome records', value: metricValue(metrics.outcomeRecords, 0), hint:'Post-action KPI evidence.' },
        { label:'Machine-control rows', value: metricValue(metrics.machineControlAuditRows, 0), hint:'Must remain zero.', tone: (asNumber(metrics.machineControlAuditRows) ?? 0) > 0 ? 'bad' : 'good' },
        { label:'Deviation precision', value: percentValue(rates.deviationPrecisionEstimate), hint:'Pilot threshold metric.' },
        { label:'Outcome success', value: percentValue(rates.outcomeSuccessRate), hint:'Measured follow-up result rate.' },
      ]} />
      {calibrationReasons.length ? <StatusBanner tone="warn" title="Calibration reasons" message={<ul style={{ margin:'0 0 0 18px' }}>{calibrationReasons.map((x, i) => <li key={`${x}-${i}`}>{x}</li>)}</ul>} /> : null}
      {missingRoles.length ? <StatusBanner tone="warn" title="Missing expert roles" message={missingRoles.join(', ')} /> : null}
      {rejectionReasons.length ? <div className="tableWrap" style={{ marginTop: 12 }}><table className="table dataTable"><thead><tr><th>Reason</th><th>Count</th></tr></thead><tbody>{rejectionReasons.slice(0,8).map((row, i) => <tr key={`${row.reason || i}`}><td>{String(row.reason || row.rejectedReason || '-')}</td><td>{metricValue(row.count, 0)}</td></tr>)}</tbody></table></div> : null}
      {postAction.length ? <div className="tableWrap" style={{ marginTop: 12 }}><table className="table dataTable"><thead><tr><th>KPI</th><th>Records</th><th>Successful</th><th>Avg delta</th><th>Latest</th></tr></thead><tbody>{postAction.slice(0,8).map((row, i) => <tr key={`${row.metricCode || i}`}><td>{String(row.metricCode || '-')}</td><td>{metricValue(row.outcomeRecords, 0)}</td><td>{metricValue(row.successfulRecords, 0)}</td><td>{metricValue(row.averageDelta, 2)}</td><td>{fmtDate(String(row.latestMeasuredAtUtc || ''))}</td></tr>)}</tbody></table></div> : null}
    </section>
  )
}

function Step10GovernancePanel({ value }: { value: Record<string, unknown> | null }){
  if(isEmptyRecord(value)) return <section className="card"><div className="cardTitle">Step 10 - Governance gate</div><div className="hint">Production governance summary is not loaded yet.</div></section>
  const ready = value?.readyForProductionEnablement === true
  const signoffGate = nestedRecord(value, 'signoffGate')
  const buildGate = nestedRecord(value, 'buildGate')
  const monitoring = nestedRecord(value, 'monitoring')
  const releaseArtifacts = nestedRecord(value, 'releaseArtifacts')
  const blockingReasons = asStringArray(value?.blockingReasons)
  const monitoringAlerts = asStringArray(monitoring.monitoringAlerts)
  const latestIssues = asRecordArray(value?.latestDataQualityIssues)
  return (
    <section className="card aiStepPanel">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div><div className="cardTitle">Step 10 - Production release governance</div><div className="hint">Release gate, signoffs, build evidence, monitoring, and blocking reasons.</div></div>
        <Pill tone={toneFromGate(ready)}>{ready ? 'gate passed' : 'gate blocked'}</Pill>
      </div>
      <StatusBanner tone={ready ? 'success' : 'warn'} title={String(value?.status || 'Governance status unavailable')} message={String(value?.safetyBoundary || value?.enablementRule || 'Governance reports readiness only.')} />
      <SmartMetricGrid rows={[
        { label:'Advisor enabled', value: value?.advisorEnabled === true ? 'Yes' : 'No', hint:'Config/runtime policy.', tone: value?.advisorEnabled === true ? 'warn' : 'good' },
        { label:'Release version', value: String(signoffGate.releaseVersion || '-'), hint:'Governance release scope.' },
        { label:'Frontend build', value: String(buildGate.frontendBuildVerified ?? '-'), hint:String(buildGate.note || 'Build gate evidence.'), tone: buildGate.frontendBuildVerified === true ? 'good' : 'warn' },
        { label:'Backend build', value: String(buildGate.backendBuildVerified ?? '-'), hint:'Backend build verification flag.', tone: buildGate.backendBuildVerified === true ? 'good' : 'warn' },
        { label:'Open data issues', value: metricValue(monitoring.openDataQualityIssues, 0), hint:'Governance monitoring threshold.', tone: (asNumber(monitoring.openDataQualityIssues) ?? 0) > 0 ? 'warn' : 'good' },
        { label:'Machine-control audit rows', value: metricValue(monitoring.machineControlAuditRows, 0), hint:'Expected zero.', tone: (asNumber(monitoring.machineControlAuditRows) ?? 0) > 0 ? 'bad' : 'good' },
      ]} />
      {blockingReasons.length ? <StatusBanner tone="warn" title="Production enablement is blocked" message={<ul style={{ margin:'0 0 0 18px' }}>{blockingReasons.map((x, i) => <li key={`${x}-${i}`}>{x}</li>)}</ul>} /> : null}
      {monitoringAlerts.length ? <StatusBanner tone="warn" title="Monitoring alerts" message={<ul style={{ margin:'0 0 0 18px' }}>{monitoringAlerts.map((x, i) => <li key={`${x}-${i}`}>{x}</li>)}</ul>} /> : null}
      {!isEmptyRecord(releaseArtifacts) ? <div className="cardSub"><div className="cardTitle">Release artifacts</div><SimpleRecordTable value={releaseArtifacts} maxRows={10} /></div> : null}
      {latestIssues.length ? <div className="tableWrap" style={{ marginTop: 12 }}><table className="table dataTable"><thead><tr><th>Observed</th><th>Issue</th><th>Severity</th><th>Status</th><th>Source</th></tr></thead><tbody>{latestIssues.slice(0,8).map((row, i) => <tr key={`${row.id || i}`}><td>{fmtDate(String(row.observedAtUtc || ''))}</td><td>{String(row.issueTitle || row.issueCode || '-')}</td><td>{String(row.severity || '-')}</td><td>{String(row.status || '-')}</td><td>{String(row.dataSource || '-')}</td></tr>)}</tbody></table></div> : null}
    </section>
  )
}

function GovernanceSignoffsPanel({ value }: { value: GovernanceSignoffsResponse | null }){
  if(!value) return <section className="card"><div className="cardTitle">Governance signoffs</div><div className="hint">Signoff records are not loaded yet.</div></section>
  const rows = (value.items || []).map(asRecord)
  return (
    <section className="card aiStepPanel">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div><div className="cardTitle">Governance signoffs</div><div className="hint">Database signoffs for the current release version.</div></div>
        <Pill tone="info">{value.releaseVersion || 'current'}</Pill>
      </div>
      {value.note ? <StatusBanner tone="info" title="Signoff evidence rule" message={value.note} /> : null}
      {rows.length ? <div className="tableWrap" style={{ marginTop: 12 }}><table className="table dataTable"><thead><tr><th>Role</th><th>Approved</th><th>Approved by</th><th>Approved at</th><th>Evidence</th></tr></thead><tbody>{rows.map((row, i) => <tr key={`${row.role || i}`}><td>{String(row.role || row.Role || '-')}</td><td>{String(row.approved ?? row.Approved ?? '-')}</td><td>{String(row.approvedBy || row.ApprovedBy || '-')}</td><td>{fmtDate(String(row.approvedAtUtc || row.ApprovedAtUtc || ''))}</td><td>{String(row.evidenceUri || row.EvidenceUri || '-')}</td></tr>)}</tbody></table></div> : <div className="hint" style={{ marginTop: 10 }}>No database signoffs recorded for this release version.</div>}
    </section>
  )
}

function RawAuditPanel({ items }: { items: { title: string, value: unknown, hint?: string }[] }){
  const visible = items.filter(item => {
    if(item.value === null || item.value === undefined) return false
    if(typeof item.value === 'string') return item.value.trim().length > 0
    if(Array.isArray(item.value)) return item.value.length > 0
    if(typeof item.value === 'object') return Object.keys(item.value as Record<string, unknown>).length > 0
    return true
  })
  return (
    <section className="card aiAuditJsonCard">
      <div className="row" style={{ justifyContent:'space-between' }}>
        <div><div className="cardTitle">Raw audit evidence</div><div className="hint">Technical JSON is intentionally isolated here so operator and engineer views stay readable.</div></div>
        <Pill tone="info">audit view only</Pill>
      </div>
      {visible.length ? visible.map(item => (
        <details className="aiAuditDetails" key={item.title}>
          <summary>{item.title}</summary>
          {item.hint ? <div className="hint" style={{ margin:'8px 0' }}>{item.hint}</div> : null}
          <JsonBlock value={item.value} />
        </details>
      )) : <div className="hint" style={{ marginTop: 10 }}>No raw JSON evidence is loaded yet.</div>}
    </section>
  )
}

export default function AIAdvisorPage({ token, role }: Props){
  const [cohort, setCohort] = useState<Cohort | null>(null)
  const [summary, setSummary] = useState<CohortSummary | null>(null)
  const [review, setReview] = useState<FineTuneReview | null>(null)
  const [advice, setAdvice] = useState<FineTuneRecommendation | null>(null)
  const [busy, setBusy] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [history, setHistory] = useState<Cohort[]>([])
  const [advisorReadiness, setAdvisorReadiness] = useState<AIReadiness | null>(null)
  const [activeTab, setActiveTab] = useState<AdvisorTab>('operator')
  const [recommendationSummary, setRecommendationSummary] = useState<Record<string, unknown> | null>(null)
  const [workflowAuditSummary, setWorkflowAuditSummary] = useState<Record<string, unknown> | null>(null)
  const [pilotSummary, setPilotSummary] = useState<Record<string, unknown> | null>(null)
  const [governanceSummary, setGovernanceSummary] = useState<Record<string, unknown> | null>(null)
  const [governanceSignoffs, setGovernanceSignoffs] = useState<GovernanceSignoffsResponse | null>(null)
  const [stepPanelError, setStepPanelError] = useState<string | null>(null)
  const [learningCohort, setLearningCohort] = useState<LearningCohort | null>(null)
  const [learningCandidates, setLearningCandidates] = useState<NumericRecommendationCandidate[]>([])
  const [baseline, setBaseline] = useState<BaselineResponse | null>(null)
  const [simulation, setSimulation] = useState<RecommendationSimulation | null>(null)
  const [verification, setVerification] = useState<RecommendationVerification | null>(null)
  const [llamaReasoning, setLlamaReasoning] = useState<LlamaReasoningOutput | null>(null)
  const [llamaTrace, setLlamaTrace] = useState<LlamaReasoningTrace | null>(null)

  const isAdmin = role === 'Admin'
  const parsedAlerts = useMemo(() => parseJsonResult<CohortAlert[]>(cohort?.alertJson, [], 'alerts'), [cohort])
  const parsedRowBalance = useMemo(() => parseJsonResult<Record<string, unknown>>(cohort?.rowBalanceJson, {}, 'row/lane balance'), [cohort])
  const parsedPackagingMatch = useMemo(() => parseJsonResult<Record<string, unknown>>(cohort?.packagingMatchJson, {}, 'packaging match'), [cohort])
  const parsedBenchmark = useMemo(() => parseJsonResult<Record<string, unknown>>(cohort?.benchmarkComparisonJson, {}, 'benchmark comparison'), [cohort])
  const parsedPrediction = useMemo(() => parseJsonResult<Record<string, unknown>>(cohort?.predictionJson, {}, 'prediction'), [cohort])
  const parsedDecisionPriority = useMemo(() => parseJsonResult<Record<string, unknown>>(cohort?.decisionPriorityJson, {}, 'decision priority'), [cohort])
  const parsedEvidence = useMemo(() => parseJsonResult<Record<string, unknown>>(cohort?.evidenceJson, {}, 'evidence'), [cohort])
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
  const decisionPriority = parsedDecisionPriority.value
  const evidence = parsedEvidence.value
  const dataQuality = asRecord(evidence.dataQuality)
  const processContext = asRecord(evidence.processContext)
  const expectedAfter = parsedExpectedAfter.value
  const currentSnapshot = parsedCurrentSnapshot.value
  const suggestion = parsedSuggestion.value
  const delta = parsedDelta.value
  const limitations = Array.isArray(parsedLimitations.value) ? parsedLimitations.value : []
  const jsonParseErrors = [parsedAlerts.error, parsedRowBalance.error, parsedPackagingMatch.error, parsedBenchmark.error, parsedPrediction.error, parsedDecisionPriority.error, parsedEvidence.error, parsedExpectedAfter.error, parsedCurrentSnapshot.error, parsedSuggestion.error, parsedDelta.error, parsedLimitations.error].filter(Boolean) as string[]

  async function loadHistory(){
    try{ setHistory(await api<Cohort[]>('/ai-advisor/cohorts/history?maxResults=8', token)) }
    catch{ /* non-blocking */ }
  }

  async function loadSummary(){
    try{
      const s = await api<CohortSummary>('/ai-advisor/cohorts/summary', token)
      setSummary(s)
      if(!cohort && s.latest) setCohort(s.latest)
    }catch{ /* non-blocking */ }
  }

  async function loadAdvisorReadiness(){
    try{ setAdvisorReadiness(await api<AIReadiness>('/ai-advisor/readiness', token)) }
    catch{ /* non-blocking: layout still works with cohort summary */ }
  }

  async function loadLearningLatest(){
    try{
      const latest = await api<LearningResponse>('/ai-advisor/learning/latest', token)
      if(latest.cohort) setLearningCohort(latest.cohort)
      if(latest.candidates) setLearningCandidates(latest.candidates)
      if(latest.simulations?.[0]) setSimulation(latest.simulations[0])
    }catch{ /* non-blocking: historical-learning tables may not be populated yet */ }
    await loadLatestLlamaReasoning()
  }

  async function loadLatestLlamaReasoning(){
    try{
      const latest = await api<LlamaLatestResponse>('/ai-advisor/learning/reasoning/latest', token)
      if(latest.trace){
        setLlamaTrace(latest.trace)
        if(latest.trace.parsedReasoning){
          setLlamaReasoning(latest.trace.parsedReasoning)
        } else if(latest.trace.parsedResponseJson){
          const parsed = parseJsonResult<LlamaReasoningOutput>(latest.trace.parsedResponseJson, {}, 'llama reasoning')
          setLlamaReasoning(parsed.value)
        }
      }
    }catch{ /* non-blocking: Llama reasoning may be disabled or empty */ }
  }


  async function loadStepPanels(){
    const results = await Promise.allSettled([
      api<Record<string, unknown>>('/ai-advisor/recommendations/summary', token),
      api<Record<string, unknown>>('/ai-advisor/workflow/audit-summary', token),
      api<Record<string, unknown>>('/ai-advisor/pilot/summary', token),
      api<Record<string, unknown>>('/ai-advisor/governance/summary', token),
      api<GovernanceSignoffsResponse>('/ai-advisor/governance/signoffs', token),
    ])
    if(results[0].status === 'fulfilled') setRecommendationSummary(results[0].value)
    if(results[1].status === 'fulfilled') setWorkflowAuditSummary(results[1].value)
    if(results[2].status === 'fulfilled') setPilotSummary(results[2].value)
    if(results[3].status === 'fulfilled') setGovernanceSummary(results[3].value)
    if(results[4].status === 'fulfilled') setGovernanceSignoffs(results[4].value)
    const failed = results.filter(x => x.status === 'rejected') as PromiseRejectedResult[]
    setStepPanelError(failed.length ? failed.map(x => x.reason instanceof Error ? x.reason.message : String(x.reason)).join('; ') : null)
  }

  async function refreshDashboard(){
    await Promise.all([loadHistory(), loadSummary(), loadAdvisorReadiness(), loadLearningLatest(), loadStepPanels()])
  }

  useEffect(() => { void refreshDashboard() }, [token])

  async function reviewLast20(){
    setBusy('cohort'); setError(null); setNotice(null); setAdvice(null); setReview(null)
    try{
      const result = await api<CohortResponse>('/ai-advisor/cohorts/latest-20m', token, { method:'POST', body: JSON.stringify({ force: true }) })
      if(result.cohort){
        setCohort(result.cohort)
        setNotice(result.status === 'created' ? 'Legacy cohort created for latest 10-minute configuration.' : 'Legacy cohort updated for latest 10-minute configuration.')
      }else{
        setNotice(result.message || result.status || 'No cohort created.')
      }
      await refreshDashboard()
    }catch(e){ setError(e instanceof Error ? e.message : 'Failed to review latest 10-minute cohort') }
    finally{ setBusy(null) }
  }

  async function analyzeLatest10LearningCohort(){
    setBusy('learning-analyze'); setError(null); setNotice(null); setSimulation(null); setVerification(null); setLlamaReasoning(null); setLlamaTrace(null)
    try{
      const result = await api<LearningResponse>('/ai-advisor/learning/cohorts/latest-10m', token, { method:'POST', body: JSON.stringify({ force: true }) })
      if(result.cohort) setLearningCohort(result.cohort)
      if(result.candidates) setLearningCandidates(result.candidates)
      setNotice(result.status === 'created' ? 'Latest 10-minute P1-anchored cohort analyzed.' : (result.message || 'Latest 10-minute learning cohort updated.'))
      await refreshDashboard()
    }catch(e){ setError(e instanceof Error ? e.message : 'Failed to analyze latest 10-minute learning cohort') }
    finally{ setBusy(null) }
  }

  async function updateCompletedLearningCohorts(){
    setBusy('learning-update'); setError(null); setNotice(null)
    try{
      const result = await api<LearningResponse>('/ai-advisor/learning/cohorts/update-completed', token, { method:'POST', body: JSON.stringify({ force: false, maxCohorts: 24 }) })
      setNotice(result.message || `Completed 10-minute learning cohorts updated: ${result.status || 'ok'}.`)
      await refreshDashboard()
    }catch(e){ setError(e instanceof Error ? e.message : 'Failed to update completed learning cohorts') }
    finally{ setBusy(null) }
  }

  async function compareBestHistoricalBaseline(){
    setBusy('learning-baseline'); setError(null); setNotice(null)
    try{
      const result = await api<BaselineResponse>('/ai-advisor/learning/baseline/compare', token, { method:'POST', body: JSON.stringify({ cohortId: learningCohort?.cohortId, maxResults: 200 }) })
      setBaseline(result)
      setNotice(`Historical baseline compared: ${result.matureApprovedSampleSize ?? 0} approved comparable cohort(s).`)
    }catch(e){ setError(e instanceof Error ? e.message : 'Failed to compare with best historical baseline') }
    finally{ setBusy(null) }
  }


  async function generateLlamaReasoning(candidateId?: string){
    const result = await api<LlamaReasoningResponse>('/ai-advisor/learning/reasoning/generate', token, { method:'POST', body: JSON.stringify({ cohortId: learningCohort?.cohortId, recommendationCandidateId: candidateId }) })
    if(result.reasoning) setLlamaReasoning(result.reasoning)
    if(result.traceId) setLlamaTrace({ id: result.traceId, validationStatus: result.status, fallbackUsed: result.status?.includes('fallback') })
    return result
  }

  async function generateNumericRecommendation(){
    setBusy('learning-recommend'); setError(null); setNotice(null); setSimulation(null); setVerification(null)
    try{
      const result = await api<NumericRecommendationResponse>('/ai-advisor/learning/recommendations/generate', token, { method:'POST', body: JSON.stringify({ cohortId: learningCohort?.cohortId, force: true }) })
      const candidates = result.candidates || []
      setLearningCandidates(candidates)
      const reasoning = await generateLlamaReasoning(candidates[0]?.id)
      setNotice(result.status === 'recommendation_created' ? `Numeric recommendation candidate created; reasoning status: ${reasoning.status || 'recorded'}.` : `No numeric recommendation was allowed; reasoning status: ${reasoning.status || 'recorded'}.`)
    }catch(e){ setError(e instanceof Error ? e.message : 'Failed to generate numeric recommendation') }
    finally{ setBusy(null) }
  }

  async function simulateTopRecommendation(){
    const id = learningCandidates[0]?.id
    if(!id){ setNotice('No recommendation candidate is available to simulate.'); return }
    setBusy('learning-simulate'); setError(null); setNotice(null)
    try{
      const result = await api<SimulationResponse>(`/ai-advisor/learning/recommendations/${id}/simulate`, token, { method:'POST' })
      if(result.simulation) setSimulation(result.simulation)
      setNotice('What-if simulation generated. No setting was applied.')
    }catch(e){ setError(e instanceof Error ? e.message : 'Failed to simulate recommendation') }
    finally{ setBusy(null) }
  }

  async function verifyTopRecommendation(){
    const id = learningCandidates[0]?.id
    if(!id){ setNotice('No recommendation candidate is available to verify.'); return }
    setBusy('learning-verify'); setError(null); setNotice(null)
    try{
      const result = await api<VerificationResponse>('/ai-advisor/learning/recommendations/verify', token, { method:'POST', body: JSON.stringify({ recommendationCandidateId: id, humanApproved: false, comment: 'UI verification check; no automatic production change.' }) })
      if(result.verification) setVerification(result.verification)
      setNotice(`Verification status: ${result.status || result.verification?.verificationStatus || 'recorded'}.`)
    }catch(e){ setError(e instanceof Error ? e.message : 'Failed to verify recommendation') }
    finally{ setBusy(null) }
  }

  async function refreshMature(){
    setBusy('refresh'); setError(null); setNotice(null)
    try{
      const result = await api<RefreshResponse>('/ai-advisor/cohorts/refresh-mature', token, { method:'POST', body: JSON.stringify({ maxWindows: 12, includeNotReady: false }) })
      setNotice(`Mature cohort refresh complete: ${result.refreshedCount ?? 0} window(s) recalculated.`)
      await refreshDashboard()
      if(summary?.latest?.id){
        const refreshed = await api<Cohort[]>('/ai-advisor/cohorts/history?maxResults=1', token)
        if(refreshed[0]) setCohort(refreshed[0])
      }
    }catch(e){ setError(e instanceof Error ? e.message : 'Failed to refresh mature cohorts') }
    finally{ setBusy(null) }
  }

  async function reviewFineTune(){
    setBusy('review'); setError(null); setNotice(null); setAdvice(null)
    try{
      const payload = cohort?.id ? { cohortFlowWindowId: cohort.id, runId: cohort.runId } : (cohort?.runId ? { runId: cohort.runId } : {})
      const result = await api<FineTuneReview>('/ai-advisor/fine-tune/review', token, { method:'POST', body: JSON.stringify(payload) })
      setReview(result)
      if(result.cohort) setCohort(result.cohort)
      setNotice(result.status === 'review_ready' ? 'Advice readiness loaded for the selected cohort evidence. No hidden refresh was performed.' : (result.reason || result.status || 'Advice readiness check complete.'))
      await refreshDashboard()
    }catch(e){ setError(e instanceof Error ? e.message : 'Failed to check advice readiness') }
    finally{ setBusy(null) }
  }

  async function createFineTuneAdvice(){
    setBusy('advice'); setError(null); setNotice(null)
    try{
      const payload = cohort?.id ? { cohortFlowWindowId: cohort.id, runId: cohort.runId } : (cohort?.runId ? { runId: cohort.runId } : {})
      const result = await api<FineTuneResponse>('/ai-advisor/fine-tune/advice', token, { method:'POST', body: JSON.stringify(payload) })
      if(result.recommendation){
        setAdvice(result.recommendation)
        setNotice(result.status === 'advice_created' ? 'Advice draft created.' : 'No advice created; reason is shown below.')
      }else{
        setNotice(result.reason || result.status || 'No advice created.')
      }
      await refreshDashboard()
    }catch(e){ setError(e instanceof Error ? e.message : 'Failed to request advice draft') }
    finally{ setBusy(null) }
  }

  const readiness = review?.cohort || summary?.latestFineTuneReady || summary?.latestReviewReady || summary?.latestMature || cohort
  const trust = cohort?.trustRate ?? 0
  const currentMaturityState = cohort?.id === review?.cohort?.id ? review?.maturityState : summary?.latest?.id === cohort?.id ? summary?.latestMaturityState : null
  const maturity = maturityTier(cohort, currentMaturityState)
  const topCandidate = learningCandidates[0] || null
  const learningBlocked = topCandidate?.blockedReason || learningCohort?.recommendationBlockedReason || llamaReasoning?.reasonsForBlockingAction?.[0]
  const operatorReasoning = llamaReasoning?.operatorSummary || topCandidate?.operatorSummary || learningCohort?.dominantProblemSummary
  const expectedImpact = llamaReasoning?.expectedImpact
  const successProbability = llamaReasoning?.successProbability ?? topCandidate?.successProbability ?? null
  const reasoningConfidence = llamaReasoning?.confidence ?? topCandidate?.confidence ?? 0
  const learningEvidence = parseJsonResult<Record<string, unknown>>(learningCohort?.evidenceJson, {}, 'learning evidence').value
  const learningDecision = parseJsonResult<Record<string, unknown>>(learningCohort?.decisionPriorityJson, {}, 'learning decision priority').value

  return (
    <main className="page aiAdvisorPage">
      <SectionHeader
        title="AI Advisor"
        subtitle="Read-only production advice. No machine control. Human approval required. Use the process map and main decision card first; open technical panels only when evidence review is needed."
        actions={
          <div className="row" style={{ justifyContent:'flex-end' }}>
            <Button busy={busy==='learning-analyze'} busyText="Analyzing..." onClick={analyzeLatest10LearningCohort}>Analyze latest 10-minute cohort</Button>
            <Button tone="primary" busy={busy==='learning-recommend'} busyText="Solving..." onClick={generateNumericRecommendation}>Generate numeric recommendation</Button>
          </div>
        }
      />

      <div className="pageStatusStack">
        {error ? <StatusBanner tone="error" title="AI Advisor request failed" message={error} /> : null}
        {notice ? <StatusBanner tone="success" title={notice} /> : null}
        {jsonParseErrors.length ? <StatusBanner tone="warn" title="Audit data parse warning" message={`Some stored AI JSON fields could not be parsed: ${jsonParseErrors.join('; ')}`} /> : null}
        {!isAdmin ? <StatusBanner tone="info" title="Operator view" message="Advice drafts remain advisory and require human approval. No automatic production action is possible." /> : null}
        {cohort ? <StatusBanner tone="warn" title="Accepted downstream cohort model" message={downstreamIdentityWarning(evidence)} /> : null}
        <StatusBanner
          tone="info"
          title="Mature-flow refresh"
          message="Refresh recalculates AI analysis records for partial 40/60/80+ minute cohorts when P3 or packaging data has arrived. It does not change production settings."
          actions={<Button tone="ghost" busy={busy==='refresh'} busyText="Updating..." onClick={refreshMature}>Update completed windows</Button>}
        />
      </div>

      <ReadinessRibbon value={advisorReadiness} cohort={cohort} summary={summary} />

      <section className="card aiLearningCockpit" data-testid="ai-learning-cockpit">
        <SectionHeader
          title="Llama-powered learning cockpit"
          subtitle="Deterministic 10-minute product-flow cohorts feed Llama reasoning. Counts, OEE, loss, baselines, sensitivity, simulation, and safety gates remain backend-calculated. Advisory-only; no automatic setting changes."
          actions={
            <div className="row" style={{ justifyContent:'flex-end' }}>
              <Button busy={busy==='learning-update'} busyText="Updating..." onClick={updateCompletedLearningCohorts}>Update completed cohorts</Button>
              <Button busy={busy==='learning-baseline'} busyText="Comparing..." onClick={compareBestHistoricalBaseline}>Compare with best historical baseline</Button>
              <Button busy={busy==='learning-simulate'} busyText="Simulating..." onClick={simulateTopRecommendation}>Simulate recommendation</Button>
              <Button busy={busy==='learning-verify'} busyText="Checking..." onClick={verifyTopRecommendation}>Verify last recommendation</Button>
            </div>
          }
        />
        {learningBlocked ? <StatusBanner tone="warn" title="Safety or evidence gate blocks action" message={String(learningBlocked).toLowerCase().includes('packaging target/giveaway') ? 'Numeric action is blocked by the current safety/evidence gate. Review only observed stage data; if P3 or packaging has not arrived yet, it is pending and must not be treated as loss.' : learningBlocked} /> : <StatusBanner tone="info" title="Advisory-only numeric AI" message="Recommendations are proposed for human review only. The Advisor does not write to PLC, SCADA, HMI, recipes, line speed, temperatures, proofing, oven, cooler/freezer, or packaging settings." />}
        <div className="kpiGrid" style={{ marginTop: 12 }}>
          <div className="cardSub">
            <div className="cardTitle">Current dominant issue</div>
            <div className="bigNumber">{llamaReasoning?.dominantIssue || learningCohort?.dominantProblemCode || 'No analyzed cohort'}</div>
            <div className="hint">{operatorReasoning || 'Analyze the latest 10-minute cohort to load the dominant loss driver.'}</div>
          </div>
          <div className="cardSub">
            <div className="cardTitle">Recommended numeric adjustment</div>
            <div className="bigNumber">{topCandidate?.proposedAdjustment !== undefined && topCandidate?.proposedAdjustment !== null ? `${fmt(topCandidate.proposedAdjustment, 2)} ${topCandidate.unit || ''}` : 'No numeric change'}</div>
            <div className="hint">{llamaReasoning?.recommendedAction || topCandidate?.recommendationType || topCandidate?.blockedReason || 'Numeric recommendations require enough comparable historical evidence.'}</div>
          </div>
          <div className="cardSub">
            <div className="cardTitle">Expected improvement</div>
            <div className="bigNumber">{expectedImpact?.oeePoints !== undefined && expectedImpact?.oeePoints !== null ? `${fmt(expectedImpact.oeePoints, 2)} OEE pts` : simulation?.expectedOeeChangeMin !== undefined && simulation?.expectedOeeChangeMax !== undefined ? `${fmt(simulation.expectedOeeChangeMin, 2)}–${fmt(simulation.expectedOeeChangeMax, 2)} OEE pts` : `${fmt(topCandidate?.expectedOeeImprovement, 2)} OEE pts`}</div>
            <div className="hint">Manual sort: {fmt(expectedImpact?.manualSortLossPct ?? topCandidate?.expectedManualSortLossReduction, 2)}%, VIS defects: {fmt(expectedImpact?.visDefectRatePct ?? topCandidate?.expectedVISDefectReduction, 2)}%, giveaway: {fmt(expectedImpact?.giveawayKg ?? topCandidate?.expectedPackagingGiveawayReductionKg, 3)} kg.</div>
          </div>
          <div className="cardSub">
            <div className="cardTitle">Historical evidence</div>
            <div className="bigNumber">{topCandidate?.historicalSampleSize ?? baseline?.matureApprovedSampleSize ?? 0}</div>
            <div className="hint">Comparable approved cohorts. Confidence: {fmt(reasoningConfidence * 100, 0)}%. Success probability: {fmt((successProbability ?? 0) * 100, 0)}%.</div>
          </div>
          <div className="cardSub">
            <div className="cardTitle">Reasoning layer</div>
            <div className="bigNumber">{llamaTrace?.validationStatus || 'Deterministic only'}</div>
            <div className="hint">{llamaTrace?.fallbackUsed ? 'Llama output was unavailable, rejected, or blocked by evidence governance; deterministic reasoning was used.' : 'Schema-validated reasoning trace over deterministic evidence.'}</div>
          </div>
          <div className="cardSub">
            <div className="cardTitle">Evidence governance</div>
            <div className="bigNumber">{llamaTrace?.primaryEvidenceEligible === false ? 'Review required' : llamaTrace?.evidenceQualityScore !== undefined && llamaTrace?.evidenceQualityScore !== null ? `${fmt(llamaTrace.evidenceQualityScore, 0)}%` : 'Not assessed'}</div>
            <div className="hint">Poisoning risk: {fmt(llamaTrace?.poisoningRiskScore, 0)}%. LLM-derived evidence: {llamaTrace?.llmDerivedEvidenceCount ?? 0}. Review evidence: {llamaTrace?.reviewEvidenceCount ?? 0}{llamaTrace?.reviewEvidenceIncluded ? ' included with confidence downgrade.' : '.'}</div>
          </div>
          <div className="cardSub">
            <div className="cardTitle">Underweight risk</div>
            <div className="bigNumber">{learningCohort?.underweightBoxCount ?? 0}</div>
            <div className="hint">Underweight boxes are full-box loss/legal risk and block giveaway optimization.</div>
          </div>
          <div className="cardSub">
            <div className="cardTitle">Verification status</div>
            <div className="bigNumber">{verification?.verificationStatus || 'Not verified'}</div>
            <div className="hint">{llamaReasoning?.verificationPlan || `Verify over next ${topCandidate?.verificationWindowCohorts ?? 3} completed 10-minute cohorts after human-approved external action.`}</div>
          </div>
        </div>
        <div className="kpiGrid" style={{ marginTop: 12 }}>
          <div className="cardSub"><div className="cardTitle">P1/P2 row-lane uniformity</div><div className="hint">Growth Δ L/W/H/V: {fmt(learningCohort?.p1ToP2GrowthLength)} / {fmt(learningCohort?.p1ToP2GrowthWidth)} / {fmt(learningCohort?.p1ToP2GrowthHeight)} / {fmt(learningCohort?.p1ToP2GrowthVolume)}. Matched: {fmt(learningCohort?.p1ToP2MatchedCount, 0)} of {fmt(learningCohort?.p1Count, 0)}.</div></div>
          <div className="cardSub"><div className="cardTitle">Manual sort loss trend</div><div className="hint">VIS: {fmt(learningCohort?.visCount, 0)}, P3: {fmt(learningCohort?.p3Count, 0)}, loss: {fmt(learningCohort?.manualSortLossCount, 0)} ({fmt(learningCohort?.manualSortLossPct, 2)}%).</div></div>
          <div className="cardSub"><div className="cardTitle">Box weight distribution</div><div className="hint">Expected full boxes: {fmt(learningCohort?.expectedFullBoxCount, 0)}, loose products: {fmt(learningCohort?.remainingLooseProducts, 0)}, average/min/max/std box: {fmt(learningCohort?.averageBoxWeightG, 1)}g / {fmt(learningCohort?.minimumBoxWeightG, 1)}g / {fmt(learningCohort?.maximumBoxWeightG, 1)}g / {fmt(learningCohort?.boxWeightStdDevG, 1)}g.</div></div>
          <div className="cardSub"><div className="cardTitle">OEE/loss trend</div><div className="hint">OEE: {fmt(learningCohort?.oeeTotal, 2)}. Productivity loss: {fmt(learningCohort?.productivityLossPct, 2)}%. Known packaging loss: {fmt(learningCohort?.knownPackagingLossValue, 2)}.</div></div>
          <div className="cardSub"><div className="cardTitle">Process factor correlation</div><div className="hint">Baseline sample: {baseline?.matureApprovedSampleSize ?? '-'}. Process telemetry is used as stage-specific context only when real values exist and align with downstream changes.</div></div>
        </div>
        <details className="cardSub" style={{ marginTop: 12 }}>
          <summary>Advanced audit JSON</summary>
          <JsonBlock value={{ learningCohort, topCandidate, simulation, verification, baseline, llamaReasoning, llamaTrace, learningEvidence, learningDecision }} />
        </details>
      </section>

      <section className="card">
        <SectionHeader
          title="Cohort maturity dashboard"
          subtitle="Latest partial and mature windows are shown separately so advice can prefer mature evidence instead of the newest incomplete signal."
          actions={<Button tone="ghost" busy={busy==='review'} busyText="Checking..." onClick={reviewFineTune}>Check advice readiness</Button>}
        />
        <div className="kpiGrid" style={{ marginTop: 12 }}>
          <MetricCard label="Total cohorts" value={fmt(summary?.total, 0)} hint={`Mature ${fmt(summary?.matured,0)} · Partial ${fmt(summary?.partial,0)}`} />
          <MetricCard label="Low trust" value={fmt(summary?.lowTrust, 0)} hint="Trust below 40%." tone={(summary?.lowTrust || 0) > 0 ? 'warn' : 'good'} />
          <MetricCard label="Unstable signal" value={fmt(summary?.unstableSignal, 0)} hint="Avoid aggressive changes on unstable cohorts." tone={(summary?.unstableSignal || 0) > 0 ? 'warn' : 'good'} />
          <MetricCard label={summary?.fineTunePolicy?.adviceAllowedByDefault ? "Advice ready" : "Review-ready only"} value={summary?.fineTunePolicy?.adviceAllowedByDefault ? (summary?.latestFineTuneReady ? "Available" : "Not yet") : (summary?.latestReviewReady ? "Review available" : "Not yet")} hint={summary?.fineTunePolicy?.adviceAllowedByDefault ? (summary?.latestFineTuneReady ? `Trust ${fmt(summary.latestFineTuneReady.trustRate,0)}%` : "Needs mature, non-partial evidence.") : "Default policy is review-only unless inferred downstream advice is explicitly enabled."} tone={summary?.fineTunePolicy?.adviceAllowedByDefault && summary?.latestFineTuneReady ? "good" : "warn"} />
          <MetricCard label="Data quality warnings" value={fmt(summary?.dataQuality?.cohortsWithWarnings, 0)} hint={summary?.dataQuality?.pilotGuidance || 'Pilot should watch repeated data-quality warnings.'} tone={(summary?.dataQuality?.cohortsWithWarnings || 0) > 0 ? 'warn' : 'good'} />
          <MetricCard label="Weak packaging evidence" value={fmt(summary?.dataQuality?.weakPackagingCohorts, 0)} hint="Packaging weak/ambiguous cohorts should not generate advice." tone={(summary?.dataQuality?.weakPackagingCohorts || 0) > 0 ? 'warn' : 'good'} />
        </div>
        <div className="grid3" style={{ marginTop: 12 }}>
          <MiniCohortCard title="Latest cohort" cohort={summary?.latest || cohort} />
          <MiniCohortCard title="Latest partial / early" cohort={summary?.latestPartial} />
          <MiniCohortCard title="Latest mature" cohort={summary?.latestMature} />
        </div>
      </section>

      <MainDecisionCard cohort={cohort} value={decisionPriority} advice={advice} review={review} />
      <ProcessStageCausalMap cohort={cohort} decisionPriority={decisionPriority} processContext={processContext} />
      <WhatAiCannotSeeCard readiness={advisorReadiness} />

      <AdvisoryViewTabs active={activeTab} onChange={setActiveTab} />

      {activeTab === 'operator' ? (
        <>
          {!cohort ? (
            <EmptyState title="No cohort loaded" message="Use Analyze latest 10-minute cohort to create or refresh the latest physical-product cohort." />
          ) : (
            <>
              <section className="card">
                <div className="row" style={{ justifyContent:'space-between' }}>
                  <div>
                    <div className="cardTitle">Loaded cohort</div>
                    <div className="hint">{fmtDate(cohort.bucketStartUtc)} to {fmtDate(cohort.bucketEndUtc)} - {maturity}</div>
                  </div>
                  <div className="row">
                    <Pill tone={cohort.isMatured && !cohort.isPartial ? 'good' : 'warn'}>{cohort.isMatured && !cohort.isPartial ? 'mature' : 'early / partial'}</Pill>
                    <Pill tone={trustTone(trust)}>Trust {fmt(trust, 0)}%</Pill>
                    <Pill tone="info">{cohort.matchingMode || 'unknown'}</Pill>
                  </div>
                </div>

                <div className="kpiGrid" style={{ marginTop: 12 }}>
                  <MetricCard label="Physical flow" value={`${cohort.p1Count ?? 0} / ${cohort.p2Count ?? 0} / ${cohort.visTotalCount ?? 0} / ${cohort.p3Count ?? 0}`} hint="P1 / P2 / VIS-VIES / P3 counts" />
                  <MetricCard label="Produced at P1/hour" value={fmt(cohort.producedProductsPerHour ?? cohort.productsPerHour, 1)} hint="Use output breakdown for downstream sellable interpretation." />
                  <MetricCard label="VIS/VIES defects" value={`${fmt(cohort.visDefectRatePct)}%`} hint={`${cohort.visDefectCount ?? 0} defects`} tone={(cohort.visDefectRatePct || 0) >= 3 ? 'warn' : 'neutral'} />
                  <MetricCard label="P3 reject rate" value={`${fmt(cohort.p3RejectRatePct)}%`} hint={`${cohort.p3RejectCount ?? 0} rejects / out-of-tolerance`} tone={(cohort.p3RejectRatePct || 0) > 0 ? 'warn' : 'neutral'} />
                  <MetricCard label="Box avg / min" value={`${fmt(cohort.averageBoxWeightG)}g / ${fmt(cohort.minimumBoxWeightG)}g`} hint={`${cohort.packagingMatchedBoxCount ?? 0} matched boxes - ${cohort.packagingMatchedProductCount ?? 0} products`} />
                  <MetricCard label="Underweight risk" value={`${fmt(cohort.underweightRiskPct)}%`} hint={`${cohort.underweightBoxCount ?? 0} underweight boxes`} tone={(cohort.underweightRiskPct || 0) > 0 ? 'bad' : 'good'} />
                  <MetricCard label="Giveaway" value={`${fmt(cohort.giveawayKg, 3)} kg`} hint={`Value: ${fmt(cohort.giveawayValue)}`} tone={(cohort.giveawayKg || 0) > 0 ? 'warn' : 'good'} />
                  <MetricCard label="Known packaging loss" value={fmt(cohort.knownPackagingLossValue ?? cohort.netPackagingLossValue)} hint={`Value completeness: ${cohort.packagingLossValueCompleteness || 'unknown'} - underweight full-box loss: ${fmt(cohort.underweightFullBoxLossKg,3)} kg`} tone={(cohort.knownPackagingLossValue || cohort.netPackagingLossValue || 0) > 0 ? 'warn' : 'neutral'} />
                </div>

                <TrustMeter trust={trust} explanation={cohort.trustExplanation} />
                {cohort.isPartial ? <StatusBanner tone="warn" title="Incomplete downstream evidence" message={`Expected downstream ready at: ${fmtDate(cohort.expectedDownstreamReadyAtUtc)}. Use Update completed windows after P3/packaging arrives.`} /> : null}
              </section>

              {alerts.length ? (
                <section className="card">
                  <div className="cardTitle">Alerts</div>
                  <div className="pageStatusStack" style={{ marginTop: 10 }}>
                    {alerts.map((a, i) => <StatusBanner key={`${a.code || 'alert'}-${i}`} tone={alertTone(a.severity)} title={a.code || 'Alert'} message={a.message || a.severity} />)}
                  </div>
                </section>
              ) : null}
            </>
          )}

          <NoAdvicePanel advice={advice} review={review} />

          {review ? (
            <section className="card">
              <div className="cardTitle">Advice readiness review</div>
              <div className="kpiGrid" style={{ marginTop: 12 }}>
                <MetricCard label="Review status" value={review.status || '-'} hint={review.maturity || 'maturity unknown'} tone={review.canCreateAdvice ? 'good' : 'warn'} />
                <MetricCard label="Selected evidence" value={readiness ? fmtDate(readiness.bucketEndUtc) : '-'} hint={readiness ? `${maturityTier(readiness, review?.maturityState || summary?.latestFineTuneReadyMaturityState || summary?.latestReviewReadyMaturityState || summary?.latestMatureMaturityState)} - Trust ${fmt(readiness.trustRate,0)}% - ${review?.evidenceSelectionMode || 'selected in UI'}` : 'No cohort selected'} />
                <MetricCard label="Can create advice" value={review.canCreateAdvice ? 'Yes' : 'No'} hint="Advice still requires human approval." tone={review.canCreateAdvice ? 'good' : 'warn'} />
                <MetricCard label="Advisory boundary" value="Text only" hint="No PLC/SCADA/HMI/recipe/setting write path." tone="info" />
              </div>
              <StatusBanner tone="info" title="Evidence selection" message={review.evidenceBoundary || `Advice/review uses selected cohort ${review.selectedCohortFlowWindowId || readiness?.id || '-'}.`} />
            </section>
          ) : null}

          {advice ? (
            <section className="card">
              <div className="row" style={{ justifyContent:'space-between' }}>
                <div>
                  <div className="cardTitle">Advice draft</div>
                  <div className="hint">Deterministic, prudent recommendation draft. It is never applied automatically.</div>
                </div>
                <Pill tone={advice.adviceAvailable ? 'good' : 'warn'}>{advice.adviceAvailable ? 'advice available' : 'no advice'}</Pill>
              </div>
              <div className="kpiGrid" style={{ marginTop: 12 }}>
                <MetricCard label="Problem" value={advice.problem || '-'} hint={advice.probableCause} />
                <MetricCard label="Suggestion" value={advice.suggestedParameter || '-'} hint={`Current: ${fmt(advice.currentValue)} to Suggested: ${fmt(advice.suggestedValue)}`} />
                <MetricCard label="Masterdata range" value={`${fmt(advice.masterdataMin)} to ${fmt(advice.masterdataMax)}`} hint={advice.overrideReason || 'Within configured range or no override reason.'} tone={advice.isOutsideMasterdataLimit || advice.masterdataLimitBreached ? 'bad' : 'info'} />
                <MetricCard label="Human approval" value={advice.approvalRequired ? 'Required' : 'Not required'} hint={advice.overrideApprovalRequired ? 'Override masterdata approval required.' : 'Advisory-only approval flow.'} tone={advice.overrideApprovalRequired ? 'bad' : 'info'} />
                <MetricCard label="Verification window" value={`${advice.verificationWindowMinutes || 40} min`} hint={advice.trustExplanation} />
                <MetricCard label="Trust" value={`${fmt(advice.trustRate,0)}%`} hint="Advice confidence follows cohort TrustRate." tone={trustTone(advice.trustRate)} />
              </div>

              {advice.isOutsideMasterdataLimit || advice.masterdataLimitBreached ? <StatusBanner tone="warn" title="Masterdata override" message="The proposal is above/below the configured masterdata limit. Specialist/QA/Production Manager approval is required. Do not apply automatically." /> : null}
              <StatusBanner tone="info" title="Advisory-only" message="This screen creates a recommendation record and explanation only. It does not write to machines, PLC, SCADA, HMI, recipes, or production settings." />

              <section className="grid2" style={{ marginTop: 12 }}>
                <ObjectSummaryPanel title="Current" value={currentSnapshot} hint="Current deterministic cohort metrics." />
                <ObjectSummaryPanel title="Suggestion" value={suggestion} hint="Text-only suggested parameter change; not applied automatically." />
                <ObjectSummaryPanel title="Expected output after adjustment" value={expectedAfter} hint="Predicted output to verify in the next 20/40/60 minute window." />
                <ObjectSummaryPanel title="Delta" value={delta} hint="Expected difference versus current state." />
              </section>

              {limitations.length ? <div className="cardSub"><div className="cardTitle">Limitations</div><ul>{limitations.map((x, i) => <li key={`${x}-${i}`}>{x}</li>)}</ul></div> : null}
            </section>
          ) : null}

          <section className="card">
            <div className="cardTitle">Recent cohort history</div>
            {history.length === 0 ? <p className="muted">No cohort history yet.</p> : (
              <div className="tableWrap" style={{ marginTop: 10 }}>
                <table className="table dataTable">
                  <thead><tr><th>Window end</th><th>Maturity</th><th>P1</th><th>P3</th><th>Trust</th><th>Packaged sellable/hour</th><th>Pre-sort sellable/hour</th><th>Manual sort loss</th><th>Underweight</th></tr></thead>
                  <tbody>
                    {history.map(h => <tr key={h.id || `${h.bucketEndUtc}`} onClick={() => setCohort(h)} style={{ cursor:'pointer' }}><td>{fmtDate(h.bucketEndUtc)}</td><td>{maturityTier(h)}</td><td>{h.p1Count ?? '-'}</td><td>{h.p3Count ?? '-'}</td><td>{fmt(h.trustRate,0)}%</td><td>{h.inferredPackagedSellableProductsPerHour == null ? '-' : fmt(h.inferredPackagedSellableProductsPerHour,1)}</td><td>{h.preManualSortSellableProductsPerHour == null ? '-' : fmt(h.preManualSortSellableProductsPerHour,1)}</td><td>{h.manualSortLossEstimate ?? '-'}</td><td>{fmt(h.underweightRiskPct)}%</td></tr>)}
                  </tbody>
                </table>
              </div>
            )}
          </section>
        </>
      ) : null}

      {activeTab === 'engineer' ? (
        !cohort ? <EmptyState title="No cohort loaded" message="Analyze or select a cohort to view engineering evidence." /> : (
          <>
            {alerts.length ? (
              <section className="card"><div className="cardTitle">Alerts</div><div className="pageStatusStack" style={{ marginTop: 10 }}>{alerts.map((a, i) => <StatusBanner key={`${a.code || 'alert'}-${i}`} tone={alertTone(a.severity)} title={a.code || 'Alert'} message={a.message || a.severity} />)}</div></section>
            ) : null}
            <DataQualityPanel value={dataQuality} summary={summary} />
            <ProcessContextPanel value={processContext} />
            <DecisionPriorityPanel cohort={cohort} value={decisionPriority} />
            <OutputBreakdownPanel cohort={cohort} evidence={evidence} />
            <section className="grid2"><RowBalancePanel value={rowBalance} /><PackagingMatchPanel value={packagingMatch} /></section>
            <section className="grid2"><BenchmarkPanel value={benchmark} /><PredictionPanel value={prediction} /></section>
          </>
        )
      ) : null}

      {activeTab === 'audit' ? (
        <>
          {stepPanelError ? <StatusBanner tone="warn" title="Some Step 8/9/10 panels could not load" message={stepPanelError} /> : null}
          <section className="grid2">
            <Step8WorkflowAuditPanel value={workflowAuditSummary} recommendationSummary={recommendationSummary} />
            <Step9PilotPanel value={pilotSummary} />
          </section>
          <Step10GovernancePanel value={governanceSummary} />
          <GovernanceSignoffsPanel value={governanceSignoffs} />
          <RawAuditPanel items={[
            { title:'AI readiness', value: advisorReadiness },
            { title:'Cohort summary', value: summary },
            { title:'Selected cohort', value: cohort },
            { title:'Alerts JSON', value: alerts },
            { title:'Evidence JSON', value: evidence },
            { title:'Decision priority JSON', value: decisionPriority },
            { title:'Process context JSON', value: processContext },
            { title:'Data quality JSON', value: dataQuality },
            { title:'Row/lane balance JSON', value: rowBalance },
            { title:'Packaging match JSON', value: packagingMatch },
            { title:'Benchmark JSON', value: benchmark },
            { title:'Prediction JSON', value: prediction },
            { title:'Advice readiness review', value: review },
            { title:'Advice draft', value: advice },
            { title:'Current snapshot JSON', value: currentSnapshot },
            { title:'Suggestion JSON', value: suggestion },
            { title:'Expected output JSON', value: expectedAfter },
            { title:'Delta JSON', value: delta },
            { title:'Step 8 workflow audit summary', value: workflowAuditSummary },
            { title:'Step 9 pilot summary', value: pilotSummary },
            { title:'Step 10 governance summary', value: governanceSummary },
            { title:'Governance signoffs', value: governanceSignoffs },
          ]} />
        </>
      ) : null}

    </main>
  )
}
