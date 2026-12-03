-- 20260514_000002_auth_security_columns.sql
-- Step 3 enterprise auth/session hardening schema additions.
-- Kept as a separate forward migration so production databases have a clear audit trail.

ALTER TABLE IF EXISTS "Users" ADD COLUMN IF NOT EXISTS "ExternalProvider" varchar(80) NULL;
ALTER TABLE IF EXISTS "Users" ADD COLUMN IF NOT EXISTS "ExternalSubject" varchar(300) NULL;
ALTER TABLE IF EXISTS "Users" ADD COLUMN IF NOT EXISTS "MfaEnabled" boolean NOT NULL DEFAULT false;
ALTER TABLE IF EXISTS "Users" ADD COLUMN IF NOT EXISTS "MfaSecret" varchar(128) NULL;
ALTER TABLE IF EXISTS "Users" ADD COLUMN IF NOT EXISTS "LastLoginAtUtc" timestamptz NULL;
ALTER TABLE IF EXISTS "Users" ADD COLUMN IF NOT EXISTS "PasswordChangedAtUtc" timestamptz NULL;

CREATE INDEX IF NOT EXISTS "IX_Users_ExternalProvider_Subject" ON "Users" ("ExternalProvider", "ExternalSubject");
