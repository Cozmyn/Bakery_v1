# IMPORTANT - Process & Environment Context Guardrail

This project must integrate process and environment telemetry into every 10-minute P1-anchored AI cohort review, but it must not treat telemetry as automatic proof of root cause.

## Sources to include when actual values exist

- `LineTelemetryEvents.ProoferTemperatureC`
- `LineTelemetryEvents.ProoferTimeMinutes`
- `LineTelemetryEvents.LineSpeedMps`
- `LineTelemetryEvents.ProductsPerHour`
- `LineTelemetryEvents.OvenZone1TemperatureC` through `OvenZone4TemperatureC`
- `LineTelemetryEvents.CoolerTemperatureC`
- `LineTelemetryEvents.FreezerTemperatureC`
- `LineTelemetryEvents.AmbientTemperatureC`
- `LineTelemetryEvents.AmbientHumidityPct`
- `MeasurementEvents.DoughTemperatureC` at P1/P2

If a future trusted source adds proofer humidity, water temperature, mixer energy, dough rest time, or other process inputs, add them to the same process-context rule. Do not invent them when values are not present.

## Rule for AI interpretation

Process factors can influence productivity, VIS defects, P3 dimensional compliance, manual sorting loss, and packaging variation. They must be integrated into the cohort evidence, but they only become a candidate root cause when both conditions are true:

1. actual telemetry exists and is outside configured product/process limits, and
2. the same 10-minute P1-anchored cohort has real observed loss or variation, such as dimensional imbalance, P3 out-of-spec, high VIS defects, VIS-to-P3 manual sort loss, underweight boxes, or abnormal packaging giveaway.

Telemetry by itself is context, not proof. The AI must say when telemetry is missing and must not claim proofer, oven, ambient, humidity, line speed, or dough-temperature causality without actual readings.

## Priority interaction

The existing decision priority still applies:

1. underweight box risk,
2. P3 dimensional compliance,
3. process/environment telemetry only when out-of-range and aligned with observed loss,
4. P1/P2 dimensional uniformity,
5. VIS-to-P3 manual sorting loss,
6. VIS/VIES defect rate,
7. packaging giveaway.

Do not lower packaging target just because boxes are overweight if process telemetry is out of range and coincides with upstream dimensional, defect, or sorting loss.

## Advisory-only boundary

This feature only adds evidence and explanations. It must not write PLC, SCADA, HMI, recipes, machine settings, oven settings, proofer settings, humidity settings, speed, or packaging settings.

## Stage-specific process context rule

AI Advisor must use the physical process map:

- Proofer is between P1 and P2; use proofer temperature/humidity/time and dough temperature to explain P2 dimensional growth or P1/P2 row-lane imbalance when out of range.
- Oven is between P2 and VIS; use oven zones to explain VIS/VIES defects or bake-quality signals when out of range.
- Cooler/freezer are after VIS and before P3; use them to explain P3 dimensional compliance/stabilization when out of range.
- Packaging is count-based from P3Count / ProductsPerBox and must not be used to invent upstream causes.

Process telemetry is candidate root-cause evidence only when it is real, out of range, stage-aligned, and coincides with observed loss or dimensional variation.

Current AI learning base: 10-minute P1-anchored cohorts. Legacy 20-minute analytics/reporting buckets may remain for historical dashboards, but AI learning and numeric recommendations must use the P1-anchored 10-minute flow model.
