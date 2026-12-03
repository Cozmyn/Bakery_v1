# AI Llama Reasoning Layer

The Bakery AI Advisor uses Llama as a constrained reasoning and explanation layer on top of deterministic industrial calculations.

## Safety boundary

The Advisor is advisory-only. Llama cannot write to PLC, SCADA, HMI, recipes, machine settings, line speed, proofer settings, oven settings, cooler/freezer settings, packaging settings, or production-control systems. Every recommendation requires human review and approval.

Llama must not calculate counts, OEE, giveaway, underweight risk, manual sort loss, P3 travel windows, dimensions, baselines, sensitivity, confidence, or productivity from raw data. These values are produced by backend services and stored in structured feature-vector tables.

## Physical model

The line model remains fixed:

`P1 -> Proofer -> P2 -> Oven -> VIS/VIES -> Manual Sorting -> Cooler/Freezer -> P3 -> Packaging`

Current learning uses 10-minute cohorts anchored at P1 only. P2 is strict one-to-one by product sequence. VIS/VIES is count/time aligned with shuffled order allowed. P3 uses VIS timestamps plus encoder-speed travel integration. Packaging is derived from P3Count and ProductsPerBox, not an arbitrary time window and not bread-to-box identity.

## Deterministic pipeline

Raw production data flows through:

1. 10-minute P1 cohort builder.
2. P1/P2 product-level matching.
3. Row/position feature vectors.
4. Minute process feature vectors.
5. Stage feature vectors.
6. OEE/loss calculation.
7. Comparable historical cohort search.
8. Sensitivity/effect-size engine.
9. Numeric recommendation solver.
10. What-if simulation.
11. Llama reasoning over compact evidence packets.
12. Human approval and verification over following cohorts.

## Llama configuration

The `Llama` configuration section supports local and internal HTTP deployments:

- `Enabled`
- `Provider`: `Ollama`, `llama.cpp`, or internal HTTP endpoint
- `Endpoint`
- `Model`
- `MaxContextTokens`
- `Temperature`
- `TopP`
- `TimeoutSeconds`
- `MaxEvidenceCohorts`
- `ReasoningMode`
- `RequireDeterministicEvidenceOnly`
- `StoreReasoningTrace`
- `FallbackToDeterministicOnly`

Defaults keep Llama disabled and deterministic fallback enabled.

## Evidence packet

Llama receives a compact structured packet containing:

- current cohort feature vector;
- row/position feature vectors;
- process-stage summary;
- comparable historical cohort summaries;
- sensitivity models;
- numeric recommendation candidate;
- simulation results;
- safety gates;
- missing evidence flags.

Llama does not query the database directly.

## Output validation

Llama output must include:

- dominant issue;
- root-cause hypotheses;
- recommended action;
- numeric adjustments;
- expected impact;
- confidence;
- success probability;
- risk if applied;
- risk if not applied;
- verification plan;
- required human approval;
- reasons for blocking action;
- missing evidence;
- operator summary;
- engineer audit summary.

Output is rejected and deterministic fallback is used if it invents unsupported numeric adjustments, recommends automatic control, ignores underweight/P3 safety gates, proposes packaging target reduction under unsafe upstream conditions, or fails schema validation.

## Persistence and BI

Reasoning traces are stored in `AI_LlamaReasoningTraces`. Recommendation outcome verification is stored in `AI_RecommendationOutcomeVerification`. BI views expose reasoning quality, fallback/rejection status, recommendation outcomes, and cohort losses.
