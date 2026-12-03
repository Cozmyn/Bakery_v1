-- 20260605_000023_market_acquisition_timeseries_observability.sql
-- Market Phase 3: acquisition time-series facts, compression/retention scaffolding and observability indexes.
-- Important: operational EF tables keep their existing primary keys and idempotency constraints. TimescaleDB fact
-- tables receive trigger-fed copies for market-scale analytics, compression and retention without breaking ingest upserts.

CREATE EXTENSION IF NOT EXISTS "uuid-ossp";
CREATE EXTENSION IF NOT EXISTS timescaledb;

CREATE TABLE IF NOT EXISTS "IndustrialCameraHealthFacts" (
  "TsUtc" timestamptz NOT NULL,
  "Id" uuid NOT NULL,
  "DeviceKey" varchar(40) NOT NULL,
  "State" varchar(40) NOT NULL,
  "LinkSpeedMbps" integer,
  "ProfileRateHz" numeric(12,3),
  "FrameRateHz" numeric(12,3),
  "DroppedFrameCount" bigint NOT NULL DEFAULT 0,
  "MissedTriggerCount" bigint NOT NULL DEFAULT 0,
  "ResendCount" bigint NOT NULL DEFAULT 0,
  "BufferFillPct" numeric(6,2),
  "TemperatureC" numeric(6,2),
  "EdgeBacklogCount" integer,
  "LastFrameId" bigint,
  "LastProfileIndex" bigint,
  "QualityFlagsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  PRIMARY KEY ("TsUtc", "Id")
);

CREATE TABLE IF NOT EXISTS "IndustrialPieceAcquisitionMetricFacts" (
  "TsUtc" timestamptz NOT NULL,
  "Id" uuid NOT NULL,
  "RunId" uuid NOT NULL,
  "PieceUid" varchar(120) NOT NULL,
  "PieceSeqIndex" integer NOT NULL,
  "DeviceKey" varchar(40) NOT NULL,
  "CameraId" varchar(80),
  "EncoderId" varchar(80),
  "MeasuredLengthMm" numeric(12,3),
  "TargetYStepMm" numeric(8,3) NOT NULL DEFAULT 0.500,
  "ReadFrameBufferCount" integer NOT NULL DEFAULT 0,
  "ReadProfileCount" integer NOT NULL DEFAULT 0,
  "ExpectedProfileCount" integer NOT NULL DEFAULT 0,
  "ValidProfileCount" integer NOT NULL DEFAULT 0,
  "InvalidProfileCount" integer NOT NULL DEFAULT 0,
  "MissingProfileCount" integer NOT NULL DEFAULT 0,
  "ProfileFidelityPct" numeric(6,2) NOT NULL DEFAULT 0,
  "ActualOverExpectedPct" numeric(6,2) NOT NULL DEFAULT 0,
  "EffectiveYStepMm" numeric(8,3),
  "DetailFidelityGrade" varchar(20) NOT NULL DEFAULT 'UNKNOWN',
  "DroppedFrameCount" integer NOT NULL DEFAULT 0,
  "MissedTriggerCount" integer NOT NULL DEFAULT 0,
  "ProfileStartIndex" bigint,
  "ProfileEndIndex" bigint,
  "QualityFlagsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  PRIMARY KEY ("TsUtc", "Id")
);

SELECT create_hypertable('"IndustrialCameraHealthFacts"', 'TsUtc', if_not_exists => TRUE, migrate_data => TRUE, chunk_time_interval => INTERVAL '6 hours');
SELECT create_hypertable('"IndustrialPieceAcquisitionMetricFacts"', 'TsUtc', if_not_exists => TRUE, migrate_data => TRUE, chunk_time_interval => INTERVAL '1 day');

