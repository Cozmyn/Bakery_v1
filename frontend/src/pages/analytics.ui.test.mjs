import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'

const sections = readFileSync(new URL('./analyticsSections.tsx', import.meta.url), 'utf8')
const types = readFileSync(new URL('./analytics.types.ts', import.meta.url), 'utf8')

test('live report UI shows pieces/hour for 20-minute buckets', () => {
  assert.match(sections, /P1 pieces\/hour/)
  assert.match(sections, /P3 pieces\/hour/)
  assert.match(sections, /Packaged pieces\/hour/)
  assert.match(sections, /20-min buckets/)
})

test('live report UI shows average box weight and amount over minimum', () => {
  assert.match(sections, /Average box weight/)
  assert.match(sections, /Average over minimum/)
  assert.match(sections, /Total over minimum/)
  assert.match(types, /averageOverMinimumG/)
  assert.match(types, /totalOverMinimumKg/)
})

test('live report UI clearly marks partial packaging', () => {
  assert.match(sections, /Packaging completeness/)
  assert.match(sections, /PartialMissingWeights/)
  assert.match(sections, /missing weights/)
  assert.match(types, /metricsFinal/)
})

test('live report UI does not show missing packaging values as zero', () => {
  assert.match(sections, /return '—'/)
  assert.match(sections, /MissingProductsPerBox/)
  assert.match(sections, /MissingMinimumBoxWeight/)
})
