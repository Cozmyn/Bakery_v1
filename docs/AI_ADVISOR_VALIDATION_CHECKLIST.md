# AI Advisor validation checklist

Use this checklist before using the AI Advisor in real production meetings.

## 1. Local build checks

Run from the project root.

```bash
cd backend
dotnet restore
dotnet build
```

```bash
cd frontend
npm ci
npm run typecheck
npm run build
```

Required result:

- backend build succeeds,
- frontend typecheck succeeds,
- frontend build succeeds.

## 2. Database startup checks

Start from a known-good database or clean Docker volume.

```bash
docker compose down -v
docker compose up --build
```

Confirm the AI tables exist:

- `AI_RunFeatureSnapshots`
- `AI_LiveWindowFeatures`
- `AI_ProductBenchmarks`
- `AI_DeviationEvents`
- `AI_RootCauseCandidates`
- `AI_Recommendations`
- `AI_RecommendationFeedback`
- `AI_RecommendationOutcomes`
- `AI_DataQualityIssues`

## 3. Readiness checks

Open the frontend and go to:

```text
/ai-advisor
```

Confirm:

- stage shows Step 10 production release governance gate,
- runtime monitoring is disabled unless intentionally enabled,
- the advisory-only safety boundary is visible,
- no machine-control wording is shown,
- table row counts load successfully.


## 3A. AI Advisor UI layout checks

Open `/ai-advisor` and confirm the current UI layout is visible:

- readiness ribbon is at the top and shows advisory-only / no machine-control status,
- main decision card appears before detailed evidence,
- process-stage causal map is visible,
- What the AI cannot see card is visible,
- action buttons use safe wording: Analyze latest 10-minute cohort, Update completed windows, Check advice readiness, Request advice draft,
- Operator, Engineer, and Audit views are available,
- raw JSON is available only in Audit view,
- Step 8 workflow audit, Step 9 pilot, Step 10 governance, and governance signoffs appear in Audit view,
- no UI text implies automatic machine control, automatic recipe changes, or automatic setpoint changes.

## 4. Historical-data checks

As Admin, run:

1. Create missing snapshots.
2. Recalculate benchmarks.

Confirm:

- snapshots are created for completed runs,
- data completeness is reasonable,
- data-quality issues are understandable,
- benchmark sample counts are not inflated,
- benchmark quality gate thresholds are visible on `/ai-advisor`,
- benchmark rows are created only when the product/context/metric has the configured minimum usable completed-run values,
- low-history products show low confidence,
- low-confidence benchmark items generate inspect-only `requiresMoreEvidence=true` guidance, not actionable recommendations.

## 5. Live-flow checks

With an active run available, manually run:

1. Create latest live window.
2. Detect deviations.
3. Score root causes.
4. Generate recommendations.

Confirm:

- latest live-window actual duration is visible and normally matches the configured 5-minute window, except first-run windows that are clamped to run start,
- live-window source trace counts are visible after creation or force update,
- UTC handling rule is visible in the live-window validation policy,
- missing live-window metrics create traceable `AI_DataQualityIssues` rows with `MISSING_*` issue codes,
- no recommendation appears without a deviation and evidence,
- no material-lot root cause is claimed,
- no operator-specific root cause is claimed,
- no PLC/fault-code cause is claimed unless that data exists,
- all recommendations are text-only.

## 6. Workflow checks

For one recommendation, test:

1. Acknowledge.
2. Approve as Admin.
3. Mark implemented.
4. Add feedback.
5. Close.

Confirm:

- implementation means an external/manual human action was reported,
- no equipment settings are changed by the system,
- feedback is recorded in `AI_RecommendationFeedback`,
- status changes are visible in the UI,
- inspect-only items blocked by the benchmark quality gate cannot be approved or marked implemented as operational advice.

## 7. Advisory-only safety checks

Confirm there are no endpoints or services that:

- write to PLC,
- write to SCADA,
- write to HMI,
- modify line speed,
- modify oven settings,
- modify proofer settings,
- start or stop equipment,
- change recipes automatically.

The AI Advisor may write only to AI-owned analysis/workflow tables.

