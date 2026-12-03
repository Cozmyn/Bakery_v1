import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { test } from 'node:test'

const migration = readFileSync(new URL('../../../backend/Database/Migrations/20260518_000018_timescaledb_hypertables.sql', import.meta.url), 'utf8')
const rollback = readFileSync(new URL('../../../backend/Database/Rollbacks/20260518_000018_timescaledb_hypertables.rollback.sql', import.meta.url), 'utf8')
const compose = readFileSync(new URL('../../../docker-compose.yml', import.meta.url), 'utf8')
const demoCompose = readFileSync(new URL('../../../docker-compose.demo.yml', import.meta.url), 'utf8')
const dryrunCompose = readFileSync(new URL('../../../docker-compose.db-dryrun.yml', import.meta.url), 'utf8')
const ci = readFileSync(new URL('../../../.github/workflows/ci.yml', import.meta.url), 'utf8')
const healthChecks = readFileSync(new URL('../../../backend/Services/HealthChecks.cs', import.meta.url), 'utf8')
const program = readFileSync(new URL('../../../backend/Program.cs', import.meta.url), 'utf8')

const requiredHypertables = [
  'MeasurementEvents',
  'VisualDefectEvents',
  'EncoderEvents',
  'OperatorEvents',
  'LineTelemetryEvents',
  'PackagingLoadEvents',
  'PackagingWeightEvents',
  'AnalyticsBuckets20'
]

test('phase 4 docker and CI database services use TimescaleDB server image', () => {
  for (const [name, text] of [
    ['docker-compose.yml', compose],
    ['docker-compose.demo.yml', demoCompose],
    ['docker-compose.db-dryrun.yml', dryrunCompose],
    ['ci.yml', ci]
  ]) {
    assert.match(text, /timescale\/timescaledb:latest-pg16/, `${name} should use TimescaleDB for database service`)
  }
})

test('phase 4 migration enables TimescaleDB and converts every required time-series table', () => {
  assert.match(migration, /CREATE EXTENSION IF NOT EXISTS timescaledb;/)
  assert.match(migration, /TimescaleMigrationAudit/)
  assert.match(migration, /create_hypertable/)

  for (const table of requiredHypertables) {
    assert.ok(migration.includes(`'${table}'`), `${table} must be targeted by migration`)
  }

  assert.doesNotMatch(migration, /add_retention_policy\(/, 'retention policies must not be enabled without approval')
  assert.doesNotMatch(migration, /drop_chunks\(/, 'raw data must not be dropped in Phase 4')
})

test('phase 4 rollback refuses blind destructive rollback', () => {
  assert.match(rollback, /Manual rollback required/)
  assert.match(rollback, /pre-migration database snapshot/i)
  assert.doesNotMatch(rollback, /DROP TABLE\s+"MeasurementEvents"/i)
})

test('phase 4 readiness verifies TimescaleDB extension and expected hypertables', () => {
  assert.match(healthChecks, /TimescaleDbReadinessHealthCheck/)
  assert.match(program, /AddCheck<TimescaleDbReadinessHealthCheck>\("timescaledb"/)
  for (const table of requiredHypertables) {
    assert.ok(healthChecks.includes(`"${table}"`), `${table} must be checked in Timescale readiness`)
  }
})
