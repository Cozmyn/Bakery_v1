# AI Advisor production Step 1 report - data contract and ownership

## Objective

Confirm the production AI input contract before broad rollout. The goal is to make unavailable data explicit so the AI Advisor cannot invent unsupported material-lot, operator, PLC, SCADA, HMI, equipment-state, checkweigher, packaging-fault, or environmental root causes.

## What changed

1. Added a backend data-contract policy object to `AIAdvisorController`.
2. Added `GET /ai-advisor/data-contract` for direct inspection of approved, derived, and unavailable AI inputs.
3. Added `dataContract` to `GET /ai-advisor/readiness` so the UI and validation checks see the same contract.
4. Updated the AI Advisor page with a Step 1 data-contract and ownership panel.
5. Rewrote `docs/AI_ADVISOR_DATA_CONTRACT.md` as a production data contract with owners, sources, usage, limitations, and prohibited claims.
6. Initial review corrected environmental data status from available to schema-reserved/not-integrated because the snapshot and live-window services then set those fields to `null`. Follow-up integration now makes ambient temperature, ambient humidity, and P1/P2 dough temperature available when source records populate those values. Water temperature remains unavailable.

## Step 1 findings

### Confirmed usable input groups

- Run context
- Product and tolerance context
- Recipe context when configured
- Configured line identity fallback
- Derived shift context
- Live windows
- OEE
- Quality measurements
- Vision defects
- Downtime signals
- Packaging signals
- Process and environment telemetry when source values exist
- Human workflow feedback

### Explicit limitations

The following must remain limitations and must not become root-cause claims until integrated and scored as direct evidence:

- Material lot and supplier lot
- Operator identity and crew/team identity
- PLC, SCADA, and HMI fault/alarm/control-state data
- Per-piece checkweigher data
- Packaging machine fault codes
- Water temperature
- Equipment health state

## Acceptance criteria status

| Acceptance criterion | Status | Evidence |
|---|---|---|
| AI input inventory is approved | Ready for review | Inventory is now in docs and backend readiness/data-contract responses. |
| Unavailable fields are documented as limitations | Passed | Unavailable fields are listed with prohibited claims. |
| Material-lot, operator-specific, PLC fault-code, and equipment-state data are either integrated or explicitly unavailable | Passed | These are marked unavailable or partially unavailable and blocked from claims. |

## Validation performed

- Frontend TypeScript typecheck: passed.
- Frontend production build: passed.
- Backend compile: not executed in this environment because the .NET SDK is not installed.

## Recommendation before Step 2

Approve this Step 1 change before moving to benchmark quality gates. Step 2 should use this data contract to prevent low-quality or unavailable input groups from producing actionable benchmarks or recommendations.
