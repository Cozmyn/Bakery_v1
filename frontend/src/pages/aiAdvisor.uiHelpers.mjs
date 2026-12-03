export function maturityTierFromMinutes(ageMinutes){
  if(ageMinutes == null || Number.isNaN(ageMinutes)) return 'unknown'
  if(ageMinutes < 20) return '<20m early signal'
  if(ageMinutes < 40) return '20-40m review'
  if(ageMinutes < 60) return '40-60m maturing'
  if(ageMinutes < 80) return '60-80m mature if packaging complete'
  return '80m+ matured review'
}

export function noAdviceExplanation(code){
  switch((code || '').toLowerCase()){
    case 'low_trust': return 'Insufficient data or weak matching; the recommendation would have low trust.'
    case 'underweight_risk_too_high': return 'Underweight risk is too high; AI does not recommend lowering the target.'
    case 'masterdata_missing': return 'Required masterdata limits are missing, so safe advice cannot be generated.'
    case 'cooldown_active': return 'A similar recommendation already exists recently; cooldown is active.'
    case 'inside_deadband': return 'The deviation is inside the hysteresis deadband; no change is justified.'
    case 'vies_defects_elevated': return 'VIS/VIES defect rate is elevated; aggressive changes are blocked.'
    case 'trust_below_advice_threshold': return 'Trust is below the configured threshold for fine-tuning advice.'
    case 'p3_inferred_review_only_policy': return 'Fine-tuning advice is disabled by policy because P3 is inferred-only on this line; review remains available.'
    case 'vis_cohort_evidence_too_weak': return 'VIS/VIES time-count cohort coverage is too weak for conservative advice.'
    case 'p3_inference_quality_too_low': return 'P3 count/window plausibility is too low, contaminated, or ambiguous.'
    case 'data_quality_risk': return 'Severe data-quality warnings block fine-tuning advice.'
    case 'deviation_not_actionable': return 'The signal is not material or stable enough for action.'
    default: return code || 'No recommendation is available.'
  }
}

export function alertTone(severity){
  const normalized = (severity || '').toLowerCase()
  if(normalized === 'critical') return 'error'
  if(normalized === 'warning' || normalized === 'watch') return 'warn'
  return 'info'
}

export function trustDecisionLabel(trust){
  const value = Math.max(0, Math.min(100, Number(trust) || 0))
  if(value >= 75) return 'High trust - use with normal human review'
  if(value >= 55) return 'Medium trust - review evidence before acting'
  if(value >= 35) return 'Low trust - wait for more downstream data'
  return 'Very low trust - advisory signal only'
}

export function rowBalanceOperatorStatus(rowBalance){
  const positions = Number(rowBalance?.positions ?? 0)
  if(!positions) return 'not_available'
  if(positions < 3) return 'limited_positions'
  const pattern = String(rowBalance?.dominantPattern || '')
  if(pattern.includes('smaller') || pattern.includes('drift')) return 'imbalance_detected'
  return 'balanced_or_minor_variation'
}

export function packagingMatchDisclosure(packagingMatch){
  const mode = String(packagingMatch?.mode || packagingMatch?.status || '').toLowerCase()
  if(mode.includes('partial')) return 'partial_inferred_time_count'
  if(mode.includes('inferred')) return 'inferred_time_count'
  if(mode.includes('not')) return 'not_available'
  return 'matched_with_limitations'
}


export function maturityLabelFromServer(cohort, serverState){
  const label = String(serverState?.label || '')
  if(label === 'mature') return 'mature'
  if(label === 'stale_incomplete') return 'stale incomplete'
  if(label === 'partial_waiting_downstream') return 'partial / waiting downstream'
  if(label === 'early_signal') return '<20m early signal'
  if(label === 'not_mature') return 'not mature'
  if(cohort?.isMatured && !cohort?.isPartial) return 'mature'
  if(cohort?.isPartial) return 'partial / incomplete'
  return 'not mature'
}

export function parseJsonForUi(value, fallback){
  if(!value) return { value: fallback, error: null }
  try { return { value: JSON.parse(value), error: null } }
  catch (error) { return { value: fallback, error: error instanceof Error ? error.message : 'Invalid JSON' } }
}

export function dataQualityOperatorStatus(dataQuality){
  const score = Number(dataQuality?.score ?? dataQuality?.dataQualityScore ?? 0)
  if(score >= 85) return 'good'
  if(score >= 65) return 'watch'
  if(score >= 45) return 'weak'
  return 'blocked'
}

export function packagingQualityOperatorStatus(packagingMatch){
  const score = Number(packagingMatch?.packagingQualityScore ?? 0)
  const status = String(packagingMatch?.status || '').toLowerCase()
  if(status.includes('partial') || status.includes('ambiguous')) return 'weak_or_ambiguous'
  if(score >= 90) return 'good_inferred_time_count'
  if(score > 0) return 'watch'
  return 'not_available'
}

