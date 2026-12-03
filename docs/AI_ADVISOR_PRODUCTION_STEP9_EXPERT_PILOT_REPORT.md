# AI Advisor production Step 9 - controlled production expert pilot

## Objective

Step 9 converts the AI Advisor from an internally validated decision-support feature into a controlled production pilot process. The goal is to compare AI suggestions against expert human decisions before any broader rollout.

The pilot remains advisory-only. It does not introduce PLC, SCADA, HMI, recipe, machine-setting, or equipment-control integration.

## Implemented changes

### Backend pilot summary service

Added `AIAdvisorPilotService`.

The service summarizes pilot evidence from existing AI Advisor records:

- AI recommendations
- deviation-linked recommendations
- recommendation feedback
- workflow audit transitions
- human-reported external/manual implementation records
- post-action KPI outcome records
- false-positive rejection/comment tags
- expert review role coverage

The service does not create recommendations and does not control production equipment.

### New endpoint

Added:

```text
GET /ai-advisor/pilot/summary
```

The readiness endpoint now also returns:

```text
pilotSummary
pilotPolicy
```

### Pilot policy configuration

Added configurable Step 9 policy values:

```json
"PilotProductIds": "",
"PilotLineIds": "LINE-1",
"PilotReviewWindowDays": 30,
"PilotMinimumReviewedRecommendations": 20,
"PilotMinimumDeviationPrecision": 0.75,
"PilotMinimumRootCauseUsefulness": 0.60,
"PilotMinimumAcceptanceRate": 0.50,
"PilotMinimumOutcomeSuccessRate": 0.60,
"PilotRequiredExpertRoles": "Operator,QA,Maintenance,ProductionManager",
"PilotCalibrationRequiredBeforeRollout": true
```

Empty product scope means all products are included until a controlled product list is configured. Empty line scope means all lines are included until a controlled line list is configured.

### Frontend visibility

Added a **Step 9 controlled expert pilot** panel to the AI Advisor Audit view.

The panel shows:

- pilot recommendation count
- reviewed recommendation count
- expert-reviewed recommendation count
- deviation precision estimate
- root-cause usefulness rate
- acceptance rate
- post-action outcome success rate
- false-positive tags
- operator, QA, maintenance, and production-manager review coverage
- calibration reasons
- rejection reason summary
- post-action KPI deltas
- machine-control audit row count

## Pilot measurement rules

### Deviation precision estimate

Estimated from reviewed recommendations and false-positive tags.

False-positive tags include:

- `false positive`
- `false-positive`
- `noise`
- `not a deviation`
- `normal variation`

### Root-cause usefulness rate

Estimated from expert-reviewed recommendations that were accepted or approved.

Expert review is inferred from feedback/workflow text that references roles such as:

- operator
- supervisor
- QA / quality
- maintenance
- technician
- engineering
- production manager
- expert

### Acceptance rate

Estimated from accepted feedback, approved workflow transitions, implemented workflow transitions, and approved/implemented recommendation statuses.

### Outcome success rate

Estimated from `AI_RecommendationOutcomes.Successful` records.

## Calibration gate

The pilot is not ready for broad rollout until all configured conditions are met:

- minimum reviewed recommendation volume
- minimum deviation precision
- minimum root-cause usefulness
- minimum acceptance rate
- minimum post-action outcome success rate
- required expert-role coverage
- zero machine-control audit rows

If any condition fails, `pilotSummary.calibration.calibrationRequired=true` and `pilotSummary.calibration.calibrationReasons` explains what must be improved.

## Acceptance criteria mapping

| Step 9 acceptance criterion | Implementation |
|---|---|
| Track precision of deviations | `pilotSummary.rates.deviationPrecisionEstimate` uses reviewed recommendations minus false-positive tagged recommendations. |
| Track usefulness of root causes | `pilotSummary.rates.rootCauseUsefulnessRate` uses expert-reviewed and accepted recommendations. |
| Track acceptance/rejection reasons | `pilotSummary.metrics.acceptedRecommendations`, `rejectedRecommendations`, and `rejectionReasons`. |
| Track post-action KPI changes | `postActionKpiChanges` summarizes `AI_RecommendationOutcomes`. |
| Calibrate thresholds before broad rollout | `calibrationReasons` and `thresholdReviewRule` block broad rollout until gates pass. |
| No machine-control integration is introduced | `MachineControlIntegrationAllowed=false`; audit rows with machine control are counted and treated as calibration blockers. |

## Recommended pilot workflow

1. Configure pilot scope using `Advisor:PilotProductIds` and `Advisor:PilotLineIds`.
2. Run the advisor manually or under approved pilot monitoring for selected products/lines only.
3. Ask operators/supervisors to acknowledge or reject recommendations and tag normal variation/noise.
4. Ask QA to validate quality evidence and defect-related hypotheses.
5. Ask maintenance/engineering to validate equipment/process-context hypotheses only when direct evidence exists.
6. Ask production managers to approve, reject, or mark external/manual implementation with result notes.
7. Record follow-up KPI outcomes in `AI_RecommendationOutcomes`.
8. Review `GET /ai-advisor/pilot/summary` before broad rollout.
9. Tune deviation thresholds, benchmark gates, root-cause scoring, and recommendation templates before expanding scope.

## Safety boundary

The pilot compares AI suggestions with expert decisions and measured outcomes only. It does not add autonomous action, machine writes, recipe changes, PLC/SCADA/HMI writes, or automatic setpoint changes.
