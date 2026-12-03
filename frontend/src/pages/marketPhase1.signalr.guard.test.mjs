import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'

const live = readFileSync(new URL('./live.tsx', import.meta.url), 'utf8')
const signalr = readFileSync(new URL('./liveSignalR.ts', import.meta.url), 'utf8')
const pkg = readFileSync(new URL('../../package.json', import.meta.url), 'utf8')

test('market phase 1 uses SignalR as the primary live transport', () => {
  assert.match(pkg, /"@microsoft\/signalr"/)
  assert.match(signalr, /HubConnectionBuilder/)
  assert.match(signalr, /withAutomaticReconnect/)
  assert.match(signalr, /getCsrfRequestHeaders/)
  assert.match(signalr, /headers:\s*csrfHeaders/)
  assert.match(signalr, /withCredentials:\s*true/)
  assert.match(signalr, /\/live\/hub/)
  assert.match(live, /conn\.on\('liveEvent'/)
  assert.doesNotMatch(live, /startStream\(url/)
})
