# AI Advisor environment and dough-temperature integration follow-up

This follow-up changes ambient temperature, ambient humidity, and dough temperature from reserved-only fields into real AI Advisor inputs.

## Source mapping

| AI field | Source | Rule |
|---|---|---|
| `AverageAmbientTemperature` | `LineTelemetryEvents.AmbientTemperatureC` | Average all populated telemetry values inside the run or live window. |
| `AverageAmbientHumidity` | `LineTelemetryEvents.AmbientHumidityPct` | Average all populated telemetry values inside the run or live window. |
| `AverageDoughTemperature` | `MeasurementEvents.DoughTemperatureC` where point is P1 or P2 | Average all populated P1/P2 dough-temperature values inside the run or live window. |
| `AverageWaterTemperature` | Not integrated | Remains unavailable until a trusted source is added. |

## Backend changes

- Added nullable `AmbientTemperatureC` and `AmbientHumidityPct` to `LineTelemetryEvent`.
- Added nullable `DoughTemperatureC` to `MeasurementEvent`.
- Added idempotent database upgrade SQL for existing deployments.
- Updated live-window construction to populate ambient temperature, ambient humidity, and P1/P2 dough temperature.
- Updated run-feature snapshots to populate the same fields for benchmark generation.
- Updated data-quality issues so missing environment/dough values are traceable instead of treated as permanently unavailable.
- Updated recommendation reliability gating so environment recommendations are blocked only when environment evidence is missing, not simply because the category is environment.

## Safety rule

The AI Advisor may use ambient temperature, ambient humidity, and dough temperature only when actual values are present in source records. It must not claim that the environment caused a deviation without direct populated evidence and human review.
