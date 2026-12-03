-- Phase 4 TimescaleDB validation.
-- Run after migration 20260518_000018_timescaledb_hypertables.sql.

SELECT now() AS checked_at_utc;

SELECT extname, extversion
FROM pg_extension
WHERE extname = 'timescaledb';

SELECT hypertable_schema, hypertable_name, num_dimensions, num_chunks, compression_enabled
FROM timescaledb_information.hypertables
WHERE hypertable_schema = 'public'
  AND hypertable_name IN (
    'MeasurementEvents',
    'VisualDefectEvents',
    'EncoderEvents',
    'OperatorEvents',
    'LineTelemetryEvents',
    'PackagingLoadEvents',
    'PackagingWeightEvents',
    'AnalyticsBuckets20'
  )
ORDER BY hypertable_name;

SELECT
  expected.table_name,
  CASE WHEN h.hypertable_name IS NULL THEN 'MISSING' ELSE 'OK' END AS hypertable_status
FROM (VALUES
  ('MeasurementEvents'),
  ('VisualDefectEvents'),
  ('EncoderEvents'),
  ('OperatorEvents'),
  ('LineTelemetryEvents'),
  ('PackagingLoadEvents'),
  ('PackagingWeightEvents'),
  ('AnalyticsBuckets20')
) AS expected(table_name)
LEFT JOIN timescaledb_information.hypertables h
  ON h.hypertable_schema = 'public'
 AND h.hypertable_name = expected.table_name
ORDER BY expected.table_name;

SELECT "TableName", "Action", max("AppliedAtUtc") AS last_applied_utc, count(*) AS entries
FROM "TimescaleMigrationAudit"
GROUP BY "TableName", "Action"
ORDER BY "TableName", "Action";
