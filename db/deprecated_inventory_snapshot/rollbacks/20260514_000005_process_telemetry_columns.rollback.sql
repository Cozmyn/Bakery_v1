-- 20260514_000005_process_telemetry_columns.rollback.sql
-- Reference rollback only. Dropping telemetry columns can destroy captured process data.
-- Execute only after DBA approval and a verified backup.

-- ALTER TABLE IF EXISTS "LineTelemetryEvents" DROP COLUMN IF EXISTS "AmbientHumidityPct";
-- ALTER TABLE IF EXISTS "LineTelemetryEvents" DROP COLUMN IF EXISTS "AmbientTemperatureC";
-- ALTER TABLE IF EXISTS "MeasurementEvents" DROP COLUMN IF EXISTS "DoughTemperatureC";
