import React, { useState } from 'react'
import { api, apiBase } from '../components/api'
import { Button, Field } from '../components/ui'

type Props = { onLoggedIn: (token: string, role: string) => void }

type LoginResponse = {
  token?: string
  role?: string
  email?: string
  requiresMfa?: boolean
  mfaChallengeId?: string
}

export default function LoginPage({ onLoggedIn }: Props){
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [mfaChallengeId, setMfaChallengeId] = useState<string | null>(null)
  const [mfaCode, setMfaCode] = useState('')
  const [resetOpen, setResetOpen] = useState(false)
  const [resetToken, setResetToken] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [resetNotice, setResetNotice] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e?: React.FormEvent){
    e?.preventDefault()
    setBusy(true)
    setError(null)
    try{
      if(mfaChallengeId){
        const r = await api<{token:string, role:string}>(`/auth/mfa/verify`, null, {
          method: 'POST',
          body: JSON.stringify({ challengeId: mfaChallengeId, code: mfaCode })
        })
        onLoggedIn(r.token, r.role)
        return
      }

      const r = await api<LoginResponse>(`/auth/login`, null, {
        method: 'POST',
        body: JSON.stringify({ email, password })
      })

      if(r.requiresMfa && r.mfaChallengeId){
        setMfaChallengeId(r.mfaChallengeId)
        setMfaCode('')
        return
      }

      if(r.token && r.role){
        onLoggedIn(r.token, r.role)
        return
      }

      throw new Error('Login response was incomplete.')
    }catch(e: any){
      setError(e?.message ?? 'Login failed')
    }finally{
      setBusy(false)
    }
  }

  function enterpriseLogin(){
    window.location.href = `${apiBase()}/auth/oidc/login`
  }

  async function requestReset(){
    setBusy(true)
    setError(null)
    setResetNotice(null)
    try{
      const r = await api<{message:string, developmentResetToken?: string}>('/auth/password-reset/request', null, {
        method: 'POST',
        body: JSON.stringify({ email })
      })
      setResetNotice(r.developmentResetToken ? `${r.message} Development token: ${r.developmentResetToken}` : r.message)
    }catch(e:any){
      setError(e?.message ?? 'Could not request reset')
    }finally{
      setBusy(false)
    }
  }

  async function confirmReset(){
    setBusy(true)
    setError(null)
    setResetNotice(null)
    try{
      await api('/auth/password-reset/confirm', null, {
        method: 'POST',
        body: JSON.stringify({ email, token: resetToken, newPassword })
      })
      setResetToken('')
      setNewPassword('')
      setResetOpen(false)
      setResetNotice('Password updated. Sign in with the new password.')
    }catch(e:any){
      setError(e?.message ?? 'Could not reset password')
    }finally{
      setBusy(false)
    }
  }

  const ssoEnabled = String(import.meta.env.VITE_ENABLE_ENTERPRISE_SSO || '').toLowerCase() === 'true'

  return (
    <div className="container" style={{ maxWidth: 560 }}>
      <div className="topbar" style={{ marginTop: 40 }}>
        <div className="brand">
          <h1>Bakery Line</h1>
          <span>Login</span>
        </div>
      </div>

      <form className="card" style={{ marginTop: 14 }} onSubmit={submit}>
        <div className="row" style={{ justifyContent: 'space-between' }}>
          <Field label="Email" htmlFor="login-email" minWidth={220}>
            <input id="login-email" autoComplete="username" value={email} disabled={!!mfaChallengeId} onChange={e => setEmail(e.target.value)} />
          </Field>
          {!mfaChallengeId ? (
            <Field label="Password" htmlFor="login-password" minWidth={220}>
              <input id="login-password" autoComplete="current-password" type="password" value={password} onChange={e => setPassword(e.target.value)} />
            </Field>
          ) : (
            <Field label="Authenticator code" htmlFor="login-mfa-code" minWidth={220} hint="Enter the 6-digit code from your authenticator app.">
              <input id="login-mfa-code" autoComplete="one-time-code" inputMode="numeric" value={mfaCode} onChange={e => setMfaCode(e.target.value)} />
            </Field>
          )}
        </div>
        <div className="row" style={{ marginTop: 12, justifyContent: 'space-between', gap: 10 }}>
          <div className="row" style={{ gap: 8 }}>
            {import.meta.env.DEV ? <div className="badge">Development demo login is available only when demo seed is enabled.</div> : null}
            {mfaChallengeId ? <Button tone="ghost" onClick={() => { setMfaChallengeId(null); setMfaCode('') }}>Back</Button> : null}
          </div>
          <Button type="submit" tone="primary" busy={busy}>{busy ? 'Signing in…' : mfaChallengeId ? 'Verify MFA' : 'Login'}</Button>
        </div>

        <div className="row" style={{ marginTop: 12, justifyContent: 'space-between', gap: 10 }}>
          <Button tone="ghost" onClick={() => setResetOpen(v => !v)}>{resetOpen ? 'Hide password reset' : 'Forgot password?'}</Button>
          {ssoEnabled ? <Button tone="ghost" onClick={enterpriseLogin}>Enterprise SSO</Button> : null}
        </div>

        {resetOpen && (
          <div className="infoBox" style={{ marginTop: 12 }}>
            <div style={{ fontWeight: 800 }}>Password reset</div>
            <div className="row" style={{ marginTop: 8, alignItems: 'flex-end' }}>
              <Button tone="ghost" onClick={requestReset} busy={busy}>Request reset token</Button>
            </div>
            <div className="formGrid" style={{ marginTop: 8 }}>
              <Field label="Reset token" htmlFor="reset-token">
                <input id="reset-token" value={resetToken} onChange={e => setResetToken(e.target.value)} />
              </Field>
              <Field label="New password" htmlFor="reset-new-password" hint="Minimum 12 characters with upper, lower, number, and symbol.">
                <input id="reset-new-password" type="password" value={newPassword} onChange={e => setNewPassword(e.target.value)} />
              </Field>
              <Button onClick={confirmReset} busy={busy}>Set new password</Button>
            </div>
          </div>
        )}

        {resetNotice && <div role="status" className="infoBox" style={{ marginTop: 12 }}>{resetNotice}</div>}
        {error && <div role="alert" className="error">{error}</div>}
      </form>
    </div>
  )
}
