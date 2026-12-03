-- Rollback for 20260603_000020_industrial_acquisition_ingest_pipeline.sql.
-- Before production rollback, export dead-letter rows and confirm no Edge retry depends on them.

DROP INDEX IF EXISTS "UX_RawCaptureReferences_Run_Piece_Device_ObjectKey";
DROP INDEX IF EXISTS "UX_CameraHealthEvents_Device_Ts";
DROP INDEX IF EXISTS "UX_EncoderEvents_Run_Encoder_Sequence";
DROP INDEX IF EXISTS "UX_VisualDefectEvents_Run_Device_InspectionSequence";
DROP INDEX IF EXISTS "UX_MeasurementEvents_Run_Device_AcquisitionSequence";
DROP INDEX IF EXISTS "IX_AcquisitionIngestDeadLetters_Edge_Batch";
DROP INDEX IF EXISTS "IX_AcquisitionIngestDeadLetters_Status_Ts";
DROP TABLE IF EXISTS "AcquisitionIngestDeadLetters";
