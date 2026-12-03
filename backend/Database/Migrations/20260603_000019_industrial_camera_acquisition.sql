-- 20260603_000019_industrial_camera_acquisition.sql
-- Industrial camera acquisition data foundation for P1/P2/P3 SICK Ruler and VIS Inspector83x.
-- Stores normalized device/event/metric evidence only. Continuous raw point clouds/images stay outside PostgreSQL.

CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

CREATE TABLE IF NOT EXISTS "IndustrialDevices" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "DeviceKey" varchar(40) NOT NULL UNIQUE,
  "Role" varchar(20) NOT NULL,
  "Vendor" varchar(40) NOT NULL,
  "Model" varchar(80) NOT NULL,
  "SerialNumber" varchar(120) NULL,
  "MacAddress" varchar(80) NULL,
  "IpAddress" varchar(80) NOT NULL,
  "HostNic" varchar(80) NULL,
  "Protocol" varchar(40) NOT NULL,
  "FirmwareVersion" varchar(120) NULL,
  "HealthState" varchar(40) NOT NULL DEFAULT 'UNKNOWN',
  "IsEnabled" boolean NOT NULL DEFAULT true,
  "LastSeenUtc" timestamptz NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'system',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', ''),
  CONSTRAINT "CK_IndustrialDevices_DeviceKey" CHECK ("DeviceKey" IN ('P1_RULER','P2_RULER','P3_RULER','VIS_INSPECTOR'))
);

CREATE INDEX IF NOT EXISTS "IX_IndustrialDevices_Health_LastSeen" ON "IndustrialDevices" ("HealthState", "LastSeenUtc" DESC);

CREATE TABLE IF NOT EXISTS "EncoderDevices" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "EncoderKey" varchar(80) NOT NULL UNIQUE,
  "DeviceKey" varchar(40) NOT NULL,
  "SignalType" varchar(40) NOT NULL DEFAULT 'UNKNOWN',
  "PulsesPerMm" numeric(12,6) NULL,
  "PulsesPerRevolution" integer NULL,
  "Direction" varchar(20) NOT NULL DEFAULT 'UNKNOWN',
  "ZeroOffsetTicks" bigint NOT NULL DEFAULT 0,
  "MaxFrequencyHz" numeric(12,3) NULL,
  "LastTicks" bigint NULL,
  "LastPositionMm" numeric(14,3) NULL,
  "LastFrequencyHz" numeric(12,3) NULL,
  "Quality" varchar(40) NOT NULL DEFAULT 'UNKNOWN',
  "LastSeenUtc" timestamptz NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'system',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', ''),
  CONSTRAINT "FK_EncoderDevices_IndustrialDevices_DeviceKey" FOREIGN KEY ("DeviceKey") REFERENCES "IndustrialDevices" ("DeviceKey") ON DELETE RESTRICT,
  CONSTRAINT "CK_EncoderDevices_EncoderKey" CHECK ("EncoderKey" IN ('ENC_P1','ENC_P2','ENC_P3','ENC_VIS'))
);

CREATE INDEX IF NOT EXISTS "IX_EncoderDevices_DeviceKey" ON "EncoderDevices" ("DeviceKey");

CREATE TABLE IF NOT EXISTS "CameraConfigurationSnapshots" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "DeviceKey" varchar(40) NOT NULL,
  "ConfigHash" varchar(128) NOT NULL,
  "AppliedAtUtc" timestamptz NOT NULL,
  "AppliedBy" varchar(120) NULL,
  "ProfilesPerImage" integer NULL,
  "XStepMm" numeric(8,3) NULL,
  "YStepMm" numeric(8,3) NULL,
  "PixelFormat" varchar(80) NULL,
  "RectifiedWidthPx" integer NULL,
  "CalibrationVersion" varchar(120) NULL,
  "RoiJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "RawGenicamJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'system',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', ''),
  CONSTRAINT "FK_CameraConfigurationSnapshots_IndustrialDevices_DeviceKey" FOREIGN KEY ("DeviceKey") REFERENCES "IndustrialDevices" ("DeviceKey") ON DELETE RESTRICT,
  CONSTRAINT "UX_CameraConfigurationSnapshots_Device_ConfigHash" UNIQUE ("DeviceKey", "ConfigHash")
);

