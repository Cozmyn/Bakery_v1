from pathlib import Path
p = Path('/mnt/data/work_limit_accept/backend.Tests/AICohortFlowServiceTests.cs')
s = p.read_text()
s = s.replace('Assert.Contains("VIS uses carried sequence identity only when explicitly verified", cohort.TrustExplanation);', 'Assert.Contains("VIS is evaluated by the delayed 20-minute time/count cohort", cohort.TrustExplanation);')
s = s.replace('public async Task Latest20_MatchesVisBySequenceMembership_WhenRandomOrderAndExtraWindowRowsExist()', 'public async Task Latest20_UsesVisTimeCountCohort_WhenOrderIsShuffledAndEventsAreCloseTogether()')
s = s.replace('// VIS order is random and adjacent-window VIS rows are present in the same delayed time window.\n        // Because VIS PieceSeqIndex is available, only membership in the P1/P2 sequence set should count.', '// VIS order is random and extra VIS rows in the same fast-flow 20-minute cohort are counted by time/count.\n        // VIS PieceSeqIndex is used only to aggregate duplicate defect rows, not to exclude cohort products.')
s = s.replace('Assert.Equal(4, cohort.VisTotalCount);\n        Assert.Equal(1, cohort.VisDefectCount);\n        Assert.Contains("sequence_membership_carried_identity_verified", cohort.EvidenceJson);\n        Assert.DoesNotContain("ADJACENT", cohort.EvidenceJson);', 'Assert.Equal(6, cohort.VisTotalCount);\n        Assert.Equal(3, cohort.VisDefectCount);\n        Assert.Contains("time_count_cohort_fast_flow", cohort.EvidenceJson);\n        Assert.Contains("ADJACENT", cohort.EvidenceJson);')
s = s.replace('public async Task Latest20_FallsBackToVisTimeWindow_WhenVisSequenceNumbersAreMissing()', 'public async Task Latest20_UsesVisTimeCountCohort_WhenVisSequenceNumbersAreMissing()')
s = s.replace('Assert.Contains("time_window_inferred_sequence_missing_or_incomplete", cohort.EvidenceJson);\n        Assert.Contains("VIS/VIES sequence membership was unavailable", cohort.EvidenceJson);', 'Assert.Contains("time_count_cohort_fast_flow", cohort.EvidenceJson);\n        Assert.Contains("VIS/VIES is evaluated as a delayed 20-minute time/count cohort", cohort.EvidenceJson);')
s = s.replace('public async Task FineTuneAdvice_RequiresStrongVisSequenceMembership_ForConservativeInferredP3Policy()', 'public async Task FineTuneAdvice_RequiresSufficientVisTimeCountCoverage_ForConservativeInferredP3Policy()')
s = s.replace('Assert.Contains("vis_sequence_membership_too_weak", json);\n        Assert.Contains("VIS sequence membership", json);', 'Assert.Contains("vis_cohort_evidence_too_weak", json);\n        Assert.Contains("VIS/VIES time-count cohort coverage", json);')
s = s.replace('decimal visSequenceCoveragePct = 98m, string visMatching = "sequence_membership_carried_identity_verified"', 'decimal visSequenceCoveragePct = 98m, string visMatching = "time_count_cohort_fast_flow"')
s = s.replace('vis = new { matching = visMatching, sequenceCoveragePct = visSequenceCoveragePct }', 'vis = new { matching = visMatching, cohortCoveragePct = visSequenceCoveragePct }')
p.write_text(s)

# UI helpers and page text
for rel in ['frontend/src/pages/aiAdvisor.uiHelpers.mjs','frontend/src/pages/aiAdvisor.tsx']:
    q = Path('/mnt/data/work_limit_accept') / rel
    t = q.read_text()
    t = t.replace("case 'vis_sequence_membership_too_weak': return 'VIS/VIES carried identity is not verified or coverage is too weak for conservative advice.'", "case 'vis_cohort_evidence_too_weak': return 'VIS/VIES time-count cohort coverage is too weak for conservative advice.'")
    t = t.replace("VIS sequence is not treated as physical product identity under mode ${visMode}. After P2, downstream conclusions are inferred unless carried identity is explicitly verified.", "VIS is evaluated by the delayed 20-minute time/count cohort after P2. Products may shuffle order by seconds, but no loss is expected before VIS.")
    t = t.replace("VIS sequence is accepted only because carried physical identity is explicitly verified for this line/configuration.", "VIS is evaluated by time/count cohort evidence, not one-to-one product identity. This is the accepted limitation for this line.")
    t = t.replace("Downstream identity limitation", "Accepted downstream cohort model")
    t = t.replace("VIS/VIES is time-window inferred, not strict identity.", "VIS/VIES is a delayed time/count cohort after P2; no product loss is expected before VIS.")
    q.write_text(t)

# UI tests
p = Path('/mnt/data/work_limit_accept/frontend/src/pages/aiAdvisor.ui.test.mjs')
s = p.read_text()
s = s.replace("assert.match(noAdviceExplanation('vis_sequence_membership_too_weak'), /carried identity/i)", "assert.match(noAdviceExplanation('vis_cohort_evidence_too_weak'), /time-count cohort/i)")
s = s.replace("test('AI Advisor UI shows downstream identity warning unless carried identity is verified', () => {\n  assert.match(downstreamIdentityWarning({ identitySemantics: { visIdentityMode: 'TimeCountOnly', visIdentityAccepted: false } }), /not treated as physical product identity/i)\n  assert.match(downstreamIdentityWarning({ identitySemantics: { visIdentityMode: 'CarriedPieceSeqVerified', visIdentityAccepted: true } }), /explicitly verified/i)\n})", "test('AI Advisor UI explains accepted VIS time-count cohort model', () => {\n  assert.match(downstreamIdentityWarning({ identitySemantics: { model: 'P1_P2_STRICT__VIS_TIME_COUNT' } }), /time\\/count cohort/i)\n  assert.match(downstreamIdentityWarning({ identitySemantics: {} }), /accepted limitation/i)\n})")
p.write_text(s)
