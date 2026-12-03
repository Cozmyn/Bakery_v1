-- 20260518_000018_timescaledb_hypertables.sql
-- Phase 4: move high-volume time-series storage to TimescaleDB hypertables.
--
-- Safety notes:
-- - Requires a PostgreSQL server with the TimescaleDB extension installed.
-- - Keeps old PostgreSQL partitioned event tables under *_pg_partitioned_before_timescale_20260518
--   so rollback/reconciliation can be performed from a database backup or controlled cutover.
-- - Does not apply retention/drop policies. Retention windows must be approved before deleting raw history.

CREATE EXTENSION IF NOT EXISTS "uuid-ossp";
CREATE EXTENSION IF NOT EXISTS timescaledb;

CREATE TABLE IF NOT EXISTS "TimescaleMigrationAudit" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "TableName" text NOT NULL,
  "Action" text NOT NULL,
  "AppliedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "Details" text NULL
);

CREATE OR REPLACE FUNCTION __bakery_is_timescale_hypertable(target_table text)
RETURNS boolean
LANGUAGE sql
STABLE
AS $$
  SELECT EXISTS (
    SELECT 1
    FROM timescaledb_information.hypertables h
    WHERE h.hypertable_schema = 'public'
      AND h.hypertable_name = target_table
  );
$$;

CREATE OR REPLACE FUNCTION __bakery_is_partitioned_table(target_table text)
RETURNS boolean
LANGUAGE sql
STABLE
AS $$
  SELECT EXISTS (
    SELECT 1
    FROM pg_partitioned_table p
    WHERE p.partrelid = format('public.%I', target_table)::regclass
  );
$$;

CREATE OR REPLACE FUNCTION __bakery_drop_primary_key_if_any(target_table text)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
  pk_name text;
BEGIN
  SELECT c.conname
  INTO pk_name
  FROM pg_constraint c
  WHERE c.conrelid = format('public.%I', target_table)::regclass
    AND c.contype = 'p'
  LIMIT 1;

  IF pk_name IS NOT NULL THEN
    EXECUTE format('ALTER TABLE %I DROP CONSTRAINT %I;', target_table, pk_name);
  END IF;
END;
$$;

CREATE OR REPLACE FUNCTION __bakery_convert_plain_to_hypertable(
  target_table text,
  time_column text,
  chunk_interval interval,
  index_statements text[] DEFAULT ARRAY[]::text[]
)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
  idx_sql text;
BEGIN
  IF to_regclass(format('public.%I', target_table)) IS NULL THEN
    RAISE NOTICE 'Skipping %. Table does not exist.', target_table;
    RETURN;
  END IF;

  IF __bakery_is_timescale_hypertable(target_table) THEN
    RAISE NOTICE 'Skipping %. Already a TimescaleDB hypertable.', target_table;
    RETURN;
  END IF;

  IF __bakery_is_partitioned_table(target_table) THEN
    RAISE EXCEPTION 'Table % is PostgreSQL-partitioned. Use __bakery_convert_partitioned_to_hypertable instead.', target_table;
  END IF;

  PERFORM __bakery_drop_primary_key_if_any(target_table);

  EXECUTE format(
    'SELECT create_hypertable(%L, %L, if_not_exists => TRUE, migrate_data => TRUE, chunk_time_interval => %L::interval);',
    format('public.%I', target_table),
    time_column,
    chunk_interval::text
  );

  FOREACH idx_sql IN ARRAY index_statements LOOP
    EXECUTE idx_sql;
  END LOOP;

  INSERT INTO "TimescaleMigrationAudit" ("TableName", "Action", "Details")
  VALUES (target_table, 'convert-plain-to-hypertable', format('time_column=%s chunk_interval=%s', time_column, chunk_interval::text));
END;
$$;

CREATE OR REPLACE FUNCTION __bakery_convert_partitioned_to_hypertable(
  target_table text,
  time_column text,
  chunk_interval interval,
  index_statements text[] DEFAULT ARRAY[]::text[]
)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
  new_table text := lower('__ts_new_' || target_table);
  legacy_table text := target_table || '_pg_partitioned_before_timescale_20260518';
  idx_sql text;
