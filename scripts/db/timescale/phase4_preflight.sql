-- Phase 4 TimescaleDB preflight.
-- Run before applying migration 20260518_000018_timescaledb_hypertables.sql.
-- Example:
--   psql "$DATABASE_URL" -f scripts/db/timescale/phase4_preflight.sql

SELECT now() AS checked_at_utc;

SELECT extname, extversion
FROM pg_extension
WHERE extname IN ('timescaledb', 'uuid-ossp')
ORDER BY extname;

SELECT
  table_name,
  pg_size_pretty(pg_total_relation_size(format('public.%I', table_name)::regclass)) AS total_size,
  (SELECT count(*) FROM pg_inherits WHERE inhparent = format('public.%I', table_name)::regclass) AS partition_count
FROM (VALUES
  ('MeasurementEvents'),
  ('VisualDefectEvents'),
  ('EncoderEvents'),
  ('OperatorEvents'),
  ('LineTelemetryEvents'),
  ('PackagingLoadEvents'),
  ('PackagingWeightEvents'),
  ('AnalyticsBuckets20')
) AS t(table_name)
WHERE to_regclass(format('public.%I', table_name)) IS NOT NULL
ORDER BY table_name;

SELECT
  schemaname,
  relname AS table_or_partition,
  n_live_tup AS estimated_rows,
  n_dead_tup AS estimated_dead_rows,
  last_vacuum,
  last_autovacuum,
  last_analyze,
  last_autoanalyze
FROM pg_stat_user_tables
WHERE relname IN (
  'MeasurementEvents',
  'VisualDefectEvents',
  'EncoderEvents',
  'OperatorEvents',
  'LineTelemetryEvents',
  'PackagingLoadEvents',
  'PackagingWeightEvents',
  'AnalyticsBuckets20'
)
OR relname LIKE 'MeasurementEvents_y%'
OR relname LIKE 'VisualDefectEvents_y%'
OR relname LIKE 'EncoderEvents_y%'
OR relname LIKE 'OperatorEvents_y%'
ORDER BY relname;
