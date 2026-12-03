import test from 'node:test'
import assert from 'node:assert/strict'
import { decodeApiResponse, requireApiArray } from './apiResponse.ts'

test('rejects SPA HTML returned as HTTP 200 by a misrouted acquisition endpoint', async () => {
  const response = new Response('<!doctype html><html></html>', { headers: { 'content-type': 'text/html' } })
  await assert.rejects(() => decodeApiResponse('/acquisition/devices', response), /Unexpected HTML response/)
})
test('accepts a valid JSON list and rejects an object rather than passing it to map', async () => {
  const response = new Response('[{"deviceKey":"P1_RULER"}]', { headers: { 'content-type': 'application/json' } })
  assert.deepEqual(requireApiArray('/acquisition/devices', await decodeApiResponse('/acquisition/devices', response)), [{ deviceKey: 'P1_RULER' }])
  assert.throws(() => requireApiArray('/acquisition/devices', { devices: [] }), /Expected a JSON array/)
})
test('preserves empty successful API responses and non-HTML text', async () => {
  assert.equal(await decodeApiResponse('/products/id', new Response(null, { status: 204 })), undefined)
  assert.equal(await decodeApiResponse('/text', new Response('ok')), 'ok')
})
