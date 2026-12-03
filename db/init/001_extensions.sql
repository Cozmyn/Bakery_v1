-- Runs on first DB initialization (fresh volume)
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- Phase 4: deployment now uses the TimescaleDB PostgreSQL image.
-- Keep this in init for fresh Docker volumes; the canonical migration also enables it for existing DBs.
CREATE EXTENSION IF NOT EXISTS timescaledb;