CREATE INDEX IF NOT EXISTS "IX_CameraConfigurationSnapshots_Device_Applied" ON "CameraConfigurationSnapshots" ("DeviceKey", "AppliedAtUtc" DESC);

CREATE TABLE IF NOT EXISTS "CameraHealthEvents" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "DeviceKey" varchar(40) NOT NULL,
  "TsUtc" timestamptz NOT NULL,
  "State" varchar(40) NOT NULL DEFAULT 'UNKNOWN',
  "LinkSpeedMbps" integer NULL,
  "ProfileRateHz" numeric(12,3) NULL,
  "FrameRateHz" numeric(12,3) NULL,
  "DroppedFrameCount" bigint NOT NULL DEFAULT 0,
  "MissedTriggerCount" bigint NOT NULL DEFAULT 0,
  "ResendCount" bigint NOT NULL DEFAULT 0,
  "BufferFillPct" numeric(6,2) NULL,
  "TemperatureC" numeric(6,2) NULL,
  "EdgeBacklogCount" integer NULL,
  "LastFrameId" bigint NULL,
  "LastProfileIndex" bigint NULL,
  "QualityFlagsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'system',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', ''),
  CONSTRAINT "CK_CameraHealthEvents_DeviceKey" CHECK ("DeviceKey" IN ('P1_RULER','P2_RULER','P3_RULER','VIS_INSPECTOR'))
);

CREATE INDEX IF NOT EXISTS "IX_CameraHealthEvents_Device_Ts" ON "CameraHealthEvents" ("DeviceKey", "TsUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_CameraHealthEvents_State_Ts" ON "CameraHealthEvents" ("State", "TsUtc" DESC);

CREATE TABLE IF NOT EXISTS "PieceAcquisitionMetrics" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "RunId" uuid NOT NULL,
  "PieceUid" varchar(120) NOT NULL,
  "PieceSeqIndex" integer NOT NULL,
  "DeviceKey" varchar(40) NOT NULL,
  "CameraId" varchar(80) NULL,
  "EncoderId" varchar(80) NULL,
  "MeasuredLengthMm" numeric(12,3) NULL,
  "TargetYStepMm" numeric(8,3) NOT NULL DEFAULT 0.500,
  "ReadFrameBufferCount" integer NOT NULL DEFAULT 0,
  "ReadProfileCount" integer NOT NULL DEFAULT 0,
  "ExpectedProfileCount" integer NOT NULL DEFAULT 0,
  "ValidProfileCount" integer NOT NULL DEFAULT 0,
  "InvalidProfileCount" integer NOT NULL DEFAULT 0,
  "MissingProfileCount" integer NOT NULL DEFAULT 0,
  "ProfileFidelityPct" numeric(6,2) NOT NULL DEFAULT 0,
  "ActualOverExpectedPct" numeric(6,2) NOT NULL DEFAULT 0,
  "EffectiveYStepMm" numeric(8,3) NULL,
  "DetailFidelityGrade" varchar(20) NOT NULL DEFAULT 'UNKNOWN',
  "DroppedFrameCount" integer NOT NULL DEFAULT 0,
  "MissedTriggerCount" integer NOT NULL DEFAULT 0,
  "ProfileStartIndex" bigint NULL,
  "ProfileEndIndex" bigint NULL,
  "ConfigSnapshotId" uuid NULL,
  "CalibrationSnapshotId" uuid NULL,
  "QualityFlagsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  "TsUtc" timestamptz NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'system',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', ''),
  CONSTRAINT "UX_PieceAcquisitionMetrics_Run_Piece_Device" UNIQUE ("RunId", "PieceUid", "DeviceKey"),
  CONSTRAINT "CK_PieceAcquisitionMetrics_DeviceKey" CHECK ("DeviceKey" IN ('P1_RULER','P2_RULER','P3_RULER','VIS_INSPECTOR')),
  CONSTRAINT "CK_PieceAcquisitionMetrics_Counts" CHECK ("ReadFrameBufferCount" >= 0 AND "ReadProfileCount" >= 0 AND "ExpectedProfileCount" >= 0 AND "ValidProfileCount" >= 0 AND "InvalidProfileCount" >= 0 AND "MissingProfileCount" >= 0),
  CONSTRAINT "CK_PieceAcquisitionMetrics_Fidelity" CHECK ("ProfileFidelityPct" >= 0 AND "ProfileFidelityPct" <= 100 AND "TargetYStepMm" > 0),
  CONSTRAINT "FK_PieceAcquisitionMetrics_ConfigSnapshot" FOREIGN KEY ("ConfigSnapshotId") REFERENCES "CameraConfigurationSnapshots" ("Id") ON DELETE SET NULL
);