## 8. Pilot acceptance criteria

Before enabling automatic background monitoring, require:

- at least 30 usable historical snapshots for priority products, or accept low-confidence behavior,
- benchmark confidence reviewed by production/process team,
- false alarms reviewed for at least several production runs,
- at least one full recommendation workflow tested,
- production manager accepts the advisory-only wording,
- `Advisor:Enabled=true` is enabled only after review.

## Step 4 - deviation detection hardening validation

- Verify `GET /ai-advisor/readiness` includes `deviationSummary.detectionPolicy`.
- Verify `GET /ai-advisor/deviations/summary` includes default soft/hard thresholds, cooldown rule, dedupe key rule, and pilot false-positive review metrics.
- Verify `POST /ai-advisor/detect-deviations` returns threshold source, dedupe key, cooldown minutes, and suppressed-until timestamp for suppressed duplicate deviations.
- Verify created deviation `EvidenceJson` contains `detectionThresholds` with soft/hard thresholds, minimum completeness, cooldown minutes, threshold source, and dedupe key.
- Verify duplicate open deviations with the same run/product/metric/direction are suppressed during cooldown unless `force=true`.
- During pilot, reject or comment with `false positive`, `noise`, `not a deviation`, or `normal variation` to verify false-positive rate reporting.


## Step 6 - recommendation reliability gate validation

- Verify `GET /ai-advisor/readiness` includes `recommendationSummary.reliabilityGatePolicy`.
- Verify `POST /ai-advisor/generate-recommendations` returns `reliabilityStatus` for every generated or skipped item.
- Verify low confidence, missing actual value, missing expected/benchmark value, missing deviation percent, weak benchmark evidence, or unavailable evidence domains produce `reliabilityStatus=NeedsMoreEvidence`.
- Verify `NeedsMoreEvidence` recommendations are `InspectOnly`, low risk, low confidence, `ApprovalRequired=false`, and include `requiresMoreEvidence=true` in evidence.
- Verify `NeedsMoreEvidence` recommendations cannot be approved and cannot be marked implemented.
- Verify medium-risk or below-actionable-confidence recommendations show `HumanReviewRequired` and still require human approval.
- Verify recommendations that pass all gates show `ActionableWithHumanApproval` and remain advisory-only/human-only.
- Verify `StructuredActionsJson` contains `machineControlAllowed=false`, `humanOnly=true`, `safeToSuggest`, `approvalAllowed`, and the reliability status.

## Production Step 7 - prompt and terminology control

- Verify `GET /ai-advisor/readiness` returns `productionAiPolicy` and `promptAndTerminologyPolicy`.
- Verify `GET /ai-advisor/prompt-policy` returns the mandatory bakery decision-support background prompt.
- Verify `Advisor:ExplanationLlmEnabled=false` by default.
- Verify recommendation generation stores `languageValidation` and `promptAndTerminologyPolicy` in `EvidenceJson`.
- Verify recommendation title, summary, action, and expected impact are checked for restricted causal claims and machine-control wording before storage.
- Verify failed wording validation falls back to `reliabilityStatus=NeedsMoreEvidence`, `ActionType=InspectOnly`, `ApprovalRequired=false`, and `approvalAllowed=false`.
- Verify the AI Advisor UI shows Step 7 prompt/terminology status and does not imply that LLM wording is enabled.

## Production Step 8 - human workflow and audit

- Verify `GET /ai-advisor/readiness` returns `workflowAuditSummary` and `workflowAuditPolicy`.
- Verify `GET /ai-advisor/workflow/audit-summary` returns total audit rows, transition counts, blocked attempts, and latest audit rows.
- Verify acknowledgement, approval, rejection, feedback, implementation, and close actions create `AI_RecommendationWorkflowAudit` rows with actor, UTC timestamp, previous status, and new status.
- Verify blocked approval or implementation attempts are retained with `PolicyDecision=Blocked`.
- Verify `NeedsMoreEvidence` recommendations cannot be approved and cannot be marked implemented.
- Verify `MarkImplemented` requires a result-after-action note.
- Verify implementation audit rows use `TransitionType=IMPLEMENTED_EXTERNALLY` and `ExternalManualActionOnly=true`.
- Verify workflow audit rows always have `AdvisoryOnly=true` and `MachineControlAllowed=false`.
- Verify the AI Advisor Audit view shows the Step 8 workflow audit panel and does not imply the AI performed the external/manual implementation.

