import assert from 'node:assert/strict'
import test from 'node:test'
import { alertTone, dataQualityOperatorStatus, maturityLabelFromServer, maturityTierFromMinutes, noAdviceExplanation, noAdviceTrendMessage, outputSellableInterpretation, downstreamIdentityWarning, packagingMatchDisclosure, packagingPairedWeightCount, packagingQualityOperatorStatus, parseJsonForUi, rowBalanceOperatorStatus, trustDecisionLabel, llamaReasoningStatus, llamaOperatorSummary, llamaSafetyGateStatus, llamaExpectedImprovementFields } from './aiAdvisor.uiHelpers.mjs'

test('AI Advisor UI maturity tiers expose early and mature states', () => {
  assert.equal(maturityTierFromMinutes(5), '<20m early signal')
  assert.equal(maturityTierFromMinutes(25), '20-40m review')
  assert.equal(maturityTierFromMinutes(45), '40-60m maturing')
  assert.equal(maturityTierFromMinutes(70), '60-80m mature if packaging complete')
  assert.equal(maturityTierFromMinutes(90), '80m+ matured review')
})

test('AI Advisor UI maps no-advice reasons to English operator audit text', () => {
  assert.match(noAdviceExplanation('underweight_risk_too_high'), /underweight/i)
  assert.match(noAdviceExplanation('cooldown_active'), /cooldown/i)
  assert.match(noAdviceExplanation('masterdata_missing'), /masterdata/i)
  assert.doesNotMatch(noAdviceExplanation('low_trust'), /Date insuficiente|recomandare/i)
})

test('AI Advisor UI maps backend alert severity to banner tone', () => {
  assert.equal(alertTone('critical'), 'error')
  assert.equal(alertTone('warning'), 'warn')
  assert.equal(alertTone('watch'), 'warn')
  assert.equal(alertTone('info'), 'info')
})

test('AI Advisor UI trust labels guide operator action', () => {
  assert.match(trustDecisionLabel(20), /Very low trust/i)
  assert.match(trustDecisionLabel(45), /Low trust/i)
  assert.match(trustDecisionLabel(60), /Medium trust/i)
  assert.match(trustDecisionLabel(80), /High trust/i)
})

test('AI Advisor UI summarizes row balance without requiring raw JSON interpretation', () => {
  assert.equal(rowBalanceOperatorStatus({ positions: 0 }), 'not_available')
  assert.equal(rowBalanceOperatorStatus({ positions: 2 }), 'limited_positions')
  assert.equal(rowBalanceOperatorStatus({ positions: 20, dominantPattern: 'left_side_smaller' }), 'imbalance_detected')
  assert.equal(rowBalanceOperatorStatus({ positions: 20, dominantPattern: 'balanced_or_minor_variation' }), 'balanced_or_minor_variation')
})

test('AI Advisor UI clearly discloses inferred or partial packaging matching', () => {
  assert.equal(packagingMatchDisclosure({ mode: 'Partial' }), 'partial_inferred_time_count')
  assert.equal(packagingMatchDisclosure({ mode: 'Inferred' }), 'inferred_time_count')
  assert.equal(packagingMatchDisclosure({ mode: 'NotAvailable' }), 'not_available')
})


test('AI Advisor UI prefers server maturity state over browser window age', () => {
  assert.equal(maturityLabelFromServer({ isMatured: false, isPartial: true }, { label: 'stale_incomplete' }), 'stale incomplete')
  assert.equal(maturityLabelFromServer({ isMatured: true, isPartial: false }, { label: 'mature' }), 'mature')
})

test('AI Advisor UI surfaces JSON parse failures instead of silently hiding them', () => {
  const parsed = parseJsonForUi('{bad json', {})
  assert.deepEqual(parsed.value, {})
  assert.match(parsed.error, /json/i)
})


test('AI Advisor UI grades data quality and packaging quality for pilot readiness', () => {
  assert.equal(dataQualityOperatorStatus({ score: 92 }), 'good')
  assert.equal(dataQualityOperatorStatus({ score: 70 }), 'watch')
  assert.equal(dataQualityOperatorStatus({ score: 50 }), 'weak')
  assert.equal(dataQualityOperatorStatus({ score: 20 }), 'blocked')
  assert.equal(packagingQualityOperatorStatus({ packagingQualityScore: 96, status: 'MatchedTimeCountInferred' }), 'good_inferred_time_count')
  assert.equal(packagingQualityOperatorStatus({ packagingQualityScore: 80, status: 'PartialAmbiguous' }), 'weak_or_ambiguous')
})

test('AI Advisor UI explains repeated no-advice trends', () => {
  assert.match(noAdviceTrendMessage('packaging_match_weak', 4), /4 recent no-advice/i)
  assert.match(noAdviceTrendMessage(null, 0), /No repeated/i)
})

test('AI Advisor UI explains conservative inferred-P3 fine-tuning gates', () => {
  assert.match(noAdviceExplanation('p3_inferred_review_only_policy'), /P3 is inferred-only/i)
  assert.match(noAdviceExplanation('vis_cohort_evidence_too_weak'), /time-count cohort/i)
  assert.match(noAdviceExplanation('p3_inference_quality_too_low'), /P3 count\/window plausibility/i)
  assert.match(noAdviceExplanation('trust_below_advice_threshold'), /Trust is below/i)
})