CREATE INDEX IF NOT EXISTS "IX_PieceAcquisitionMetrics_Run_Piece" ON "PieceAcquisitionMetrics" ("RunId", "PieceSeqIndex");
CREATE INDEX IF NOT EXISTS "IX_PieceAcquisitionMetrics_Device_Ts" ON "PieceAcquisitionMetrics" ("DeviceKey", "TsUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_PieceAcquisitionMetrics_Run_Device_Fidelity" ON "PieceAcquisitionMetrics" ("RunId", "DeviceKey", "ProfileFidelityPct");

CREATE TABLE IF NOT EXISTS "RawCaptureReferences" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "RunId" uuid NOT NULL,
  "PieceUid" varchar(120) NOT NULL,
  "PieceSeqIndex" integer NULL,
  "DeviceKey" varchar(40) NOT NULL,
  "ObjectKey" varchar(500) NOT NULL,
  "StorageKind" varchar(40) NOT NULL DEFAULT 'EDGE_NVME_RING',
  "ExpiresAtUtc" timestamptz NOT NULL,
  "TriggerReason" varchar(120) NOT NULL,
  "SizeBytes" bigint NULL,
  "MetadataJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'system',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', ''),
  CONSTRAINT "CK_RawCaptureReferences_DeviceKey" CHECK ("DeviceKey" IN ('P1_RULER','P2_RULER','P3_RULER','VIS_INSPECTOR'))
);

CREATE INDEX IF NOT EXISTS "IX_RawCaptureReferences_Run_Piece_Device" ON "RawCaptureReferences" ("RunId", "PieceUid", "DeviceKey");
CREATE INDEX IF NOT EXISTS "IX_RawCaptureReferences_ExpiresAtUtc" ON "RawCaptureReferences" ("ExpiresAtUtc");

CREATE TABLE IF NOT EXISTS "LineCameraOffsets" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "FromDeviceKey" varchar(40) NOT NULL,
  "ToDeviceKey" varchar(40) NOT NULL,
  "DistanceMm" numeric(12,3) NOT NULL,
  "EncoderDomain" varchar(80) NOT NULL,
  "ToleranceMm" numeric(8,3) NOT NULL,
  "LastCalibratedAtUtc" timestamptz NULL,
  "CalibrationSnapshotId" uuid NULL,
  "IsEnabled" boolean NOT NULL DEFAULT true,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'system',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', ''),
  CONSTRAINT "UX_LineCameraOffsets_From_To_Encoder" UNIQUE ("FromDeviceKey", "ToDeviceKey", "EncoderDomain"),
  CONSTRAINT "CK_LineCameraOffsets_Devices" CHECK ("FromDeviceKey" IN ('P1_RULER','P2_RULER','P3_RULER','VIS_INSPECTOR') AND "ToDeviceKey" IN ('P1_RULER','P2_RULER','P3_RULER','VIS_INSPECTOR'))
);

CREATE INDEX IF NOT EXISTS "IX_LineCameraOffsets_From_To" ON "LineCameraOffsets" ("FromDeviceKey", "ToDeviceKey");

