-- Rollback reference for 20260514_000004_enterprise_governance_audit.sql
-- Requires DBA/change-control approval because dropping governance/audit evidence can break compliance traceability.

DROP TABLE IF EXISTS "AIValidationEvidenceRecords";
DROP TABLE IF EXISTS "AIGovernanceSignoffs";
DROP INDEX IF EXISTS "IX_AuditLogs_RowHash";
DROP INDEX IF EXISTS "IX_AuditLogs_PreviousRowHash";
ALTER TABLE IF EXISTS "AuditLogs" DROP COLUMN IF EXISTS "PreviousRowHash";
ALTER TABLE IF EXISTS "AuditLogs" DROP COLUMN IF EXISTS "RowHash";
ALTER TABLE IF EXISTS "AuditLogs" DROP COLUMN IF EXISTS "IntegrityVersion";