BEGIN
  IF to_regclass(format('public.%I', target_table)) IS NULL THEN
    RAISE NOTICE 'Skipping %. Table does not exist.', target_table;
    RETURN;
  END IF;

  IF __bakery_is_timescale_hypertable(target_table) THEN
    RAISE NOTICE 'Skipping %. Already a TimescaleDB hypertable.', target_table;
    RETURN;
  END IF;

  IF NOT __bakery_is_partitioned_table(target_table) THEN
    PERFORM __bakery_convert_plain_to_hypertable(target_table, time_column, chunk_interval, index_statements);
    RETURN;
  END IF;

  IF to_regclass(format('public.%I', legacy_table)) IS NOT NULL THEN
    RAISE EXCEPTION 'Legacy table % already exists. Refusing to continue because a previous conversion may need manual review.', legacy_table;
  END IF;

  EXECUTE format('DROP TABLE IF EXISTS %I;', new_table);
  EXECUTE format('CREATE TABLE %I (LIKE %I INCLUDING DEFAULTS INCLUDING CONSTRAINTS INCLUDING STORAGE INCLUDING COMMENTS);', new_table, target_table);

  EXECUTE format(
    'SELECT create_hypertable(%L, %L, if_not_exists => TRUE, migrate_data => FALSE, chunk_time_interval => %L::interval);',
    format('public.%I', new_table),
    time_column,
    chunk_interval::text
  );

  EXECUTE format('INSERT INTO %I SELECT * FROM %I;', new_table, target_table);
  EXECUTE format('ALTER TABLE %I RENAME TO %I;', target_table, legacy_table);
  EXECUTE format('ALTER TABLE %I RENAME TO %I;', new_table, target_table);

  FOREACH idx_sql IN ARRAY index_statements LOOP
    EXECUTE idx_sql;
  END LOOP;

  INSERT INTO "TimescaleMigrationAudit" ("TableName", "Action", "Details")
  VALUES (target_table, 'convert-partitioned-to-hypertable', format('legacy_table=%s time_column=%s chunk_interval=%s', legacy_table, time_column, chunk_interval::text));
END;
$$;

-- High-volume measurement and event streams. One-day chunks keep hot ingest/query chunks small
-- while still allowing efficient historical scans and compression in a later approved step.
SELECT __bakery_convert_partitioned_to_hypertable(
  'MeasurementEvents',
  'TsUtc',
  INTERVAL '1 day',
  ARRAY[
    'CREATE INDEX IF NOT EXISTS "TS_IX_MeasurementEvents_Run_Point_Ts" ON "MeasurementEvents" ("RunId", "Point", "TsUtc");',
    'CREATE INDEX IF NOT EXISTS "TS_IX_MeasurementEvents_Ts" ON "MeasurementEvents" ("TsUtc");',
    'CREATE INDEX IF NOT EXISTS "TS_IX_MeasurementEvents_PieceUid" ON "MeasurementEvents" ("PieceUid");',
    'CREATE INDEX IF NOT EXISTS "TS_IX_MeasurementEvents_Run_Point_Seq" ON "MeasurementEvents" ("RunId", "Point", "PieceSeqIndex");'
  ]
);

SELECT __bakery_convert_partitioned_to_hypertable(
  'VisualDefectEvents',
  'TsUtc',
  INTERVAL '1 day',
  ARRAY[
    'CREATE INDEX IF NOT EXISTS "TS_IX_VisualDefectEvents_Run_Ts" ON "VisualDefectEvents" ("RunId", "TsUtc");',
    'CREATE INDEX IF NOT EXISTS "TS_IX_VisualDefectEvents_Run_IsDefect_Ts" ON "VisualDefectEvents" ("RunId", "IsDefect", "TsUtc");',
    'CREATE INDEX IF NOT EXISTS "TS_IX_VisualDefectEvents_Defect_Ts" ON "VisualDefectEvents" ("DefectType", "TsUtc");',
    'CREATE INDEX IF NOT EXISTS "TS_IX_VisualDefectEvents_Run_Piece" ON "VisualDefectEvents" ("RunId", "PieceSeqIndex");',
    'CREATE INDEX IF NOT EXISTS "TS_IX_VisualDefectEvents_Camera_Ts" ON "VisualDefectEvents" ("CameraId", "TsUtc");',
    'CREATE INDEX IF NOT EXISTS "TS_IX_VisualDefectEvents_Model_Ts" ON "VisualDefectEvents" ("ModelVersion", "TsUtc");'
  ]
);

SELECT __bakery_convert_partitioned_to_hypertable(
  'EncoderEvents',
  'TsUtc',
  INTERVAL '1 day',
  ARRAY[
    'CREATE INDEX IF NOT EXISTS "TS_IX_EncoderEvents_Run_Segment_Ts" ON "EncoderEvents" ("RunId", "SegmentId", "TsUtc");',
    'CREATE INDEX IF NOT EXISTS "TS_IX_EncoderEvents_Segment_Ts" ON "EncoderEvents" ("SegmentId", "TsUtc");'
  ]
);

