-- Market Phase 2: calibrated Ruler belt baseline and segmentation readiness.
-- Empty-belt baselines convert absolute Ruler Z values into height-above-belt measurements.

CREATE TABLE IF NOT EXISTS "RulerBeltCalibrationSnapshots" (
  "Id" uuid PRIMARY KEY,
  "DeviceKey" varchar(40) NOT NULL,
  "CalibrationVersion" varchar(120) NOT NULL,
  "CapturedAtUtc" timestamptz NOT NULL,
  "CapturedBy" varchar(120),
  "SampleCount" integer NOT NULL,
  "PlaneA" numeric(18,9) NOT NULL DEFAULT 0,
  "PlaneB" numeric(18,9) NOT NULL DEFAULT 0,
  "PlaneC" numeric(18,6) NOT NULL DEFAULT 0,
  "MinHeightMm" numeric(12,3),
  "MaxHeightMm" numeric(12,3),
  "StdDevMm" numeric(12,3),
  "MaxAbsResidualMm" numeric(12,3),
  "Quality" varchar(40) NOT NULL DEFAULT 'UNKNOWN',
  "ThresholdsJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "QualityFlagsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  "IsActive" boolean NOT NULL DEFAULT true,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "UpdatedAtUtc" timestamptz,
  "CreatedBy" varchar(120),
  "UpdatedBy" varchar(120),
  "Source" varchar(80),
  CONSTRAINT "UX_RulerBeltCalibrationSnapshots_Device_Version" UNIQUE ("DeviceKey", "CalibrationVersion"),
  CONSTRAINT "CK_RulerBeltCalibrationSnapshots_Device" CHECK ("DeviceKey" IN ('P1_RULER','P2_RULER','P3_RULER'))
);

CREATE INDEX IF NOT EXISTS "IX_RulerBeltCalibrationSnapshots_Device_Active_Captured"
  ON "RulerBeltCalibrationSnapshots" ("DeviceKey", "IsActive", "CapturedAtUtc" DESC);

CREATE INDEX IF NOT EXISTS "IX_RulerBeltCalibrationSnapshots_Quality"
  ON "RulerBeltCalibrationSnapshots" ("Quality", "CapturedAtUtc" DESC);
