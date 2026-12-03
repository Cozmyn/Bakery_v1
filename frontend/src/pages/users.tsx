import React, { useEffect, useMemo, useState } from 'react'
import { api } from '../components/api'
import { UiChip, Modal, Pill, SkeletonCard, Button, Field, SectionHeader, DataTable, type DataTableColumn, StatusBanner } from '../components/ui'

type Props = { token: string, role: string }

type UserRow = {
  id: string
  email: string
  role: 'Admin'|'Operator'
  isActive: boolean
  createdAtUtc?: string|null
  createdBy?: string|null
  updatedAtUtc?: string|null
  updatedBy?: string|null
}

function fmtLocal(utc?: string | null){
  return utc ? new Date(utc).toLocaleString() : '—'
}

export default function UsersPage({ token, role }: Props){
  const [items, setItems] = useState<UserRow[]|null>(null)
  const [err, setErr] = useState<string|null>(null)
  const [includeInactive, setIncludeInactive] = useState(true)
  const [busyAction, setBusyAction] = useState<'refresh'|'create'|'save'|null>(null)
  const [notice, setNotice] = useState<string|null>(null)
  const [lastLoadedAt, setLastLoadedAt] = useState<string | null>(null)

  const [createOpen, setCreateOpen] = useState(false)
  const [email, setEmail] = useState('')
  const [userRole, setUserRole] = useState<'Admin'|'Operator'>('Operator')
  const [password, setPassword] = useState('')
  const [createdTempPw, setCreatedTempPw] = useState<string|null>(null)

  const [editId, setEditId] = useState<string|null>(null)
  const editUser = useMemo(() => items?.find(x => x.id === editId) ?? null, [items, editId])
  const [editRole, setEditRole] = useState<'Admin'|'Operator'>('Operator')
  const [editActive, setEditActive] = useState(true)
  const [resetPw, setResetPw] = useState('')

  async function refresh(mode: 'initial'|'manual'|'background' = 'manual'){
    if(mode === 'manual') setBusyAction('refresh')
    try{
      setErr(null)
      const qs = includeInactive ? '?includeInactive=true' : '?includeInactive=false'
      const data = await api<UserRow[]>(`/admin/users${qs}`, token)
      setItems(data)
      setLastLoadedAt(new Date().toISOString())
      if(mode === 'manual') setNotice('User list refreshed.')
    }catch(e:any){
      setErr(e?.message ?? 'Failed to load users')
    }finally{
      if(mode === 'manual') setBusyAction(null)
    }
  }

  useEffect(() => {
    if(role !== 'Admin') return
    refresh(items ? 'background' : 'initial').catch(() => {})
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token, role, includeInactive])

  if(role !== 'Admin'){
    return (
      <div className="page">
        <div className="pageTitle">Users</div>
        <div className="card" style={{ padding: 18 }}>
          <div style={{ color:'var(--muted)' }}>Admin access required.</div>
        </div>
      </div>
    )
  }

  async function create(){
    try{
      setErr(null)
      setNotice(null)
      setBusyAction('create')
      const res = await api<any>('/admin/users', token, {
        method:'POST',
        body: JSON.stringify({ email, role: userRole, password: password.trim() ? password : null })
      })
      setCreatedTempPw(res.temporaryPassword ?? null)
      setEmail('')
      setPassword('')
      setNotice('User created successfully.')
      await refresh('background')
    }catch(e:any){
      setErr(e?.message ?? 'Failed to create user')
    }finally{
      setBusyAction(null)
    }
  }

  async function openEdit(u: UserRow){
    setEditId(u.id)
    setEditRole(u.role)
    setEditActive(u.isActive)
    setResetPw('')
  }

  async function saveEdit(){
    if(!editId) return
    try{
      setErr(null)
      setNotice(null)
      setBusyAction('save')
      await api<any>(`/admin/users/${editId}`, token, {
        method:'PUT',
        body: JSON.stringify({
          role: editRole,
          isActive: editActive,
          password: resetPw.trim() ? resetPw : null
        })
      })
      setEditId(null)
      setNotice('User updated successfully.')
      await refresh('background')
    }catch(e:any){
      setErr(e?.message ?? 'Failed to update user')
    }finally{
      setBusyAction(null)
    }
  }

  const columns: DataTableColumn<UserRow>[] = [
    {
      key: 'email',
      header: 'Email',
      render: u => <span style={{ fontWeight: 700 }}>{u.email}</span>,
      width: '34%'
    },
    {
      key: 'role',
      header: 'Role',
      render: u => <Pill tone={u.role==='Admin' ? 'info' : 'neutral'}>{u.role}</Pill>,
      width: '14%'
    },
    {
      key: 'status',
      header: 'Status',
      render: u => <Pill tone={u.isActive ? 'good' : 'warn'}>{u.isActive ? 'Active' : 'Inactive'}</Pill>,
      width: '14%'
    },
    {
      key: 'updated',
      header: 'Updated',
      render: u => <span className="dataTableMeta">{fmtLocal(u.updatedAtUtc)}</span>,
      width: '22%'
    },
    {
      key: 'actions',
      header: 'Actions',
      align: 'right',
      width: '16%',
      render: u => <Button tone="ghost" onClick={() => openEdit(u)}>Edit</Button>,
    },
  ]

  const busyMessage = busyAction === 'refresh'
    ? 'Refreshing users…'
    : busyAction === 'create'
      ? 'Creating user…'
      : busyAction === 'save'
        ? 'Saving user changes…'
        : null

  return (
    <div className="page">
      <SectionHeader
        title="Users"
        subtitle="Create operators/admins, deactivate accounts, reset passwords. All changes are audit logged."
        actions={
          <>
            <UiChip selected={includeInactive} onClick={() => setIncludeInactive(v => !v)}>
              {includeInactive ? 'Showing inactive' : 'Active only'}
            </UiChip>
            <Button tone="ghost" onClick={() => refresh('manual')} busy={busyAction === 'refresh'} busyText="Refreshing…">Refresh</Button>
            <UiChip onClick={() => { setCreatedTempPw(null); setCreateOpen(true) }}>+ Add user</UiChip>
          </>
        }
      />

      <div className="pageStatusStack">
        {busyMessage ? <StatusBanner tone="info" title={busyMessage} message={lastLoadedAt ? `Last synced ${fmtLocal(lastLoadedAt)}.` : 'Applying the latest changes to the user directory.'} busy /> : null}
        {!busyMessage && notice ? <StatusBanner tone="success" title={notice} message={lastLoadedAt ? `Last synced ${fmtLocal(lastLoadedAt)}.` : undefined} /> : null}
        {err ? <StatusBanner tone="error" title="User directory action failed" message={err} actions={<Button tone="ghost" onClick={() => refresh('manual')}>Retry</Button>} /> : null}
      </div>

      <div className="card">
        {!items ? (
          <SkeletonCard lines={6} />
        ) : (
          <DataTable
            ariaLabel="Users"
            columns={columns}
            rows={items}
            getRowKey={u => u.id}
          />
        )}
      </div>

      <Modal
        open={createOpen}
        onClose={() => setCreateOpen(false)}
        title="Add user"
        subtitle="Create a new Admin or Operator. If you leave password empty, the server generates a temporary password."
        actions={
          <div style={{ display:'flex', gap: 10, justifyContent:'flex-end' }}>
            <Button tone="ghost" onClick={() => setCreateOpen(false)}>Close</Button>
            <Button onClick={create} busy={busyAction === 'create'} busyText="Creating…">Create</Button>
          </div>
        }
      >
        <div className="formGrid">
          <Field label="Email" htmlFor="create-user-email">
            <input id="create-user-email" value={email} onChange={e => setEmail(e.target.value)} placeholder="operator@plant.com" />
          </Field>

          <Field label="Role" htmlFor="create-user-role">
            <select id="create-user-role" value={userRole} onChange={e => setUserRole(e.target.value as any)}>
              <option value="Operator">Operator</option>
              <option value="Admin">Admin</option>
            </select>
          </Field>

          <Field label="Password (optional)" htmlFor="create-user-password" hint="Leave empty to auto-generate on the server.">
            <input id="create-user-password" value={password} onChange={e => setPassword(e.target.value)} placeholder="Leave empty to auto-generate" />
          </Field>

          {createdTempPw && (
            <div className="infoBox">
              <div style={{ fontWeight: 800 }}>Temporary password</div>
              <div style={{ marginTop: 6, fontFamily:'var(--mono)' }}>{createdTempPw}</div>
              <div style={{ marginTop: 6, color:'var(--muted)', fontSize: 12 }}>Copy it now. It won't be shown again.</div>
            </div>
          )}
        </div>
      </Modal>

      <Modal
        open={!!editId}
        onClose={() => setEditId(null)}
        title="Edit user"
        subtitle={editUser ? editUser.email : ''}
        actions={
          <div style={{ display:'flex', gap: 10, justifyContent:'flex-end' }}>
            <Button tone="ghost" onClick={() => setEditId(null)}>Cancel</Button>
            <Button onClick={saveEdit} busy={busyAction === 'save'} busyText="Saving…">Save</Button>
          </div>
        }
      >
        {editUser && (
          <div className="formGrid">
            <Field label="Role" htmlFor="edit-user-role">
              <select id="edit-user-role" value={editRole} onChange={e => setEditRole(e.target.value as any)}>
                <option value="Operator">Operator</option>
                <option value="Admin">Admin</option>
              </select>
            </Field>

            <Field label="Status" htmlFor="edit-user-status">
              <select id="edit-user-status" value={editActive ? 'active' : 'inactive'} onChange={e => setEditActive(e.target.value === 'active')}>
                <option value="active">Active</option>
                <option value="inactive">Inactive</option>
              </select>
            </Field>

            <Field label="Reset password (optional)" htmlFor="edit-user-password">
              <input id="edit-user-password" value={resetPw} onChange={e => setResetPw(e.target.value)} placeholder="Set a new password" />
            </Field>

            <div className="hintBox">
              <div style={{ fontWeight: 700 }}>Note</div>
              <div style={{ marginTop: 4, color:'var(--muted)', fontSize: 12 }}>
                Deactivating a user blocks login immediately. All changes are stored in the audit log.
              </div>
            </div>
          </div>
        )}
      </Modal>
    </div>
  )
}
