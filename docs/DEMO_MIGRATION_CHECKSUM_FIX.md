# Demo Migration Checksum Fix

## Problem

A previous demo package modified the already-applied baseline migration file:

```text
20260514_000001_baseline_schema.sql
```

The migration runner correctly rejected startup with:

```text
Migration checksum mismatch for '20260514_000001_baseline_schema'.
A migration file was changed after it had already been applied.
Create a new forward migration instead of editing applied SQL.
```

This is expected production-safe behavior. Applied migrations must remain immutable.

## Fix in this package

The baseline migration has been restored to its original content. The runtime schema additions required by the realistic demo seeder are now delivered only through a forward migration:

```text
20260514_000005_process_telemetry_columns.sql
```

That migration adds:

- `MeasurementEvents.DoughTemperatureC`
- `LineTelemetryEvents.AmbientTemperatureC`
- `LineTelemetryEvents.AmbientHumidityPct`

## How to recover an existing demo database

Do not delete the demo database volume just for this issue.

Run:

```powershell
docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml up -d --build
```

The migrator should now accept the original checksum for `000001` and apply the new forward migration `000005`.

## Rule

Never edit an applied migration. Always add a new forward migration.