ALTER TABLE IF EXISTS "MeasurementEvents"
  ADD COLUMN IF NOT EXISTS "CameraId" varchar(80) NULL,
  ADD COLUMN IF NOT EXISTS "DeviceKey" varchar(40) NULL,
  ADD COLUMN IF NOT EXISTS "EncoderId" varchar(80) NULL,
  ADD COLUMN IF NOT EXISTS "EncoderTicks" bigint NULL,
  ADD COLUMN IF NOT EXISTS "EncoderPositionMm" numeric(14,3) NULL,
  ADD COLUMN IF NOT EXISTS "AcquisitionSequence" bigint NULL,
  ADD COLUMN IF NOT EXISTS "FrameId" bigint NULL,
  ADD COLUMN IF NOT EXISTS "ProfileStartIndex" bigint NULL,
  ADD COLUMN IF NOT EXISTS "ProfileEndIndex" bigint NULL,
  ADD COLUMN IF NOT EXISTS "ReadFrameBufferCount" integer NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "ReadProfileCount" integer NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "ExpectedProfileCount" integer NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "ValidProfileCount" integer NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "InvalidProfileCount" integer NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "MissingProfileCount" integer NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "TargetYStepMm" numeric(8,3) NOT NULL DEFAULT 0.500,
  ADD COLUMN IF NOT EXISTS "EffectiveYStepMm" numeric(8,3) NULL,
  ADD COLUMN IF NOT EXISTS "ProfileFidelityPct" numeric(6,2) NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "ActualOverExpectedPct" numeric(6,2) NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "DetailFidelityGrade" varchar(20) NOT NULL DEFAULT 'UNKNOWN',
  ADD COLUMN IF NOT EXISTS "DroppedFrameCount" integer NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "MissedTriggerCount" integer NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "QualityFlagsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  ADD COLUMN IF NOT EXISTS "ConfigSnapshotId" uuid NULL,
  ADD COLUMN IF NOT EXISTS "CalibrationSnapshotId" uuid NULL;

CREATE INDEX IF NOT EXISTS "IX_MeasurementEvents_Device_Ts" ON "MeasurementEvents" ("DeviceKey", "TsUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_MeasurementEvents_AcquisitionSequence" ON "MeasurementEvents" ("RunId", "DeviceKey", "AcquisitionSequence");
CREATE INDEX IF NOT EXISTS "IX_MeasurementEvents_ProfileFidelity" ON "MeasurementEvents" ("RunId", "DeviceKey", "ProfileFidelityPct");

ALTER TABLE IF EXISTS "VisualDefectEvents"
  ADD COLUMN IF NOT EXISTS "DeviceKey" varchar(40) NULL,
  ADD COLUMN IF NOT EXISTS "EncoderId" varchar(80) NULL,
  ADD COLUMN IF NOT EXISTS "EncoderTicks" bigint NULL,
  ADD COLUMN IF NOT EXISTS "EncoderPositionMm" numeric(14,3) NULL,
  ADD COLUMN IF NOT EXISTS "InspectionSequence" bigint NULL,
  ADD COLUMN IF NOT EXISTS "ReadFrameBufferCount" integer NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "ExpectedFrameCount" integer NOT NULL DEFAULT 1,
  ADD COLUMN IF NOT EXISTS "FrameFidelityPct" numeric(6,2) NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "RuleSetVersion" varchar(120) NULL,
  ADD COLUMN IF NOT EXISTS "RawResultCode" varchar(80) NULL,
  ADD COLUMN IF NOT EXISTS "QualityFlagsJson" jsonb NOT NULL DEFAULT '[]'::jsonb;

CREATE INDEX IF NOT EXISTS "IX_VisualDefectEvents_Device_Ts" ON "VisualDefectEvents" ("DeviceKey", "TsUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_VisualDefectEvents_InspectionSequence" ON "VisualDefectEvents" ("RunId", "DeviceKey", "InspectionSequence");

ALTER TABLE IF EXISTS "EncoderEvents"
  ADD COLUMN IF NOT EXISTS "EncoderId" varchar(80) NULL,
  ADD COLUMN IF NOT EXISTS "DeviceKey" varchar(40) NULL,
  ADD COLUMN IF NOT EXISTS "RawTicks" bigint NULL,
  ADD COLUMN IF NOT EXISTS "DeltaTicks" bigint NULL,
  ADD COLUMN IF NOT EXISTS "PositionMm" numeric(14,3) NULL,
  ADD COLUMN IF NOT EXISTS "Direction" varchar(20) NOT NULL DEFAULT 'UNKNOWN',
  ADD COLUMN IF NOT EXISTS "FrequencyHz" numeric(12,3) NULL,
  ADD COLUMN IF NOT EXISTS "Quality" varchar(40) NOT NULL DEFAULT 'UNKNOWN',
  ADD COLUMN IF NOT EXISTS "Sequence" bigint NULL;

CREATE INDEX IF NOT EXISTS "IX_EncoderEvents_Device_Ts" ON "EncoderEvents" ("DeviceKey", "TsUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_EncoderEvents_Encoder_Sequence" ON "EncoderEvents" ("EncoderId", "Sequence");
