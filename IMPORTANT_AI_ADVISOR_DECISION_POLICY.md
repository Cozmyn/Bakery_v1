# IMPORTANT - AI Advisor Decision Policy (Do Not Change Without Process Approval)

This project uses the accepted 10-minute P1-anchored count/flow bakery line model. Do not re-introduce VIS/P3 per-bread identity logic or packaging time-window matching as the primary model.

## Operating goal

Minimize total production loss while never allowing underweight boxes. The AI Advisor is advisory-only and must not change PLC, SCADA, HMI, recipes, machine settings, speed, temperature, proofing time, or packaging settings.

## Base unit

Every decision starts from a 10-minute P1-anchored cohort. P2 is strict one-to-one with P1. VIS/VIES is the same cohort by count/time, with order shuffle accepted. P3 is the downstream count after VIS and manual sorting. Packaging is derived from P3Count and ProductsPerBox in masterdata.

## Decision priority

1. Never allow underweight boxes. A box below minimum can mean full-box loss.
2. Keep P3 dimensions inside masterdata min/max. Use length, width, height, and volume. Do not rely on estimated weight because density can be wrong.
3. Keep P1/P2 dimensions uniform across row, side, lane, and position. Middle/side or left/right differences create packaging weight variation.
4. Reduce VIS-to-P3 manual sorting loss. Packaging cannot recover products removed before P3.
5. Reduce VIS/VIES defect rate.
6. Reduce packaging giveaway only after dimensional stability and underweight safety are acceptable.

## Blocking rule

Do not recommend lowering packaging target if any of these are dominant: underweight risk, P3 dimensional non-compliance, P1/P2 dimensional imbalance, high VIS-to-P3 manual sort loss, or elevated VIS defect rate.

## Required output

For each cohort, AI must identify the dominant problem and explain why that problem has priority. If packaging optimization is blocked, the response must say which upstream issue must be fixed first.

## Process and environment context

The AI must include process/environment telemetry in the 10-minute P1-anchored cohort evidence when actual values are present: proofer temperature/time, line speed, products/hour telemetry, oven zone temperatures, cooler/freezer temperatures, ambient temperature, ambient humidity, and P1/P2 dough temperature. If future trusted sources add proofer humidity or other process inputs, they must follow the same rule.

Process telemetry is not automatic root-cause proof. It can only become a decision-priority issue when out-of-range readings coincide with observed loss or variation in the same cohort. Missing telemetry must lower confidence and must not be used as a causal explanation.

## Stage-specific process context rule

AI Advisor must use the physical process map:

- Proofer is between P1 and P2; use proofer temperature/humidity/time and dough temperature to explain P2 dimensional growth or P1/P2 row-lane imbalance when out of range.
- Oven is between P2 and VIS; use oven zones to explain VIS/VIES defects or bake-quality signals when out of range.
- Cooler/freezer are after VIS and before P3; use them to explain P3 dimensional compliance/stabilization when out of range.
- Packaging is count-based from P3Count / ProductsPerBox and must not be used to invent upstream causes.

Process telemetry is candidate root-cause evidence only when it is real, out of range, stage-aligned, and coincides with observed loss or dimensional variation.

Current AI learning base: 10-minute P1-anchored cohorts. Legacy 20-minute analytics/reporting buckets may remain for historical dashboards, but AI learning and numeric recommendations must use the P1-anchored 10-minute flow model.
