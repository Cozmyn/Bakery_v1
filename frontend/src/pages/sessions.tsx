import React, { useEffect, useState } from 'react'
import { api } from '../components/api'
import { Button, DataTable, Field, Pill, SectionHeader, StatusBanner, type DataTableColumn } from '../components/ui'

type Props = { token: string }

type SessionRow = {
  sessionId: string
  createdAtUtc: string
  lastSeenAtUtc: string
  expiresAtUtc: string
  ipAddress?: string | null
  userAgent?: string | null
  provider: string
  isCurrent: boolean
}

type MfaSetup = {
  setupId: string
  manualEntryKey: string
  otpauthUri: string
}

function fmt(utc?: string | null){
  return utc ? new Date(utc).toLocaleString() : '—'
}

export default function SessionsPage({ token }: Props){
  const [sessions, setSessions] = useState<SessionRow[] | null>(null)
  const [mfaEnabled, setMfaEnabled] = useState(false)
  const [setup, setSetup] = useState<MfaSetup | null>(null)
  const [mfaCode, setMfaCode] = useState('')
  const [disableCode, setDisableCode] = useState('')
  const [disablePassword, setDisablePassword] = useState('')
  const [notice, setNotice] = useState<string | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [busy, setBusy] = useState<string | null>(null)

  async function refresh(){
    try{
      setErr(null)
      const [sessionRows, mfa] = await Promise.all([
        api<SessionRow[]>('/auth/sessions', token),
        api<{enabled:boolean}>('/auth/mfa/status', token)
      ])
      setSessions(sessionRows)
      setMfaEnabled(mfa.enabled)
    }catch(e:any){
      setErr(e?.message ?? 'Failed to load security settings')
    }
  }

  useEffect(() => {
    refresh().catch(() => {})
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token])

  async function revoke(sessionId: string){
    try{
      setBusy(sessionId)
      setErr(null)
      await api(`/auth/sessions/${encodeURIComponent(sessionId)}`, token, { method: 'DELETE' })
      setNotice('Session revoked.')
      await refresh()
    }catch(e:any){
      setErr(e?.message ?? 'Could not revoke session')
    }finally{
      setBusy(null)
    }
  }

  async function startMfa(){
    try{
      setBusy('mfa-start')
      setErr(null)
      setNotice(null)
      const res = await api<MfaSetup>('/auth/mfa/setup/start', token, { method: 'POST' })
      setSetup(res)
    }catch(e:any){
      setErr(e?.message ?? 'Could not start MFA setup')
    }finally{
      setBusy(null)
    }
  }

  async function confirmMfa(){
    if(!setup) return
    try{
      setBusy('mfa-confirm')
      setErr(null)
      await api('/auth/mfa/setup/confirm', token, {
        method: 'POST',
        body: JSON.stringify({ setupId: setup.setupId, code: mfaCode })
      })
      setSetup(null)
      setMfaCode('')
      setNotice('MFA enabled for your account.')
      await refresh()
    }catch(e:any){
      setErr(e?.message ?? 'Could not enable MFA')
    }finally{
      setBusy(null)
    }
  }

  async function disableMfa(){
    try{
      setBusy('mfa-disable')
      setErr(null)
      await api('/auth/mfa/disable', token, {
        method: 'POST',
        body: JSON.stringify({ code: disableCode, password: disablePassword || null })
      })
      setDisableCode('')
      setDisablePassword('')
      setNotice('MFA disabled.')
      await refresh()
    }catch(e:any){
      setErr(e?.message ?? 'Could not disable MFA')
    }finally{
      setBusy(null)
    }
  }

  const columns: DataTableColumn<SessionRow>[] = [
    {
      key: 'provider',
      header: 'Provider',
      render: s => <Pill tone={s.provider.includes('mfa') ? 'good' : s.provider === 'oidc' ? 'info' : 'neutral'}>{s.provider}</Pill>,
      width: '14%'
    },
    {
      key: 'lastSeen',
      header: 'Last seen',
      render: s => <span>{fmt(s.lastSeenAtUtc)} {s.isCurrent ? <Pill tone="success">Current</Pill> : null}</span>,
      width: '24%'
    },
    {
      key: 'expires',
      header: 'Expires',
      render: s => fmt(s.expiresAtUtc),
      width: '18%'
    },
    {
      key: 'device',
      header: 'Device',
      render: s => <span className="dataTableMeta">{s.ipAddress ?? 'unknown'} · {(s.userAgent ?? 'unknown').slice(0, 80)}</span>,
      width: '34%'
    },
    {
      key: 'actions',
      header: 'Actions',
      align: 'right',
      render: s => <Button tone="ghost" busy={busy === s.sessionId} onClick={() => revoke(s.sessionId)}>Revoke</Button>,
      width: '10%'
    }
  ]

  return (
    <div className="page">
      <SectionHeader
        title="Security & Sessions"
        subtitle="Manage browser sessions and time-based MFA for your account."
        actions={<Button tone="ghost" onClick={refresh}>Refresh</Button>}
      />

      <div className="pageStatusStack">
        {notice ? <StatusBanner tone="success" title={notice} /> : null}
        {err ? <StatusBanner tone="error" title="Security action failed" message={err} /> : null}
      </div>

      <div className="card" style={{ marginBottom: 14 }}>
        <div className="cardHeader">
          <h2>Multi-factor authentication</h2>
          <Pill tone={mfaEnabled ? 'good' : 'warn'}>{mfaEnabled ? 'Enabled' : 'Not enabled'}</Pill>
        </div>
        {!mfaEnabled && !setup ? (
          <div className="row" style={{ justifyContent: 'space-between' }}>
            <div style={{ color: 'var(--muted)' }}>Use an authenticator app to require a 6-digit code at login.</div>
            <Button onClick={startMfa} busy={busy === 'mfa-start'}>Set up MFA</Button>
          </div>
        ) : null}

        {setup ? (
          <div className="formGrid">
            <div className="infoBox">
              <div style={{ fontWeight: 800 }}>Manual key</div>
              <div style={{ fontFamily: 'var(--mono)', marginTop: 6 }}>{setup.manualEntryKey}</div>
              <div style={{ marginTop: 6, color: 'var(--muted)', fontSize: 12 }}>Add this key to your authenticator app. The otpauth URI is below for QR generation by your enterprise device-management tooling.</div>
              <div style={{ fontFamily: 'var(--mono)', marginTop: 8, wordBreak: 'break-all' }}>{setup.otpauthUri}</div>
            </div>
            <Field label="6-digit code" htmlFor="mfa-confirm-code">
              <input id="mfa-confirm-code" inputMode="numeric" value={mfaCode} onChange={e => setMfaCode(e.target.value)} />
            </Field>
            <Button onClick={confirmMfa} busy={busy === 'mfa-confirm'}>Confirm and enable</Button>
          </div>
        ) : null}

        {mfaEnabled ? (
          <div className="formGrid">
            <Field label="Authenticator code" htmlFor="mfa-disable-code" hint="Or provide your current password below.">
              <input id="mfa-disable-code" inputMode="numeric" value={disableCode} onChange={e => setDisableCode(e.target.value)} />
            </Field>
            <Field label="Current password" htmlFor="mfa-disable-password">
              <input id="mfa-disable-password" type="password" value={disablePassword} onChange={e => setDisablePassword(e.target.value)} />
            </Field>
            <Button tone="danger" onClick={disableMfa} busy={busy === 'mfa-disable'}>Disable MFA</Button>
          </div>
        ) : null}
      </div>

      <div className="card">
        <div className="cardHeader"><h2>Active sessions</h2></div>
        {sessions ? (
          <DataTable
            ariaLabel="Active sessions"
            columns={columns}
            rows={sessions}
            getRowKey={s => s.sessionId}
          />
        ) : <div className="dataTableMeta">Loading sessions…</div>}
      </div>
    </div>
  )
}
