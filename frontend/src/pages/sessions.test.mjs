import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'

const source = readFileSync(new URL('./sessions.tsx', import.meta.url), 'utf8')

test('security sessions page exposes MFA setup, confirm, disable and session revoke flows', () => {
  assert.match(source, /\/auth\/mfa\/setup\/start/)
  assert.match(source, /\/auth\/mfa\/setup\/confirm/)
  assert.match(source, /\/auth\/mfa\/disable/)
  assert.match(source, /\/auth\/sessions/)
  assert.match(source, /method:\s*['\"]DELETE['\"]/) 
})

test('security sessions page identifies the current session and shows manual-entry MFA key', () => {
  assert.match(source, /isCurrent/)
  assert.match(source, /Current/)
  assert.match(source, /manualEntryKey/)
})
