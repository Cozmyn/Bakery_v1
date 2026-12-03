import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'

const source = readFileSync(new URL('./api.ts', import.meta.url), 'utf8')

test('api client never stores auth or refresh tokens in localStorage', () => {
  assert.equal(/localStorage\.setItem\(['\"](?:token|refreshToken|role)/.test(source), false)
  assert.equal(/localStorage\.getItem\(['\"](?:token|refreshToken|role)/.test(source), false)
})

test('api client includes credentials for refresh-cookie and CSRF flows', () => {
  assert.match(source, /credentials:\s*['\"]include['\"]/) 
  assert.match(source, /\/auth\/csrf/)
  assert.match(source, /X-CSRF-Token/)
})

test('unsafe requests attach CSRF header before calling the backend', () => {
  assert.match(source, /function\s+isUnsafeMethod/)
  assert.match(source, /const\s+csrf\s*=\s*isUnsafeMethod\(method\)\s*\?\s*await\s+getCsrfToken\(\)/)
  assert.match(source, /\.\.\.\(csrf\s*\?\s*\{\s*\[csrfHeaderName\]:\s*csrf\s*\}/s)
})

test('download helper uses cookie credentials and access-token refresh path', () => {
  assert.match(source, /export\s+async\s+function\s+apiDownload/)
  assert.match(source, /async\s+function\s+fetchDownload/)
  assert.match(source, /credentials:\s*['"]include['"]/)
  assert.match(source, /res\.status\s*===\s*401[\s\S]*refreshAccessToken\(\)/)
})
