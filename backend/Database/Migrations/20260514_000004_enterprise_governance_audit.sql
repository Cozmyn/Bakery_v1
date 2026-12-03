-- 20260514_000004_enterprise_governance_audit.sql
-- Step 10 enterprise readiness: audited governance sign-offs, validation evidence records,
-- and tamper-evident audit hash-chain columns.

ALTER TABLE IF EXISTS "AuditLogs" ADD COLUMN IF NOT EXISTS "PreviousRowHash" varchar(64);
ALTER TABLE IF EXISTS "AuditLogs" ADD COLUMN IF NOT EXISTS "RowHash" varchar(64);
ALTER TABLE IF EXISTS "AuditLogs" ADD COLUMN IF NOT EXISTS "IntegrityVersion" varchar(20) NOT NULL DEFAULT 'v1';

CREATE INDEX IF NOT EXISTS "IX_AuditLogs_RowHash" ON "AuditLogs" ("RowHash");
CREATE INDEX IF NOT EXISTS "IX_AuditLogs_PreviousRowHash" ON "AuditLogs" ("PreviousRowHash");

CREATE TABLE IF NOT EXISTS "AIGovernanceSignoffs" (
    "Id" uuid PRIMARY KEY,
    "CreatedAtUtc" timestamp with time zone NOT NULL DEFAULT now(),
    "CreatedBy" text,
    "UpdatedAtUtc" timestamp with time zone,
    "UpdatedBy" text,
    "Source" text NOT NULL DEFAULT 'system',
    "DataStamp" text NOT NULL DEFAULT md5(random()::text || clock_timestamp()::text),
    "ReleaseVersion" varchar(80) NOT NULL DEFAULT 'current',
    "Role" varchar(80) NOT NULL,
    "ApprovedBy" varchar(200) NOT NULL,
    "ApprovedAtUtc" timestamp with time zone NOT NULL DEFAULT now(),
    "Comment" varchar(2000),
    "EvidenceUri" varchar(500),
    "IsRevoked" boolean NOT NULL DEFAULT false,
    "RevokedBy" varchar(200),
    "RevokedAtUtc" timestamp with time zone,
    "RevocationComment" varchar(2000),
    "ApprovalHash" varchar(64) NOT NULL
);

CREATE INDEX IF NOT EXISTS "IX_AIGovernanceSignoffs_Release_Role_Revoked_ApprovedAt" ON "AIGovernanceSignoffs" ("ReleaseVersion", "Role", "IsRevoked", "ApprovedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AIGovernanceSignoffs_ApprovalHash" ON "AIGovernanceSignoffs" ("ApprovalHash");

CREATE TABLE IF NOT EXISTS "AIValidationEvidenceRecords" (
    "Id" uuid PRIMARY KEY,
    "CreatedAtUtc" timestamp with time zone NOT NULL DEFAULT now(),
    "CreatedBy" text,
    "UpdatedAtUtc" timestamp with time zone,
    "UpdatedBy" text,
    "Source" text NOT NULL DEFAULT 'system',
    "DataStamp" text NOT NULL DEFAULT md5(random()::text || clock_timestamp()::text),
    "ReleaseVersion" varchar(80) NOT NULL DEFAULT 'current',
    "EvidenceType" varchar(80) NOT NULL,
    "Title" varchar(200) NOT NULL,
    "EvidenceUri" varchar(500),
    "Owner" varchar(200),
    "Status" varchar(80) NOT NULL DEFAULT 'Pending',
    "RecordedAtUtc" timestamp with time zone NOT NULL DEFAULT now(),
    "RecordedBy" varchar(200) NOT NULL,
    "Notes" varchar(4000)
);

CREATE INDEX IF NOT EXISTS "IX_AIValidationEvidenceRecords_Release_Type_Status" ON "AIValidationEvidenceRecords" ("ReleaseVersion", "EvidenceType", "Status");
