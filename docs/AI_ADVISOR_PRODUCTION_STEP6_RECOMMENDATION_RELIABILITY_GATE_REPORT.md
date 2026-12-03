# AI Advisor production Step 6 - recommendation reliability gate

## Purpose

Step 6 strengthens recommendation generation so deterministic advisory text is created only after a structured reliability assessment. The AI Advisor remains decision-support only. It does not control production equipment, recipes, PLCs, SCADA, HMIs, or machine settings.

## Implemented changes

### Backend reliability assessment

`AIRecommendationService` now applies a recommendation reliability gate before final advisory text is stored. The gate evaluates:

- combined recommendation confidence,
- deviation confidence,
- top root-cause candidate confidence,
- evidence item count,
- missing actual values,
- missing expected or benchmark values,
- missing deviation percentage,
- benchmark quality gate status,
- unavailable evidence domains,
- action risk level.

### Configurable thresholds

The following settings were added under `Advisor`:

```json
{
  "MinConfidenceForRecommendation": 0.45,
  "MinActionableConfidence": 0.60,
  "MinEvidenceItemsForRecommendation": 6,
  "BlockMissingActualOrBenchmarkValues": true,
  "BlockUnavailableEvidenceDomains": true,
  "RequireHumanReviewForMediumRiskActions": true
}
```

### Reliability statuses

Each generated recommendation now exposes a structured reliability status:

- `NeedsMoreEvidence` - evidence is too weak, incomplete, missing, or unsupported. The item is inspect-only and cannot be approved as operational advice.
- `HumanReviewRequired` - evidence passes the minimum gate, but confidence or action risk requires explicit human review before approval and implementation recording.
- `ActionableWithHumanApproval` - evidence passes the reliability gate. The item remains advisory-only and human-only.

### Evidence and structured actions

Recommendation `EvidenceJson` now includes:

- `reliabilityStatus`,
- `reliabilityAssessment`,
- `requiresMoreEvidence`,
- reliability gate reasons,
- missing values,
- unavailable evidence domains,
- benchmark gate status,
- deviation and root-cause evidence.

`StructuredActionsJson` now includes:

- `approvalAllowed`,
- `safeToSuggest`,
- `humanOnly=true`,
- `machineControlAllowed=false`,
- `noAutomaticSettingChange=true`,
- reliability limitations.

### Workflow protection

`AIRecommendationWorkflowService` now blocks approval and implemented-state recording for any recommendation with `reliabilityStatus=NeedsMoreEvidence`, `requiresMoreEvidence=true`, or `approvalAllowed=false` in stored evidence.

These items can still be acknowledged, rejected, commented on, or closed.

### Frontend visibility

The AI Advisor page now shows:

- recommendation reliability gate thresholds,
- count of `NeedsMoreEvidence` recommendations,
- count of `HumanReviewRequired` recommendations,
- count of `ActionableWithHumanApproval` recommendations,
- reliability status labels in the recommendation table,
- reliability status labels in the latest generation result,
- disabled approval/implemented buttons for `NeedsMoreEvidence` rows.

## Acceptance criteria

| Criterion | Result |
|---|---|
| Weak evidence becomes `NeedsMoreEvidence` inspect-only guidance | Complete |
| `NeedsMoreEvidence` cannot be approved as operational advice | Complete |
| Actionable recommendations show `ActionableWithHumanApproval` or `HumanReviewRequired` | Complete |

## Validation performed in this environment

Passed:

- Frontend TypeScript typecheck.
- Frontend production build.
- `backend/appsettings.json` JSON validation.

Not run:

- Backend compile, because the review environment does not have the .NET SDK installed.