export function noAdviceTrendMessage(topReason, count){
  if(!topReason || !count) return 'No repeated no-advice pattern is available yet.'
  return `${count} recent no-advice result(s) are dominated by ${topReason}. Investigate evidence quality before requesting stronger advice.`
}


export function packagingPairedWeightCount(packagingMatch){
  return Array.isArray(packagingMatch?.pairs) ? packagingMatch.pairs.length : 0
}

export function outputSellableInterpretation(output){
  if(output?.finalSellableOutputIsInferred) return 'final_sellable_inferred_downstream'
  return 'output_interpretation_unknown'
}


export function downstreamIdentityWarning(evidence){
  return '10-minute P1-anchored cohort model: P2 is strict one-to-one by sequence. VIS is aligned by count/time flow with shuffled order allowed. P3 uses VIS timestamps plus encoder-speed travel time. Packaging is derived from P3Count / ProductsPerBox and box weights.'
}

export function learningRecommendationStatus(candidate, cohort){
  const blocked = String(candidate?.blockedReason || cohort?.recommendationBlockedReason || '').toLowerCase()
  if(blocked.includes('underweight') || Number(cohort?.underweightBoxCount || 0) > 0) return 'blocked_underweight_risk'
  if(blocked.includes('not enough') || blocked.includes('insufficient')) return 'blocked_insufficient_history'
  if(candidate?.status === 'Draft' && Number(candidate?.confidence || 0) >= 0.6) return 'numeric_recommendation_ready'
  return 'collect_more_data'
}

export function learningExpectedImprovementSummary(candidate, simulation){
  if(!candidate && !simulation) return 'No expected improvement available yet.'
  const oeeMin = simulation?.expectedOeeChangeMin
  const oeeMax = simulation?.expectedOeeChangeMax
  if(Number.isFinite(Number(oeeMin)) && Number.isFinite(Number(oeeMax))) return `Expected OEE change ${oeeMin}-${oeeMax} points; verify over ${simulation?.verificationWindowCohorts || 3} cohorts.`
  return `Expected OEE ${candidate?.expectedOeeImprovement ?? '-'}; manual sort ${candidate?.expectedManualSortLossReduction ?? '-'}; giveaway ${candidate?.expectedPackagingGiveawayReductionKg ?? '-'}.`
}

export function advancedAuditDefaultVisible(){
  return false
}

export function llamaReasoningStatus(trace){
  const validation = String(trace?.validationStatus || '').toLowerCase()
  const fallback = Boolean(trace?.fallbackUsed)
  if(validation.includes('accepted')) return 'schema_validated_llama_reasoning'
  if(validation.includes('rejected')) return 'llama_rejected_deterministic_fallback'
  if(validation.includes('providererror')) return 'provider_error_deterministic_fallback'
  if(fallback) return 'deterministic_fallback'
  return 'deterministic_only_or_not_run'
}

export function llamaOperatorSummary(reasoning, candidate, cohort){
  if(reasoning?.operatorSummary) return reasoning.operatorSummary
  if(candidate?.operatorSummary) return candidate.operatorSummary
  if(cohort?.dominantProblemSummary) return `Main issue: ${cohort.dominantProblemSummary}`
  return 'Analyze the latest 10-minute P1-anchored cohort to generate operator guidance.'
}

export function llamaSafetyGateStatus(reasoning, cohort){
  if(Number(cohort?.underweightBoxCount || 0) > 0) return 'underweight_blocks_packaging_optimization'
  if(Number(cohort?.p3OutOfSpecCount || 0) > 0) return 'p3_dimension_blocks_packaging_optimization'
  if(Array.isArray(reasoning?.reasonsForBlockingAction) && reasoning.reasonsForBlockingAction.length > 0) return 'blocked_by_evidence_gate'
  if(reasoning?.requiredHumanApproval === false) return 'invalid_missing_human_approval'
  return 'human_review_required_advisory_only'
}

export function llamaExpectedImprovementFields(reasoning, candidate){
  const impact = reasoning?.expectedImpact || {}
  return {
    oee: impact.oeePoints ?? candidate?.expectedOeeImprovement ?? null,
    productsPerHour: impact.productsPerHour ?? candidate?.expectedProductivityImprovement ?? null,
    manualSortLoss: impact.manualSortLossPct ?? candidate?.expectedManualSortLossReduction ?? null,
    visDefects: impact.visDefectRatePct ?? candidate?.expectedVISDefectReduction ?? null,
    giveawayKg: impact.giveawayKg ?? candidate?.expectedPackagingGiveawayReductionKg ?? null,
    underweightRisk: impact.underweightRiskPct ?? candidate?.expectedUnderweightRiskChangePct ?? null
  }
}
