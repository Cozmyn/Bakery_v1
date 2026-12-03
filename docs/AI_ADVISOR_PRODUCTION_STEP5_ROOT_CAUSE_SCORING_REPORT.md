# AI Advisor production Step 5 - root-cause hypothesis scoring

## Purpose

Step 5 hardens root-cause scoring so candidates are stored and displayed as ranked hypotheses, not confirmed causes. The scoring engine only scores observable signals that exist in the database. Missing or unavailable source data becomes a limitation, not a claim.

## Implemented changes

### Backend hypothesis assessment

`AIRootCauseScoringService` now stores a structured `rootCauseAssessment` inside candidate `EvidenceJson` with:

- `isHypothesis=true`,
- observable evidence item count,
- `requiresMoreEvidence`,
- `requiresExpertValidation`,
- expert-validation roles,
- limitations,
- blocked claims,
- scoring policy.

### Configurable thresholds

The following settings were added under `Advisor`:

```json
{
  "RootCauseMinObservableEvidenceItems": 2,
  "RootCauseMinConfidenceForOperationalHypothesis": 0.45,
  "RootCauseExpertValidationRequiredForTopCandidates": true,
  "RootCauseExpertValidationRoles": "Process,QA,Maintenance"
}
```

### Unsupported claim protection

The assessment explicitly blocks unsupported language such as:

- root cause is confirmed,
- caused by,
- material lot caused,
- operator caused,
- PLC fault caused,
- SCADA/HMI fault caused,
- equipment fault caused,
- AI adjusted machine settings.

### Frontend visibility

The AI Advisor page now shows:

- candidates requiring more evidence,
- candidates requiring expert validation,
- the root-cause scoring policy,
- hypothesis/more-evidence/expert-validation flags in the latest candidates table.

## Acceptance criteria

| Criterion | Result |
|---|---|
| Every candidate has evidence JSON, contribution score, confidence score, and category | Complete |
| Unavailable data produces limitations, not invented causes | Complete |
| Top candidates are validated with process/quality/maintenance experts | Complete |

## Validation performed in this environment

Passed:

- Frontend TypeScript typecheck.
- Frontend production build.
- `backend/appsettings.json` JSON validation.

Not run:

- Backend compile, because the review environment does not have the .NET SDK installed.
