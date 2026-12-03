-- 20260603_000021_industrial_acquisition_sat_readiness.sql
-- SAT / pilot-readiness evidence for industrial camera acquisition.
-- Stores validation evidence metadata and external references only. It must not store raw point clouds or continuous images.

CREATE TABLE IF NOT EXISTS "IndustrialAcquisitionSatEvidences" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "RunId" uuid NULL,
  "EvidenceType" varchar(80) NOT NULL,
  "DeviceKey" varchar(40) NULL,
  "Status" varchar(40) NOT NULL DEFAULT 'OPEN',
  "StartedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CompletedAtUtc" timestamptz NULL,
  "DurationHours" numeric(8,3) NULL,
  "BeltSpeedMps" numeric(6,3) NULL,
  "AllDevicesActive" boolean NULL,
  "MinimumProfileFidelityPct" numeric(6,2) NULL,
  "AcceptedPieceCount" integer NULL,
  "RejectedPieceCount" integer NULL,
  "DroppedFrameCount" bigint NULL,
  "MissedTriggerCount" bigint NULL,
  "EdgeBacklogMaxCount" integer NULL,
  "RawRingBufferMaxFillPct" numeric(6,3) NULL,
  "BlockerKey" varchar(120) NULL,
  "EvidenceUri" varchar(1000) NULL,
  "EvidenceHash" varchar(128) NULL,
  "Notes" varchar(4000) NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'industrial-acquisition-sat',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', '')
);

CREATE INDEX IF NOT EXISTS "IX_IndustrialAcquisitionSatEvidence_Run_Type_Status"
  ON "IndustrialAcquisitionSatEvidences" ("RunId", "EvidenceType", "Status");

CREATE INDEX IF NOT EXISTS "IX_IndustrialAcquisitionSatEvidence_Device_Type_Started"
  ON "IndustrialAcquisitionSatEvidences" ("DeviceKey", "EvidenceType", "StartedAtUtc" DESC);

CREATE INDEX IF NOT EXISTS "IX_IndustrialAcquisitionSatEvidence_BlockerKey"
  ON "IndustrialAcquisitionSatEvidences" ("BlockerKey");

ALTER TABLE "IndustrialAcquisitionSatEvidences"
  ADD CONSTRAINT "CK_IndustrialAcquisitionSatEvidence_Status"
  CHECK ("Status" IN ('OPEN', 'PASS', 'FAIL', 'BLOCKED', 'WAIVED'));
