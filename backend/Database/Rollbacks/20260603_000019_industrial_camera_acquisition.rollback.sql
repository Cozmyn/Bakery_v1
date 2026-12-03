-- Rollback for 20260603_000019_industrial_camera_acquisition.sql.
-- Safe for development/test rollback before production writes depend on these columns/tables.
-- In production, export newly ingested industrial evidence before running this script.

DROP TABLE IF EXISTS "LineCameraOffsets";
DROP TABLE IF EXISTS "RawCaptureReferences";
DROP TABLE IF EXISTS "PieceAcquisitionMetrics";
DROP TABLE IF EXISTS "CameraHealthEvents";
DROP TABLE IF EXISTS "CameraConfigurationSnapshots";
DROP TABLE IF EXISTS "EncoderDevices";
DROP TABLE IF EXISTS "IndustrialDevices";

ALTER TABLE IF EXISTS "MeasurementEvents"
  DROP COLUMN IF EXISTS "CameraId",
  DROP COLUMN IF EXISTS "DeviceKey",
  DROP COLUMN IF EXISTS "EncoderId",
  DROP COLUMN IF EXISTS "EncoderTicks",
  DROP COLUMN IF EXISTS "EncoderPositionMm",
  DROP COLUMN IF EXISTS "AcquisitionSequence",
  DROP COLUMN IF EXISTS "FrameId",
  DROP COLUMN IF EXISTS "ProfileStartIndex",
  DROP COLUMN IF EXISTS "ProfileEndIndex",
  DROP COLUMN IF EXISTS "ReadFrameBufferCount",
  DROP COLUMN IF EXISTS "ReadProfileCount",
  DROP COLUMN IF EXISTS "ExpectedProfileCount",
  DROP COLUMN IF EXISTS "ValidProfileCount",
  DROP COLUMN IF EXISTS "InvalidProfileCount",
  DROP COLUMN IF EXISTS "MissingProfileCount",
  DROP COLUMN IF EXISTS "TargetYStepMm",
  DROP COLUMN IF EXISTS "EffectiveYStepMm",
  DROP COLUMN IF EXISTS "ProfileFidelityPct",
  DROP COLUMN IF EXISTS "ActualOverExpectedPct",
  DROP COLUMN IF EXISTS "DetailFidelityGrade",
  DROP COLUMN IF EXISTS "DroppedFrameCount",
  DROP COLUMN IF EXISTS "MissedTriggerCount",
  DROP COLUMN IF EXISTS "QualityFlagsJson",
  DROP COLUMN IF EXISTS "ConfigSnapshotId",
  DROP COLUMN IF EXISTS "CalibrationSnapshotId";

ALTER TABLE IF EXISTS "VisualDefectEvents"
  DROP COLUMN IF EXISTS "DeviceKey",
  DROP COLUMN IF EXISTS "EncoderId",
  DROP COLUMN IF EXISTS "EncoderTicks",
  DROP COLUMN IF EXISTS "EncoderPositionMm",
  DROP COLUMN IF EXISTS "InspectionSequence",
  DROP COLUMN IF EXISTS "ReadFrameBufferCount",
  DROP COLUMN IF EXISTS "ExpectedFrameCount",
  DROP COLUMN IF EXISTS "FrameFidelityPct",
  DROP COLUMN IF EXISTS "RuleSetVersion",
  DROP COLUMN IF EXISTS "RawResultCode",
  DROP COLUMN IF EXISTS "QualityFlagsJson";

ALTER TABLE IF EXISTS "EncoderEvents"
  DROP COLUMN IF EXISTS "EncoderId",
  DROP COLUMN IF EXISTS "DeviceKey",
  DROP COLUMN IF EXISTS "RawTicks",
  DROP COLUMN IF EXISTS "DeltaTicks",
  DROP COLUMN IF EXISTS "PositionMm",
  DROP COLUMN IF EXISTS "Direction",
  DROP COLUMN IF EXISTS "FrequencyHz",
  DROP COLUMN IF EXISTS "Quality",
  DROP COLUMN IF EXISTS "Sequence";
