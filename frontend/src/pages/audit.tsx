import React, { useEffect, useMemo, useState } from 'react'
import { api } from '../components/api'
import { UiChip, Modal, Pill, SkeletonCard, Button, Field, SectionHeader, DataTable, type DataTableColumn } from '../components/ui'

type Props = { token: string, role: string }

type AuditRow = {
  id: string
  tsUtc: string
  method: string
  path: string
  action: string
  userEmail?: string|null
  userRole?: string|null
  entityType?: string|null
  entityId?: string|null
  ipAddress?: string|null
  statusCode: number
  detailJson?: string|null
}

export default function AuditPage({ token, role }: Props){
  const [days, setDays] = useState(7)
  const [qUser, setQUser] = useState('')
  const [qEntity, setQEntity] = useState('')
  const [items, setItems] = useState<AuditRow[]>([])
  const [hasMore, setHasMore] = useState(false)
  const [nextBeforeUtc, setNextBeforeUtc] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)
  const [loaded, setLoaded] = useState(false)
  const [err, setErr] = useState<string|null>(null)
  const [openId, setOpenId] = useState<string|null>(null)

  const selected = useMemo(() => items.find(x => x.id === openId) ?? null, [items, openId])

  async function loadPage(reset: boolean){
    if(role !== 'Admin') return
    setLoading(true)
    try{
      setErr(null)
      const qs = new URLSearchParams()
      qs.set('days', String(days))
      qs.set('limit', '250')
      if(!reset && nextBeforeUtc) qs.set('beforeUtc', nextBeforeUtc)
      if(qUser.trim()) qs.set('userEmail', qUser.trim())
      if(qEntity.trim()) qs.set('entityType', qEntity.trim())
      const res = await api<{items: AuditRow[], hasMore: boolean, nextBeforeUtc?: string | null}>(`/audit?${qs.toString()}`, token)
      setItems(prev => reset ? res.items : [...prev, ...res.items])
      setHasMore(!!res.hasMore)
      setNextBeforeUtc(res.nextBeforeUtc ?? null)
      setLoaded(true)
    }catch(e:any){
      setErr(e?.message ?? 'Failed to load audit log')
    }finally{
      setLoading(false)
    }
  }

  useEffect(() => {
    if(role !== 'Admin') return
    setItems([])
    setNextBeforeUtc(null)
    setHasMore(false)
    setLoaded(false)
    loadPage(true)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token, role, days, qUser, qEntity])

  if(role !== 'Admin'){
    return (
      <div className="page">
        <div className="pageTitle">Audit Log</div>
        <div className="card" style={{ padding: 18 }}>
          <div style={{ color:'var(--muted)' }}>Admin access required.</div>
        </div>
      </div>
    )
  }

  function toneForMethod(m:string): 'neutral'|'info'|'warn'|'bad'{
    if(m === 'POST') return 'info'
    if(m === 'PUT' || m === 'PATCH') return 'warn'
    if(m === 'DELETE') return 'bad'
    return 'neutral'
  }

  function toneForStatus(code:number): 'good'|'warn'|'bad'{
    if(code >= 500) return 'bad'
    if(code >= 400) return 'warn'
    return 'good'
  }

  const columns: DataTableColumn<AuditRow>[] = [
    {
      key: 'time',
      header: 'Time',
      width: '16%',
      render: a => <span className="dataTableMeta">{new Date(a.tsUtc).toLocaleString()}</span>,
    },
    {
      key: 'user',
      header: 'User',
      width: '18%',
      render: a => (
        <div style={{ display:'flex', gap: 8, alignItems:'center', flexWrap:'wrap' }}>
          <span style={{ fontWeight: 700 }}>{a.userEmail ?? '—'}</span>
          {a.userRole && <Pill tone="neutral">{a.userRole}</Pill>}
        </div>
      ),
    },
    {
      key: 'action',
      header: 'Action',
      width: '24%',
      render: a => (
        <div style={{ display:'grid', gap: 6 }}>
          <div style={{ display:'flex', gap: 8, alignItems:'center', flexWrap:'wrap' }}>
            <Pill tone={toneForMethod(a.method)}>{a.method}</Pill>
            <span className="mono" style={{ fontSize: 12 }}>{a.path}</span>
          </div>
        </div>
      ),
    },
    {
      key: 'entity',
      header: 'Entity',
      width: '16%',
      render: a => (
        <div style={{ fontSize: 12 }}>
          <span style={{ fontWeight: 700 }}>{a.entityType ?? '—'}</span>
          {a.entityId && <span className="dataTableMeta"> · {a.entityId}</span>}
        </div>
      ),
    },
    {
      key: 'ip',
      header: 'IP',
      width: '10%',
      render: a => <span className="mono dataTableMeta">{a.ipAddress ?? '—'}</span>,
    },
    {
      key: 'status',
      header: 'Status',
      width: '8%',
      render: a => <Pill tone={toneForStatus(a.statusCode)}>{a.statusCode}</Pill>,
    },
    {
      key: 'detail',
      header: 'Detail',
      align: 'right',
      width: '8%',
      render: a => <Button tone="ghost" onClick={() => setOpenId(a.id)}>Open</Button>,
    },
  ]

  return (
    <div className="page">
      <SectionHeader
        title="Audit Log"
        subtitle="Every mutating action is recorded with UTC timestamp, user, route, status, entity hint, and IP."
        actions={
          <>
            <UiChip selected={days===7} onClick={() => setDays(7)}>7d</UiChip>
            <UiChip selected={days===30} onClick={() => setDays(30)}>30d</UiChip>
            <UiChip selected={days===90} onClick={() => setDays(90)}>90d</UiChip>
          </>
        }
      />

      <div className="card" style={{ marginBottom: 12 }}>
        <div className="filtersRow">
          <Field label="User filter" htmlFor="audit-user-filter" minWidth={220}>
            <input id="audit-user-filter" value={qUser} onChange={e => setQUser(e.target.value)} placeholder="e.g. user@example.com" />
          </Field>
          <Field label="Entity filter" htmlFor="audit-entity-filter" minWidth={220}>
            <input id="audit-entity-filter" value={qEntity} onChange={e => setQEntity(e.target.value)} placeholder="e.g. products, prompts, batches" />
          </Field>
          <div style={{ color:'var(--muted)', fontSize: 12, marginLeft:'auto' }}>
            {loaded ? `${items.length} records loaded${hasMore ? ' • more available' : ''}` : '—'}
          </div>
        </div>
      </div>

      {err && <div className="warnBox">{err}</div>}

      <div className="card">
        {!loaded ? (
          <SkeletonCard lines={8} />
        ) : (
          <>
            <DataTable
              ariaLabel="Audit log"
              columns={columns}
              rows={items}
              getRowKey={a => a.id}
            />
            {hasMore && (
              <div className="actions" style={{ marginTop: 12, justifyContent: 'center' }}>
                <Button tone="ghost" onClick={() => loadPage(false)} busy={loading} busyText="Loading older records…">Load older records</Button>
              </div>
            )}
          </>
        )}
      </div>

      <Modal
        open={!!openId}
        onClose={() => setOpenId(null)}
        title="Audit Detail"
        subtitle={selected ? `${selected.method} ${selected.path}` : ''}
        actions={
          <div style={{ display:'flex', justifyContent:'flex-end' }}>
            <Button tone="ghost" onClick={() => setOpenId(null)}>Close</Button>
          </div>
        }
      >
        {selected ? (
          <div style={{ display:'grid', gap: 10 }}>
            <div className="kvGrid">
              <div className="kv">
                <div className="k">Timestamp (UTC)</div>
                <div className="v mono">{selected.tsUtc}</div>
              </div>
              <div className="kv">
                <div className="k">User</div>
                <div className="v">{selected.userEmail ?? '—'}</div>
              </div>
              <div className="kv">
                <div className="k">Role</div>
                <div className="v">{selected.userRole ?? '—'}</div>
              </div>
              <div className="kv">
                <div className="k">Entity</div>
                <div className="v">{selected.entityType ?? '—'}{selected.entityId ? ` / ${selected.entityId}` : ''}</div>
              </div>
              <div className="kv">
                <div className="k">IP</div>
                <div className="v mono">{selected.ipAddress ?? '—'}</div>
              </div>
              <div className="kv">
                <div className="k">Status</div>
                <div className="v">{selected.statusCode}</div>
              </div>
            </div>

            <div className="jsonBox">
              <div style={{ fontWeight: 800, marginBottom: 8 }}>Detail JSON</div>
              <pre style={{ margin: 0, whiteSpace:'pre-wrap', fontSize: 12, lineHeight: 1.35 }}>
{selected.detailJson ?? '—'}
              </pre>
            </div>
          </div>
        ) : (
          <SkeletonCard lines={6} />
        )}
      </Modal>
    </div>
  )
}
