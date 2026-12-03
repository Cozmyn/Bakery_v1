-- 20260514_000005_process_telemetry_columns.sql
-- Demo/runtime schema compatibility fix.
-- The Step 10 model and realistic demo seeder write dough temperature and ambient
-- telemetry values, but the baseline SQL schema did not create those columns.
-- This migration is intentionally idempotent so it can repair an existing demo
-- database that already has migrations 000001-000004 applied.

ALTER TABLE IF EXISTS "MeasurementEvents"
  ADD COLUMN IF NOT EXISTS "DoughTemperatureC" numeric NULL;

ALTER TABLE IF EXISTS "LineTelemetryEvents"
  ADD COLUMN IF NOT EXISTS "AmbientTemperatureC" numeric NULL;

ALTER TABLE IF EXISTS "LineTelemetryEvents"
  ADD COLUMN IF NOT EXISTS "AmbientHumidityPct" numeric NULL;
