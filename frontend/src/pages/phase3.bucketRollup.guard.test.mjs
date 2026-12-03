import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const serviceSource = readFileSync(new URL('../../../backend/Services/AnalyticsBucketService.cs', import.meta.url), 'utf8');
const workerSource = readFileSync(new URL('../../../backend/Services/AnalyticsBucketRollupWorker.cs', import.meta.url), 'utf8');
const programSource = readFileSync(new URL('../../../backend/Program.cs', import.meta.url), 'utf8');

test('Phase 3 bucket endpoints read persisted buckets instead of recomputing on request path', () => {
  const getLastBody = serviceSource.match(/public async Task<LiveBucket20Report> GetLastBuckets20[\s\S]*?\n    }/)?.[0] ?? '';
  const getAllBody = serviceSource.match(/public async Task<LiveBucket20Report> GetAllBuckets20[\s\S]*?\n    }/)?.[0] ?? '';

  assert.ok(getLastBody.includes('AnalyticsBuckets20.AsNoTracking()'));
  assert.ok(getAllBody.includes('AnalyticsBuckets20.AsNoTracking()'));
  assert.ok(serviceSource.includes('downstreamMaterializationUtc'));
  assert.ok(serviceSource.includes('finalizationSafetyCutoffUtc'));
  assert.equal(getLastBody.includes('EnsureBuckets20('), false);
  assert.equal(getAllBody.includes('EnsureBuckets20('), false);
});

test('Phase 3 registers a hosted worker as the owner of persisted 20-minute bucket generation', () => {
  assert.ok(workerSource.includes('class AnalyticsBucketRollupWorker'));
  assert.ok(workerSource.includes('EnsureBuckets20(runId, 20, ct)'));
  assert.ok(workerSource.includes('!b.IsFinal'));
  assert.ok(programSource.includes('AddHostedService<AnalyticsBucketRollupWorker>()'));
});