test('AI Advisor UI counts backend packaging pairs instead of selectedWeights', () => {
  assert.equal(packagingPairedWeightCount({ pairs: [{}, {}], selectedWeights: [] }), 2)
})

test('AI Advisor UI labels final sellable output as downstream inferred', () => {
  assert.equal(outputSellableInterpretation({ finalSellableOutputIsInferred: true }), 'final_sellable_inferred_downstream')
})


test('AI Advisor UI explains accepted VIS time-count cohort model', () => {
  assert.match(downstreamIdentityWarning({ identitySemantics: { model: 'P1_P2_STRICT__VIS_TIME_COUNT' } }), /count\/time|time-count cohort/i)
  assert.match(downstreamIdentityWarning({ identitySemantics: {} }), /count\/time|time-count/i)
})


test('AI Advisor decision priority copy protects upstream fixes before packaging target changes', () => {
  const noAdvice = noAdviceExplanation('dominant_upstream_issue_blocks_packaging_target_change')
  assert.match(noAdvice, /dominant upstream issue|upstream/i)
})

test('AI Advisor learning cockpit copy uses 10-minute P1-anchored cohort model', async () => {
  const helpers = await import('./aiAdvisor.uiHelpers.mjs')
  assert.match(helpers.downstreamIdentityWarning({}), /10-minute P1-anchored/i)
  assert.match(helpers.downstreamIdentityWarning({}), /encoder-speed travel/i)
  assert.doesNotMatch(helpers.downstreamIdentityWarning({}), /20-minute/i)
})

test('AI Advisor learning cockpit blocks underweight and insufficient-history recommendations', async () => {
  const helpers = await import('./aiAdvisor.uiHelpers.mjs')
  assert.equal(helpers.learningRecommendationStatus({ blockedReason: 'Underweight boxes are full-box legal risk.' }, { underweightBoxCount: 1 }), 'blocked_underweight_risk')
  assert.equal(helpers.learningRecommendationStatus({ blockedReason: 'Not enough historical sensitivity evidence.' }, { underweightBoxCount: 0 }), 'blocked_insufficient_history')
  assert.equal(helpers.learningRecommendationStatus({ status: 'Draft', confidence: 0.74 }, { underweightBoxCount: 0 }), 'numeric_recommendation_ready')
})

test('AI Advisor learning cockpit shows expected improvement and hides advanced audit by default', async () => {
  const helpers = await import('./aiAdvisor.uiHelpers.mjs')
  assert.match(helpers.learningExpectedImprovementSummary({ expectedOeeImprovement: 1.5, expectedManualSortLossReduction: 2, expectedPackagingGiveawayReductionKg: 0.8 }, null), /Expected OEE/i)
  assert.match(helpers.learningExpectedImprovementSummary(null, { expectedOeeChangeMin: 1.4, expectedOeeChangeMax: 2.1, verificationWindowCohorts: 3 }), /verify over 3 cohorts/i)
  assert.equal(helpers.advancedAuditDefaultVisible(), false)
})


test('AI Advisor Llama cockpit maps schema validation and deterministic fallback states', () => {
  assert.equal(llamaReasoningStatus({ validationStatus: 'Accepted', fallbackUsed: false }), 'schema_validated_llama_reasoning')
  assert.equal(llamaReasoningStatus({ validationStatus: 'RejectedSafetyOrEvidence', fallbackUsed: true }), 'llama_rejected_deterministic_fallback')
  assert.equal(llamaReasoningStatus({ validationStatus: 'ProviderErrorFallback', fallbackUsed: true }), 'provider_error_deterministic_fallback')
})

test('AI Advisor Llama cockpit surfaces concise operator summary and safety gates', () => {
  assert.match(llamaOperatorSummary({ operatorSummary: 'Main issue: row-lane imbalance.' }, null, null), /row-lane/i)
  assert.match(llamaOperatorSummary(null, { operatorSummary: 'Candidate proofer adjustment.' }, null), /proofer/i)
  assert.equal(llamaSafetyGateStatus({}, { underweightBoxCount: 2 }), 'underweight_blocks_packaging_optimization')
  assert.equal(llamaSafetyGateStatus({}, { p3OutOfSpecCount: 4 }), 'p3_dimension_blocks_packaging_optimization')
  assert.equal(llamaSafetyGateStatus({ requiredHumanApproval: true }, {}), 'human_review_required_advisory_only')
})

test('AI Advisor Llama cockpit exposes expected improvement fields for operator cards', () => {
  const fields = llamaExpectedImprovementFields({ expectedImpact: { oeePoints: 1.4, giveawayKg: -0.8, underweightRiskPct: 0 } }, { expectedManualSortLossReduction: 2.5 })
  assert.equal(fields.oee, 1.4)
  assert.equal(fields.manualSortLoss, 2.5)
  assert.equal(fields.giveawayKg, -0.8)
  assert.equal(fields.underweightRisk, 0)
})
