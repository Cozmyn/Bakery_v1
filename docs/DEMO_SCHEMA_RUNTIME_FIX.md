# Demo schema runtime fix

## Symptom

The backend can build, migrations 000001-000004 apply, but the backend crashes while seeding realistic demo data:

```text
Npgsql.PostgresException: 42703: column "AmbientHumidityPct" of relation "LineTelemetryEvents" does not exist
```

## Cause

The realistic demo seeder writes process/environment telemetry:

- `LineTelemetryEvents.AmbientTemperatureC`
- `LineTelemetryEvents.AmbientHumidityPct`
- `MeasurementEvents.DoughTemperatureC`

The C# model already has these fields, but the baseline SQL migration did not create them.

## Fix

Migration `20260514_000005_process_telemetry_columns.sql` adds the missing columns idempotently. It repairs existing demo databases that already applied migrations 000001-000004.

For fresh databases, the baseline schema and legacy `db/init/010_schema.sql` were also updated so the schema is correct from the start.

## How to apply on an existing demo volume

Do not delete volumes. Rebuild and run again:

```powershell
docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml up -d --build
```

The `db-migrator` service will apply migration 000005, then the backend should seed demo history successfully.

If the backend remains unhealthy, inspect logs:

```powershell
docker compose -p bakery_demo -f docker-compose.demo.yml logs --tail=300 backend
docker compose -p bakery_demo -f docker-compose.demo.yml logs --tail=200 db-migrator
```