CREATE INDEX IF NOT EXISTS "IX_ICHF_Device_Ts" ON "IndustrialCameraHealthFacts" ("DeviceKey", "TsUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_ICHF_State_Ts" ON "IndustrialCameraHealthFacts" ("State", "TsUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_IPAMF_Run_Device_Ts" ON "IndustrialPieceAcquisitionMetricFacts" ("RunId", "DeviceKey", "TsUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_IPAMF_Device_Ts_Fidelity" ON "IndustrialPieceAcquisitionMetricFacts" ("DeviceKey", "TsUtc" DESC, "ProfileFidelityPct");
CREATE INDEX IF NOT EXISTS "IX_IPAMF_Run_Piece_Device" ON "IndustrialPieceAcquisitionMetricFacts" ("RunId", "PieceUid", "DeviceKey", "TsUtc" DESC);

INSERT INTO "IndustrialCameraHealthFacts" (
  "TsUtc", "Id", "DeviceKey", "State", "LinkSpeedMbps", "ProfileRateHz", "FrameRateHz",
  "DroppedFrameCount", "MissedTriggerCount", "ResendCount", "BufferFillPct", "TemperatureC", "EdgeBacklogCount",
  "LastFrameId", "LastProfileIndex", "QualityFlagsJson")
SELECT "TsUtc", "Id", "DeviceKey", "State", "LinkSpeedMbps", "ProfileRateHz", "FrameRateHz",
  "DroppedFrameCount", "MissedTriggerCount", "ResendCount", "BufferFillPct", "TemperatureC", "EdgeBacklogCount",
  "LastFrameId", "LastProfileIndex", "QualityFlagsJson"
FROM "CameraHealthEvents"
ON CONFLICT ("TsUtc", "Id") DO NOTHING;

INSERT INTO "IndustrialPieceAcquisitionMetricFacts" (
  "TsUtc", "Id", "RunId", "PieceUid", "PieceSeqIndex", "DeviceKey", "CameraId", "EncoderId",
  "MeasuredLengthMm", "TargetYStepMm", "ReadFrameBufferCount", "ReadProfileCount", "ExpectedProfileCount",
  "ValidProfileCount", "InvalidProfileCount", "MissingProfileCount", "ProfileFidelityPct", "ActualOverExpectedPct",
  "EffectiveYStepMm", "DetailFidelityGrade", "DroppedFrameCount", "MissedTriggerCount", "ProfileStartIndex",
  "ProfileEndIndex", "QualityFlagsJson")
SELECT "TsUtc", "Id", "RunId", "PieceUid", "PieceSeqIndex", "DeviceKey", "CameraId", "EncoderId",
  "MeasuredLengthMm", "TargetYStepMm", "ReadFrameBufferCount", "ReadProfileCount", "ExpectedProfileCount",
  "ValidProfileCount", "InvalidProfileCount", "MissingProfileCount", "ProfileFidelityPct", "ActualOverExpectedPct",
  "EffectiveYStepMm", "DetailFidelityGrade", "DroppedFrameCount", "MissedTriggerCount", "ProfileStartIndex",
  "ProfileEndIndex", "QualityFlagsJson"
FROM "PieceAcquisitionMetrics"
ON CONFLICT ("TsUtc", "Id") DO UPDATE SET
  "PieceUid" = EXCLUDED."PieceUid",
  "PieceSeqIndex" = EXCLUDED."PieceSeqIndex",
  "ProfileFidelityPct" = EXCLUDED."ProfileFidelityPct",
  "ReadProfileCount" = EXCLUDED."ReadProfileCount",
  "ValidProfileCount" = EXCLUDED."ValidProfileCount",
  "DroppedFrameCount" = EXCLUDED."DroppedFrameCount",
  "MissedTriggerCount" = EXCLUDED."MissedTriggerCount",
  "QualityFlagsJson" = EXCLUDED."QualityFlagsJson";

CREATE OR REPLACE FUNCTION __bakery_camera_health_fact_upsert()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
  INSERT INTO "IndustrialCameraHealthFacts" (
    "TsUtc", "Id", "DeviceKey", "State", "LinkSpeedMbps", "ProfileRateHz", "FrameRateHz",
    "DroppedFrameCount", "MissedTriggerCount", "ResendCount", "BufferFillPct", "TemperatureC", "EdgeBacklogCount",
    "LastFrameId", "LastProfileIndex", "QualityFlagsJson")
  VALUES (NEW."TsUtc", NEW."Id", NEW."DeviceKey", NEW."State", NEW."LinkSpeedMbps", NEW."ProfileRateHz", NEW."FrameRateHz",
    NEW."DroppedFrameCount", NEW."MissedTriggerCount", NEW."ResendCount", NEW."BufferFillPct", NEW."TemperatureC", NEW."EdgeBacklogCount",
    NEW."LastFrameId", NEW."LastProfileIndex", NEW."QualityFlagsJson")
  ON CONFLICT ("TsUtc", "Id") DO UPDATE SET
    "State" = EXCLUDED."State",
    "ProfileRateHz" = EXCLUDED."ProfileRateHz",
    "DroppedFrameCount" = EXCLUDED."DroppedFrameCount",
    "MissedTriggerCount" = EXCLUDED."MissedTriggerCount",
    "EdgeBacklogCount" = EXCLUDED."EdgeBacklogCount",
    "QualityFlagsJson" = EXCLUDED."QualityFlagsJson";
  RETURN NEW;
END;
$$;

CREATE OR REPLACE FUNCTION __bakery_piece_metric_fact_upsert()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
  INSERT INTO "IndustrialPieceAcquisitionMetricFacts" (
    "TsUtc", "Id", "RunId", "PieceUid", "PieceSeqIndex", "DeviceKey", "CameraId", "EncoderId",
    "MeasuredLengthMm", "TargetYStepMm", "ReadFrameBufferCount", "ReadProfileCount", "ExpectedProfileCount",
    "ValidProfileCount", "InvalidProfileCount", "MissingProfileCount", "ProfileFidelityPct", "ActualOverExpectedPct",
    "EffectiveYStepMm", "DetailFidelityGrade", "DroppedFrameCount", "MissedTriggerCount", "ProfileStartIndex",
    "ProfileEndIndex", "QualityFlagsJson")
  VALUES (NEW."TsUtc", NEW."Id", NEW."RunId", NEW."PieceUid", NEW."PieceSeqIndex", NEW."DeviceKey", NEW."CameraId", NEW."EncoderId",
    NEW."MeasuredLengthMm", NEW."TargetYStepMm", NEW."ReadFrameBufferCount", NEW."ReadProfileCount", NEW."ExpectedProfileCount",
    NEW."ValidProfileCount", NEW."InvalidProfileCount", NEW."MissingProfileCount", NEW."ProfileFidelityPct", NEW."ActualOverExpectedPct",
    NEW."EffectiveYStepMm", NEW."DetailFidelityGrade", NEW."DroppedFrameCount", NEW."MissedTriggerCount", NEW."ProfileStartIndex",
    NEW."ProfileEndIndex", NEW."QualityFlagsJson")
  ON CONFLICT ("TsUtc", "Id") DO UPDATE SET
    "PieceUid" = EXCLUDED."PieceUid",
    "PieceSeqIndex" = EXCLUDED."PieceSeqIndex",
    "ProfileFidelityPct" = EXCLUDED."ProfileFidelityPct",
    "ActualOverExpectedPct" = EXCLUDED."ActualOverExpectedPct",
    "EffectiveYStepMm" = EXCLUDED."EffectiveYStepMm",
    "DetailFidelityGrade" = EXCLUDED."DetailFidelityGrade",
    "DroppedFrameCount" = EXCLUDED."DroppedFrameCount",
    "MissedTriggerCount" = EXCLUDED."MissedTriggerCount",
    "QualityFlagsJson" = EXCLUDED."QualityFlagsJson";
  RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS "TRG_CameraHealthEvents_ToFacts" ON "CameraHealthEvents";
CREATE TRIGGER "TRG_CameraHealthEvents_ToFacts"
AFTER INSERT OR UPDATE ON "CameraHealthEvents"
FOR EACH ROW EXECUTE FUNCTION __bakery_camera_health_fact_upsert();

DROP TRIGGER IF EXISTS "TRG_PieceAcquisitionMetrics_ToFacts" ON "PieceAcquisitionMetrics";
CREATE TRIGGER "TRG_PieceAcquisitionMetrics_ToFacts"
AFTER INSERT OR UPDATE ON "PieceAcquisitionMetrics"
FOR EACH ROW EXECUTE FUNCTION __bakery_piece_metric_fact_upsert();

ALTER TABLE "IndustrialCameraHealthFacts" SET (
  timescaledb.compress,
  timescaledb.compress_segmentby = '"DeviceKey","State"',
  timescaledb.compress_orderby = '"TsUtc" DESC'
);
ALTER TABLE "IndustrialPieceAcquisitionMetricFacts" SET (
  timescaledb.compress,
  timescaledb.compress_segmentby = '"RunId","DeviceKey"',
  timescaledb.compress_orderby = '"TsUtc" DESC'
);

DO $$
BEGIN
  PERFORM add_compression_policy('"IndustrialCameraHealthFacts"', INTERVAL '7 days', if_not_exists => TRUE);
  PERFORM add_compression_policy('"IndustrialPieceAcquisitionMetricFacts"', INTERVAL '7 days', if_not_exists => TRUE);
EXCEPTION WHEN undefined_function THEN
  RAISE NOTICE 'TimescaleDB add_compression_policy(if_not_exists) not available on this version; compression settings are still installed.';
END;
$$;

-- Long retention remains explicit and conservative for market customers; no raw 3D is stored here.
DO $$
BEGIN
  PERFORM add_retention_policy('"IndustrialCameraHealthFacts"', INTERVAL '400 days', if_not_exists => TRUE);
  PERFORM add_retention_policy('"IndustrialPieceAcquisitionMetricFacts"', INTERVAL '400 days', if_not_exists => TRUE);
EXCEPTION WHEN undefined_function THEN
  RAISE NOTICE 'TimescaleDB add_retention_policy(if_not_exists) not available on this version; create retention policy manually after validation.';
END;
$$;

CREATE MATERIALIZED VIEW IF NOT EXISTS "IndustrialAcquisitionFidelityMinute"
WITH (timescaledb.continuous) AS
SELECT
  time_bucket(INTERVAL '1 minute', "TsUtc") AS "BucketUtc",
  "DeviceKey",
  count(*) AS "MetricRowCount",
  count(DISTINCT "PieceUid") AS "PieceCount",
  min("ProfileFidelityPct") AS "MinProfileFidelityPct",
  avg("ProfileFidelityPct") AS "AvgProfileFidelityPct",
  sum("DroppedFrameCount") AS "DroppedFrameCount",
  sum("MissedTriggerCount") AS "MissedTriggerCount"
FROM "IndustrialPieceAcquisitionMetricFacts"
GROUP BY "BucketUtc", "DeviceKey"
WITH NO DATA;

CREATE INDEX IF NOT EXISTS "IX_IndustrialAcquisitionFidelityMinute_Device_Bucket"
  ON "IndustrialAcquisitionFidelityMinute" ("DeviceKey", "BucketUtc" DESC);
