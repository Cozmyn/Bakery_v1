-- Rollback note for 20260518_000018_timescaledb_hypertables.sql
--
-- This migration intentionally changes the physical storage model for high-volume time-series tables.
-- The safe rollback strategy is:
--   1. Stop API and worker writers.
--   2. Restore the tested pre-migration PostgreSQL backup/snapshot, OR fail back to the blue/green
--      source database that was kept read-only during cutover validation.
--   3. Point application connection strings back to the restored source.
--
-- Do not run a blind DROP/RENAME rollback on a production system after the application has written
-- new events into the Timescale hypertables; doing so can lose post-migration data or duplicate rows.
-- For emergency reconciliation, use scripts/db/timescale/phase4_validate.sql to identify table state,
-- export new hypertable rows with TsUtc greater than the cutover timestamp, and import them into the
-- restored source under DBA supervision.

DO $$
BEGIN
  RAISE EXCEPTION 'Manual rollback required: restore the pre-migration database snapshot or blue/green source. See this file comments.';
END $$;
