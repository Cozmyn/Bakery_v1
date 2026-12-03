-- 20260514_000003_architecture_hardening.sql
-- Step 9 architecture hardening: first-class line identity for runs and worker-mode metadata.

ALTER TABLE IF EXISTS "Runs" ADD COLUMN IF NOT EXISTS "LineId" varchar(80) NOT NULL DEFAULT 'LINE-1';

UPDATE "Runs" SET "LineId" = 'LINE-1' WHERE "LineId" IS NULL OR trim("LineId") = '';

CREATE INDEX IF NOT EXISTS "IX_Runs_LineId_Status_StartUtc" ON "Runs" ("LineId", "Status", "StartUtc");