SELECT __bakery_convert_partitioned_to_hypertable(
  'OperatorEvents',
  'TsUtc',
  INTERVAL '7 days',
  ARRAY[
    'CREATE INDEX IF NOT EXISTS "TS_IX_OperatorEvents_Run_Ts" ON "OperatorEvents" ("RunId", "TsUtc");',
    'CREATE INDEX IF NOT EXISTS "TS_IX_OperatorEvents_Type_Ts" ON "OperatorEvents" ("Type", "TsUtc");'
  ]
);

-- Telemetry and packaging tables were previously plain PostgreSQL tables with primary keys on Id.
-- TimescaleDB unique/primary indexes must include the time dimension, so the single-column PK is
-- replaced by a composite primary key plus non-unique Id lookup index.
SELECT __bakery_convert_plain_to_hypertable(
  'LineTelemetryEvents',
  'TsUtc',
  INTERVAL '1 day',
  ARRAY[
    'ALTER TABLE "LineTelemetryEvents" ADD CONSTRAINT "PK_LineTelemetryEvents_Id_Ts" PRIMARY KEY ("Id", "TsUtc");',
    'CREATE INDEX IF NOT EXISTS "IX_LineTelemetryEvents_Id" ON "LineTelemetryEvents" ("Id");',
    'CREATE INDEX IF NOT EXISTS "IX_LineTelemetryEvents_Run_Ts" ON "LineTelemetryEvents" ("RunId", "TsUtc");'
  ]
);

SELECT __bakery_convert_plain_to_hypertable(
  'PackagingLoadEvents',
  'TsUtc',
  INTERVAL '1 day',
  ARRAY[
    'ALTER TABLE "PackagingLoadEvents" ADD CONSTRAINT "PK_PackagingLoadEvents_Id_Ts" PRIMARY KEY ("Id", "TsUtc");',
    'CREATE INDEX IF NOT EXISTS "IX_PackagingLoadEvents_Id" ON "PackagingLoadEvents" ("Id");',
    'CREATE INDEX IF NOT EXISTS "IX_PackagingLoadEvents_Run_Ts" ON "PackagingLoadEvents" ("RunId", "TsUtc");'
  ]
);

SELECT __bakery_convert_plain_to_hypertable(
  'PackagingWeightEvents',
  'TsUtc',
  INTERVAL '1 day',
  ARRAY[
    'ALTER TABLE "PackagingWeightEvents" ADD CONSTRAINT "PK_PackagingWeightEvents_Id_Ts" PRIMARY KEY ("Id", "TsUtc");',
    'CREATE INDEX IF NOT EXISTS "IX_PackagingWeightEvents_Id" ON "PackagingWeightEvents" ("Id");',
    'CREATE INDEX IF NOT EXISTS "IX_PackagingWeightEvents_Run_Ts" ON "PackagingWeightEvents" ("RunId", "TsUtc");'
  ]
);

-- Persisted 20-minute rollups are time-series summaries. They stay durable and queryable,
-- with no retention policy until raw/rollup retention windows are explicitly approved.
SELECT __bakery_convert_plain_to_hypertable(
  'AnalyticsBuckets20',
  'BucketStartUtc',
  INTERVAL '30 days',
  ARRAY[
    'CREATE UNIQUE INDEX IF NOT EXISTS "UX_AnalyticsBuckets20_Run_Bucket" ON "AnalyticsBuckets20" ("RunId", "BucketStartUtc");',
    'CREATE INDEX IF NOT EXISTS "IX_AnalyticsBuckets20_Run" ON "AnalyticsBuckets20" ("RunId");',
    'CREATE INDEX IF NOT EXISTS "IX_AnalyticsBuckets20_Bucket" ON "AnalyticsBuckets20" ("BucketStartUtc");'
  ]
);

-- Continuous aggregates, compression/columnstore, and retention policies are intentionally not
-- created in this migration. They change lifecycle/refresh behavior and must be benchmarked
-- and approved separately after hypertable conversion is verified.

DROP FUNCTION IF EXISTS __bakery_convert_partitioned_to_hypertable(text, text, interval, text[]);
DROP FUNCTION IF EXISTS __bakery_convert_plain_to_hypertable(text, text, interval, text[]);
DROP FUNCTION IF EXISTS __bakery_drop_primary_key_if_any(text);
DROP FUNCTION IF EXISTS __bakery_is_partitioned_table(text);
DROP FUNCTION IF EXISTS __bakery_is_timescale_hypertable(text);
