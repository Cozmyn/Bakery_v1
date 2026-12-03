# AI Advisor data contract - production Step 1

This document defines the approved input inventory for the AI Advisor. The contract is intentionally conservative: fields that are not collected or not mapped into AI feature snapshots must be shown as limitations and must not be converted into root-cause claims.

## Step 1 production decision

The AI Advisor may use only the fields listed as `Available`, `Available when configured`, or `Derived` below. Anything listed as `Unavailable` or `Partially unavailable` must be treated as a limitation. Ambient temperature, ambient humidity, and P1/P2 dough temperature are available only when their source rows contain actual values.

The backend now exposes this same contract through:

- `GET /ai-advisor/readiness` as `dataContract`
- `GET /ai-advisor/data-contract`

This makes the contract visible to the frontend and to integration checks, instead of leaving it only in documentation.

## Approved AI input inventory

| Domain | Field group | Status | Source | Owner | AI usage | Limitation |
|---|---|---|---|---|---|---|
| Run | Run ID, product ID, run start/end, run status | Available | `Runs` | Production | Feature snapshots, run context, benchmark eligibility | Closed/completed runs are required for historical snapshots. |
| Product | Product code/name and tolerance context | Available | `Products`, `ProductTolerances` | QA / product technology | Benchmark grouping and quality-limit comparison | Missing or incorrect tolerances lower confidence and create data-quality issues. |
| Recipe | Current recipe ID/version | Available when configured | `ProductRecipes` | Process technology | Recipe-specific benchmark context | No recipe context means benchmark context falls back to product-level evidence. |
| Line | Line ID | Configured fallback | `Advisor:DefaultLineId` | Engineering | Line-specific grouping and reporting | Current implementation uses the configured default line ID until physical line identity is supplied by source events. |
| Shift | Shift code/name | Derived | `ShiftCalendars` | Production | Shift context and investigation grouping | Shift is resolved from UTC clock against configured shift calendars; plant-timezone configuration is still required for multi-timezone deployments. |
| Live windows | 5-minute window start/end, line status, products/hour | Available/derived | `AILiveWindowFeatures`, `LineTelemetryEvents` | Production / engineering | Deviation detection input | Missing live metrics create data-quality issues and block strong recommendations. |
| OEE | Availability, performance, quality, total | Derived | `OeeService` | Production excellence | Benchmarking and deviation evidence | OEE depends on completed source events and strict calculation mode. |
| Quality measurements | P1/P2/P3 dimensions, estimated product weight, and P1/P2 dough temperature | Available | `MeasurementEvents` | QA / process technology | Reject-rate, dimensional deviation, final-product quality, and dough-temperature evidence | Per-piece checkweigher data is not available; box weight must not be treated as per-piece weight. Dough temperature is used only when populated on P1/P2 measurement events. |
| Defects | Defect flag, type, confidence, image reference, timestamp | Available | `VisualDefectEvents` | QA / vision system owner | Defect-rate deviation and quality-defect hypotheses | Defect-to-batch linkage remains inferred unless direct batch linkage is added. |
| Downtime | Duration, reason code, area, planned/unplanned signal | Available/derived | `OperatorPrompts`, downtime reason configuration | Production | Downtime deviation and area hypotheses | Operator comments support investigation only; they do not prove root cause. |
| Packaging | Products per box, box weight, reject count/rate | Available | `PackagingLoadEvents`, `PackagingWeightEvents` | Packaging | Packaging deviation and packaging-check recommendations | Packaging machine fault codes are not integrated. |
| Process and environment telemetry | Proofer, oven zones, cooler/freezer temperatures, proofer time, ambient temperature, ambient humidity | Available when telemetry exists | `LineTelemetryEvents`, `Batches` | Engineering / process technology | Process-parameter and environment evidence for proofer, oven, cooling, freezing, and environment hypotheses | Missing telemetry downgrades confidence and prevents operational recommendations. Ambient values are used only when populated in telemetry rows. |
| Feedback | Accepted, rejected, implemented externally, closed, comments | Available | `AIRecommendationFeedback`, `AIRecommendationOutcomes` | Production managers | Template and threshold review | Implemented means a human-reported external/manual action only. |

## Explicitly unavailable or blocked input groups

| Domain | Field group | Status | Required before use | Prohibited claim |
|---|---|---|---|---|
| Material | Material lot, supplier lot, raw-material certificate data | Unavailable | Integrate material-lot traceability and score it as evidence | Do not claim a material lot or supplier caused a deviation. |
| Operator | Operator identity, crew/team identity | Unavailable | Integrate role-approved operator/crew fields with governance | Do not claim an individual operator or crew caused a deviation. |
| PLC/SCADA/HMI | Fault codes, alarms, control-state history, setpoint writes | Unavailable and out of control path | Integrate read-only fault/alarm history only; no write path | Do not claim a PLC, SCADA, HMI, or equipment fault caused a deviation without direct read-only evidence. |
| Checkweigher | Per-piece checkweigher weight | Unavailable | Integrate per-piece checkweigher events | Do not treat box/package weight as per-piece weight. |
| Packaging faults | Packaging machine fault code | Unavailable | Integrate read-only packaging fault history | Do not claim a packaging machine fault code caused a deviation. |
| Water temperature | Water temperature | Unavailable | Add trusted water-temperature source event or telemetry field | Do not use water temperature as evidence until actual values are collected. |
| Equipment state | Equipment health state, maintenance sensor state | Partially unavailable | Integrate read-only equipment-state events and maintenance-history mapping | Do not state equipment failure as a cause without direct evidence. |

## Ownership and approval

- Production owns run, shift, downtime, live operating context, and workflow decisions.
- QA owns quality measurements, tolerance limits, defects, and release/hold interpretation.
- Process technology owns recipe context and process-parameter interpretation.
- Engineering owns line identity, telemetry, equipment state, PLC/SCADA/HMI read-only integration, and the no-write safety boundary.
- Packaging owns packaging event interpretation.
- IT/security owns access control, audit retention, endpoint security, and integration approvals.

Production enablement requires sign-off from production, QA, engineering, process technology, and IT/security.

## Recommendation boundary

The AI Advisor may say:

- "evidence suggests"
- "possible contributor"
- "review/verify/check"
- "requires human approval"
- "not reliable enough for an operational suggestion"

The AI Advisor must not say or imply:

- "material lot caused"
- "operator caused"
- "PLC fault caused"
- "SCADA/HMI caused"
- "per-piece checkweigher evidence exists"
- "environment caused without direct ambient/humidity/dough-temperature evidence"
- "AI will automatically adjust"

## Current Step 1 correction

Follow-up update: ambient temperature and ambient humidity are now sourced from `LineTelemetryEvents` when `AmbientTemperatureC` and `AmbientHumidityPct` are populated. Dough temperature is now sourced from P1/P2 `MeasurementEvents` when `DoughTemperatureC` is populated. Water temperature remains unavailable until a trusted source is integrated.
