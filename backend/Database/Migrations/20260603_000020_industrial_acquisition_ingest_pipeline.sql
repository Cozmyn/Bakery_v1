-- 20260603_000020_industrial_acquisition_ingest_pipeline.sql
-- Backend ingest pipeline persistence hardening for industrial Edge normalized events.
-- Adds dead-letter evidence and unique/idempotency indexes. Stores no continuous raw 3D streams or full images.

CREATE TABLE IF NOT EXISTS "AcquisitionIngestDeadLetters" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "TsUtc" timestamptz NOT NULL DEFAULT now(),
  "EdgeNodeId" varchar(80) NOT NULL,
  "BatchId" uuid NULL,
  "ReasonCode" varchar(120) NOT NULL,
  "ErrorMessage" varchar(2000) NOT NULL,
  "DeviceKey" varchar(40) NULL,
  "PieceUid" varchar(120) NULL,
  "Sequence" bigint NULL,
  "PayloadPreviewJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "RetryAfterUtc" timestamptz NULL,
  "RetryCount" integer NOT NULL DEFAULT 0,
  "Status" varchar(40) NOT NULL DEFAULT 'OPEN',
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'system',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', '')
);

CREATE INDEX IF NOT EXISTS "IX_AcquisitionIngestDeadLetters_Status_Ts" ON "AcquisitionIngestDeadLetters" ("Status", "TsUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_AcquisitionIngestDeadLetters_Edge_Batch" ON "AcquisitionIngestDeadLetters" ("EdgeNodeId", "BatchId");

CREATE UNIQUE INDEX IF NOT EXISTS "UX_MeasurementEvents_Run_Device_AcquisitionSequence"
  ON "MeasurementEvents" ("RunId", "DeviceKey", "AcquisitionSequence", "TsUtc")
  WHERE "DeviceKey" IS NOT NULL AND "AcquisitionSequence" IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS "UX_VisualDefectEvents_Run_Device_InspectionSequence"
  ON "VisualDefectEvents" ("RunId", "DeviceKey", "InspectionSequence", "TsUtc")
  WHERE "DeviceKey" IS NOT NULL AND "InspectionSequence" IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS "UX_EncoderEvents_Run_Encoder_Sequence"
  ON "EncoderEvents" ("RunId", "EncoderId", "Sequence", "TsUtc")
  WHERE "EncoderId" IS NOT NULL AND "Sequence" IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS "UX_CameraHealthEvents_Device_Ts"
  ON "CameraHealthEvents" ("DeviceKey", "TsUtc");

CREATE UNIQUE INDEX IF NOT EXISTS "UX_RawCaptureReferences_Run_Piece_Device_ObjectKey"
  ON "RawCaptureReferences" ("RunId", "PieceUid", "DeviceKey", "ObjectKey");
