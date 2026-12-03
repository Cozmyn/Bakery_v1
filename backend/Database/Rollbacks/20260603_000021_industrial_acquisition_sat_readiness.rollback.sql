-- Rollback for 20260603_000021_industrial_acquisition_sat_readiness.sql.
-- Before rollback, export SAT/HIL evidence records and attach them to the release archive.

ALTER TABLE IF EXISTS "IndustrialAcquisitionSatEvidences"
  DROP CONSTRAINT IF EXISTS "CK_IndustrialAcquisitionSatEvidence_Status";

DROP INDEX IF EXISTS "IX_IndustrialAcquisitionSatEvidence_BlockerKey";
DROP INDEX IF EXISTS "IX_IndustrialAcquisitionSatEvidence_Device_Type_Started";
DROP INDEX IF EXISTS "IX_IndustrialAcquisitionSatEvidence_Run_Type_Status";
DROP TABLE IF EXISTS "IndustrialAcquisitionSatEvidences";
