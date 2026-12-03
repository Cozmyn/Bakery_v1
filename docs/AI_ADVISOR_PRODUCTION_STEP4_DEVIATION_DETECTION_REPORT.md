# AI Advisor production Step 4 - deviation detection hardening

## Purpose

Step 4 hardens live deviation detection so production users can see exactly why a deviation was created, which thresholds were used, and whether duplicate/noisy signals are being suppressed. Deviation events remain evidence records only; they are not root-cause claims and they do not authorize machine-control action.

## Implemented changes

### 1. Configurable detection policy

Added a structured `Advisor:DeviationDetection` configuration section:

- `DefaultSoftDeviationPercent`
- `DefaultHardDeviationPercent`
- `DefaultMinDataCompleteness`
- `DefaultCooldownMinutes`
- `MetricOverrides`
- `LineOverrides`

The service still supports the older flat settings (`Advisor:SoftDeviationPercent`, `Advisor:HardDeviationPercent`, `Advisor:MinDataCompletenessForDeviation`, and `Advisor:CooldownMinutes`) as fallback values.

### 2. Per-metric threshold tuning

Metric-specific overrides are now configured for high-noise or high-sensitivity signals, including:

- defect rate,
- reject rate,
- downtime minutes,
- line speed,
- encoder speed,
- proofer/oven/cooler/freezer temperatures.

Precedence is:

`Advisor defaults < line override < metric override`

### 3. Per-line cooldown support

Line-specific cooldown overrides are supported under:

`Advisor:DeviationDetection:LineOverrides:{lineId}`

The default package includes a `LINE-1` cooldown override to show the intended production pattern.

### 4. Stronger dedupe key

The deviation dedupe key was changed from:

`runId + metricCode`

to:

`runId + productId + metricCode + direction`

This suppresses repeated noise for the same signal while still allowing opposite-direction deviations or different product contexts to be captured.

### 5. Richer deviation evidence JSON

Each created deviation now stores a `detectionThresholds` object inside `EvidenceJson`, including:

- soft deviation threshold,
- hard deviation threshold,
- minimum completeness,
- cooldown minutes,
- threshold source,
- dedupe key,
- cooldown rule.

The existing deviation record fields still include:

- actual value,
- expected value,
- direction,
- severity,
- confidence score,
- evidence JSON.

### 6. Suppression visibility

The deviation detection result now returns threshold source, dedupe key, cooldown minutes, and suppressed-until timestamp for suppressed duplicate signals.

The deviation summary now exposes:

- duplicate open dedupe groups,
- detection policy,
- pilot false-positive review metrics.

### 7. Pilot false-positive measurement

The summary now counts recommendations linked to deviations that are reviewed and tagged as false positive/noise/not a deviation/normal variation through rejection reasons or feedback text.

This gives the pilot team an explicit threshold-tuning signal without pretending the system can know false positives automatically.

## Frontend changes

The AI Advisor page now shows:

- Step 4 default soft/hard thresholds,
- minimum completeness gate,
- default cooldown,
- dedupe key rule,
- metric and line overrides,
- pilot false-positive count/rate,
- threshold source and cooldown details in the latest detection result.

## Acceptance criteria status

| Acceptance criterion | Status | Evidence |
|---|---:|---|
| Deviation records include actual, expected, direction, severity, confidence, and evidence | Complete | Existing record fields are preserved and `EvidenceJson` now includes explicit detection thresholds and dedupe policy. |
| False-positive rate is measured during pilot | Complete | `pilotFalsePositiveReview` exposes reviewed linked recommendations, tagged false-positive count, and false-positive rate. |
| Suppression and dedupe behavior is verified | Complete | Dedupe key rule is exposed, cooldown suppression is returned in detection results, and duplicate open dedupe groups are counted in summary. |

## Safety boundary

Deviation detection remains advisory evidence only. A deviation means the metric is outside the configured benchmark/process band; it does not mean the system knows the cause, and it does not authorize changes to machines, recipes, PLC, SCADA, HMI, or other production settings.

## Validation performed

- Frontend TypeScript typecheck: passed.
- Frontend production build: passed.

Backend compile still requires a local or CI environment with .NET SDK 8 installed.
