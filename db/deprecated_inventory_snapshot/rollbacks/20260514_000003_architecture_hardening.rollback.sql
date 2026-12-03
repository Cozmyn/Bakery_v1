-- 20260514_000003_architecture_hardening.rollback.sql
-- Reference rollback only. Run only after DBA approval and after confirming no multi-line data is needed.

DROP INDEX IF EXISTS "IX_Runs_LineId_Status_StartUtc";
ALTER TABLE IF EXISTS "Runs" DROP COLUMN IF EXISTS "LineId";
