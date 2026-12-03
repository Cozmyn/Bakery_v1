# Step 4 - Operator-grade UI hardening

## Scope
This step addresses UI/operator workflow risks from the external review:
- raw JSON blocks were developer-friendly but not suitable for factory-floor use;
- trust was displayed as a number/pill without operator guidance;
- packaging inferred matching needed stronger disclosure;
- row/lane balance needed structured interpretation;
- no-advice messages mixed Romanian and English;
- advice evidence should show structured current/suggestion/expected/delta panels.

## Changes
- Replaced primary raw JSON display with structured panels for:
  - row/lane balance;
  - P3 -> packaging matching;
  - benchmark comparison;
  - prediction readiness;
  - current/suggestion/expected/delta advice fields.
- Kept JSON available only behind expandable `Audit JSON` details for engineering/audit use.
- Added visual TrustMeter with operator action labels:
  - high trust;
  - medium trust;
  - low trust;
  - very low trust.
- Added explicit warning for inferred/partial P3 -> packaging matching.
- Added row/lane limited-position warning when fewer than 3 positions are present.
- Converted touched no-advice/operator strings to English.
- Clarified that `Create fine-tuning advice` does not refresh evidence implicitly; operators should use `Refresh matured cohorts` first if downstream data may have arrived.
- Added UI helper tests for trust labels, row balance summary, packaging matching disclosure, and English no-advice text.

## Files changed
- `frontend/src/pages/aiAdvisor.tsx`
- `frontend/src/pages/aiAdvisor.uiHelpers.mjs`
- `frontend/src/pages/aiAdvisor.ui.test.mjs`
- `STEP4_OPERATOR_GRADE_UI_NOTES.md`

## Validation performed
- `npm install` OK
- `npm run typecheck` OK
- `npm run build` OK
- `npm run test:ci` OK, 11 tests passed

## Backend validation
Backend was not executed in this environment because the .NET SDK is not installed (`dotnet_missing`).