## 13. Step 9 controlled production expert pilot

- Verify `GET /ai-advisor/pilot/summary` returns `pilotPolicy`, `metrics`, `rates`, `calibration`, `rejectionReasons`, and `postActionKpiChanges`.
- Configure pilot scope with `Advisor:PilotProductIds` and `Advisor:PilotLineIds` before production pilot use.
- Verify reviewed recommendations count increases when recommendations are acknowledged, approved, rejected, commented on, or implemented externally.
- Verify false-positive tags (`false positive`, `noise`, `not a deviation`, `normal variation`) reduce the deviation precision estimate.
- Verify operator, QA, maintenance, and production-manager review coverage appears in the Step 9 pilot panel in Audit view.
- Verify accepted/rejected recommendations and rejection reasons are visible in pilot summary.
- Verify `AI_RecommendationOutcomes` records appear in `postActionKpiChanges` and outcome success rate.
- Verify `calibration.readyForBroaderRollout` remains false until configured review volume, deviation precision, root-cause usefulness, acceptance rate, outcome success, and expert-role coverage thresholds are met.
- Verify machine-control audit rows remain zero and no PLC, SCADA, HMI, recipe, machine-setting, or equipment-control integration is introduced.

## 14. Step 10 production release and governance

- Verify `GET /ai-advisor/readiness` returns `stage=Step 10 - production release governance gate`.
- Verify `GET /ai-advisor/readiness` includes `productionGovernanceSummary` and `productionGovernancePolicy`.
- Verify `GET /ai-advisor/governance/summary` returns sign-off state, build gate state, runbook/rollback state, monitoring metrics, and blocking reasons.
- Verify `Advisor:Enabled=false` by default in `backend/appsettings.json` and `.env.example`.
- Verify production release remains blocked when `ProductionEnablementApproved=false`.
- Verify production release remains blocked when any of Engineering, Production, QA, Safety, or IT/security sign-off is missing.
- Verify production release remains blocked when `ProductionRunbookApproved=false` or `ProductionRollbackPlanApproved=false`.
- Verify production release remains blocked when frontend or backend build verification flags are false.
- Verify monitoring tracks low-confidence recommendation rate, `NeedsMoreEvidence` rate, rejection rate, open data-quality issues, blocked workflow attempts, and machine-control audit rows.
- Verify machine-control audit rows must remain zero.
- Verify the AI Advisor Audit view shows the Step 10 release/governance panel and blocking reasons.
- Verify `docs/AI_ADVISOR_PRODUCTION_RUNBOOK.md` and `docs/AI_ADVISOR_PRODUCTION_ROLLBACK_PLAN.md` are reviewed by release owners before setting approval flags.
- Verify backend compile is run in an environment with .NET SDK 8 installed before setting `Advisor:ProductionBackendBuildVerified=true`.
- Verify frontend typecheck and production build pass before setting `Advisor:ProductionFrontendBuildVerified=true`.

## Environment and dough-temperature follow-up validation

- Verify `LineTelemetryEvents.AmbientTemperatureC` populates `AverageAmbientTemperature` in run snapshots and live windows.
- Verify `LineTelemetryEvents.AmbientHumidityPct` populates `AverageAmbientHumidity` in run snapshots and live windows.
- Verify P1/P2 `MeasurementEvents.DoughTemperatureC` populates `AverageDoughTemperature` in run snapshots and live windows.
- Verify missing ambient/humidity/dough-temperature values produce traceable data-quality issues, not invented evidence.
- Verify water temperature remains unavailable until a trusted source is added.

Current AI learning base: 10-minute P1-anchored cohorts. Legacy 20-minute analytics/reporting buckets may remain for historical dashboards, but AI learning and numeric recommendations must use the P1-anchored 10-minute flow model.
