import React, { cloneElement, isValidElement, useEffect, useId, useMemo, useRef, useState } from 'react'

export function Pill({ children, tone = 'neutral' }: { children: React.ReactNode, tone?: 'neutral'|'good'|'warn'|'bad'|'info'|'success' }){
  const normalizedTone = tone === 'success' ? 'good' : tone
  return <span className={`pill pill-${normalizedTone}`}>{children}</span>
}

export function UiChip({ children, onClick, selected }: { children: React.ReactNode, onClick?: ()=>void, selected?: boolean }){
  return (
    <button type="button" className={`chip ${selected ? 'chip-selected' : ''}`} onClick={onClick} aria-pressed={selected ? 'true' : 'false'}>
      {children}
    </button>
  )
}

type ButtonTone = 'default'|'primary'|'danger'|'ghost'
type ButtonSize = 'sm'|'md'

type ButtonProps = React.ButtonHTMLAttributes<HTMLButtonElement> & {
  tone?: ButtonTone
  size?: ButtonSize
  busy?: boolean
  busyText?: React.ReactNode
}

export function Button({
  children,
  tone = 'default',
  size = 'md',
  busy = false,
  busyText,
  className = '',
  type = 'button',
  disabled,
  ...rest
}: ButtonProps){
  return (
    <button
      type={type}
      className={`uiButton uiButton-${tone} uiButton-${size}${className ? ` ${className}` : ''}`}
      disabled={disabled || busy}
      aria-busy={busy ? 'true' : undefined}
      aria-disabled={disabled || busy ? 'true' : undefined}
      {...rest}
    >
      {busy ? (
        <>
          <span className="buttonSpinner" aria-hidden="true" />
          <span>{busyText ?? children}</span>
        </>
      ) : children}
    </button>
  )
}

export function Field({
  label,
  htmlFor,
  hint,
  labelHidden = false,
  children,
  minWidth,
}: {
  label: React.ReactNode
  htmlFor?: string
  hint?: React.ReactNode
  labelHidden?: boolean
  children: React.ReactNode
  minWidth?: number
}){
  const hintId = useId()

  const describedChild = useMemo(() => {
    if(!hint || !isValidElement(children)) return children

    const childProps = (children.props ?? {}) as { 'aria-describedby'?: string }
    const currentDescribedBy = childProps['aria-describedby']
    const ariaDescribedBy = [currentDescribedBy, hintId].filter(Boolean).join(' ')

    return cloneElement(children, {
      'aria-describedby': ariaDescribedBy,
    })
  }, [children, hint, hintId])

  return (
    <label className="field" htmlFor={htmlFor} style={minWidth ? { minWidth } : undefined}>
      <span className={labelHidden ? 'srOnly' : 'label'}>{label}</span>
      {describedChild}
      {hint ? <span id={hintId} className="fieldHint">{hint}</span> : null}
    </label>
  )
}

export function SectionHeader({
  title,
  subtitle,
  actions,
}: {
  title: React.ReactNode
  subtitle?: React.ReactNode
  actions?: React.ReactNode
}){
  return (
    <div className="pageHeader">
      <div>
        <div className="pageTitle">{title}</div>
        {subtitle ? <div className="pageSubtitle">{subtitle}</div> : null}
      </div>
      {actions ? <div className="pageHeaderActions">{actions}</div> : null}
    </div>
  )
}

export function EmptyState({
  title,
  message,
  action,
}: {
  title: React.ReactNode
  message: React.ReactNode
  action?: React.ReactNode
}){
  return (
    <div className="emptyState" role="status" aria-live="polite">
      <div className="emptyStateTitle">{title}</div>
      <div className="emptyStateMessage">{message}</div>
      {action ? <div className="emptyStateActions">{action}</div> : null}
    </div>
  )
}

export function StatusBanner({
  tone = 'info',
  title,
  message,
  actions,
  busy = false,
}: {
  tone?: 'info'|'success'|'warn'|'error'
  title: React.ReactNode
  message?: React.ReactNode
  actions?: React.ReactNode
  busy?: boolean
}){
  return (
    <div
      className={`statusBanner statusBanner-${tone}`}
      role={tone === 'error' ? 'alert' : 'status'}
      aria-live={tone === 'error' ? 'assertive' : 'polite'}
      aria-atomic="true"
    >
      <div className="statusBannerMain">
        <span className={`statusBannerIcon${busy ? ' statusBannerIcon-busy' : ''}`} aria-hidden="true">
          {busy ? <span className="buttonSpinner" /> : null}
        </span>
        <div className="statusBannerCopy">
          <div className="statusBannerTitle">{title}</div>
          {message ? <div className="statusBannerMessage">{message}</div> : null}
        </div>
      </div>
      {actions ? <div className="statusBannerActions">{actions}</div> : null}
    </div>
  )
}

export type DataTableColumn<T> = {
  key: string
  header: React.ReactNode
  render: (row: T) => React.ReactNode
  align?: 'left'|'center'|'right'
  width?: string
  className?: string
  headerClassName?: string
}

export function DataTable<T>({
  columns,
  rows,
  getRowKey,
  ariaLabel,
  empty,
  rowClassName,
}: {
  columns: DataTableColumn<T>[]
  rows: T[]
  getRowKey: (row: T, index: number) => React.Key
  ariaLabel: string
  empty?: React.ReactNode
  rowClassName?: (row: T, index: number) => string | undefined
}){
  if(rows.length === 0){
    return (
      <div className="dataTableEmpty">
        {empty ?? (
          <EmptyState
            title="No rows to show"
            message="There is no matching data for this view yet. Try a different range or wait for new production data."
          />
        )}
      </div>
    )
  }

  return (
    <div className="tableWrap dataTableWrap">
      <table className="table dataTable" aria-label={ariaLabel}>
        <caption className="srOnly">{ariaLabel}</caption>
        <thead>
          <tr>
            {columns.map(column => (
              <th
                key={column.key}
                scope="col"
                className={[
                  column.align ? `dataTableCell-${column.align}` : '',
                  column.headerClassName ?? '',
                ].filter(Boolean).join(' ') || undefined}
                style={column.width ? { width: column.width } : undefined}
              >
                {column.header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row, index) => {
            const className = rowClassName?.(row, index)
            return (
              <tr key={getRowKey(row, index)} className={className}>
                {columns.map(column => (
                  <td
                    key={column.key}
                    className={[
                      column.align ? `dataTableCell-${column.align}` : '',
                      column.className ?? '',
                    ].filter(Boolean).join(' ') || undefined}
                  >
                    {column.render(row)}
                  </td>
                ))}
              </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}

export function DeferredRender({
  children,
  fallback = null,
  timeoutMs = 250,
}: {
  children: React.ReactNode
  fallback?: React.ReactNode
  timeoutMs?: number
}){
  const [ready, setReady] = useState(false)

  useEffect(() => {
    let timeoutId: number | null = null
    let idleId: number | null = null
    const idleWindow = window as Window & {
      requestIdleCallback?: (cb: IdleRequestCallback, opts?: IdleRequestOptions) => number
      cancelIdleCallback?: (id: number) => void
    }

    if(typeof idleWindow.requestIdleCallback === 'function'){
      idleId = idleWindow.requestIdleCallback(() => setReady(true), { timeout: timeoutMs })
    }else{
      timeoutId = window.setTimeout(() => setReady(true), timeoutMs)
    }

    return () => {
      if(timeoutId != null) window.clearTimeout(timeoutId)
      if(idleId != null && typeof idleWindow.cancelIdleCallback === 'function') idleWindow.cancelIdleCallback(idleId)
    }
  }, [timeoutMs])

  return <>{ready ? children : fallback}</>
}

function isFocusable(el: HTMLElement){
  if(el.hasAttribute('disabled')) return false
  if(el.getAttribute('aria-hidden') === 'true') return false
  if(el.tabIndex < 0) return false
  if(el.closest('[hidden], [aria-hidden="true"]')) return false
  return true
}

export function Modal({ open, title, subtitle, children, actions, onClose }:{
  open: boolean
  title: string
  subtitle?: string
  children: React.ReactNode
  actions?: React.ReactNode
  onClose?: ()=>void
}){
  const titleId = useId()
  const descriptionId = useId()
  const cardRef = useRef<HTMLDivElement | null>(null)
  const closeButtonRef = useRef<HTMLButtonElement | null>(null)
  const lastActiveRef = useRef<HTMLElement | null>(null)

  useEffect(() => {
    if(!open) return

    lastActiveRef.current = document.activeElement instanceof HTMLElement ? document.activeElement : null
    const card = cardRef.current
    const previousOverflow = document.body.style.overflow
    document.body.style.overflow = 'hidden'
    closeButtonRef.current?.focus()

    const onKeyDown = (e: KeyboardEvent) => {
      if(e.key === 'Escape'){
        e.preventDefault()
        onClose?.()
        return
      }

      if(e.key !== 'Tab' || !card) return

      const focusable = Array.from(card.querySelectorAll<HTMLElement>(
        'button, [href], input, select, textarea, [tabindex]:not([tabindex="-1"])'
      )).filter(isFocusable)

      if(focusable.length === 0){
        e.preventDefault()
        card.focus()
        return
      }

      const first = focusable[0]
      const last = focusable[focusable.length - 1]
      const active = document.activeElement

      if(e.shiftKey && active === first){
        e.preventDefault()
        last.focus()
      } else if(!e.shiftKey && active === last){
        e.preventDefault()
        first.focus()
      }
    }

    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.body.style.overflow = previousOverflow
      document.removeEventListener('keydown', onKeyDown)
      lastActiveRef.current?.focus()
    }
  }, [open, onClose])

  if(!open) return null
  return (
    <div className="modalOverlay" role="presentation" onMouseDown={e => {
      if(e.target === e.currentTarget) onClose?.()
    }}>
      <div
        ref={cardRef}
        className="modalCard"
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-describedby={subtitle ? descriptionId : undefined}
        tabIndex={-1}
      >
        <div className="modalHeader">
          <div>
            <div id={titleId} className="modalTitle">{title}</div>
            {subtitle && <div id={descriptionId} className="modalSubtitle">{subtitle}</div>}
          </div>
          {onClose ? (
            <button
              ref={closeButtonRef}
              type="button"
              className="modalCloseButton"
              onClick={onClose}
              aria-label={`Close ${title}`}
            >
              <span aria-hidden="true">×</span>
            </button>
          ) : null}
        </div>
        <div className="modalBody">{children}</div>
        {actions && <div className="modalActions">{actions}</div>}
      </div>
    </div>
  )
}

export function Skeleton({ height = 12, width = '100%', radius = 12 }:{
  height?: number
  width?: number | string
  radius?: number
}){
  return <div className="skeleton" style={{ height, width, borderRadius: radius }} />
}

export function SkeletonCard({ lines = 3 }:{ lines?: number }){
  return (
    <div style={{ display:'grid', gap: 10 }}>
      <Skeleton height={14} width="55%" />
      {Array.from({ length: lines }).map((_,i) => (
        <Skeleton key={i} height={12} width={i===lines-1 ? '70%' : '100%'} />
      ))}
    </div>
  )
}

export function Icon({ name }:{ name: 'live'|'admin'|'logout'|'bolt'|'alert'|'factory'|'chart'|'users'|'audit' }){
  const common = { width:18, height:18, viewBox:'0 0 24 24', fill:'none', xmlns:'http://www.w3.org/2000/svg' }
  if(name==='live') return (
    <svg {...common}><path d="M4 12h6l2-8 2 16 2-8h4" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"/></svg>
  )
  if(name==='admin') return (
    <svg {...common}><path d="M12 2l7 4v6c0 5-3 9-7 10-4-1-7-5-7-10V6l7-4z" stroke="currentColor" strokeWidth="2"/></svg>
  )
  if(name==='logout') return (
    <svg {...common}><path d="M10 17l-1 0a4 4 0 0 1-4-4V7a4 4 0 0 1 4-4h1" stroke="currentColor" strokeWidth="2" strokeLinecap="round"/>
    <path d="M16 7l5 5-5 5" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"/>
    <path d="M21 12H10" stroke="currentColor" strokeWidth="2" strokeLinecap="round"/></svg>
  )
  if(name==='bolt') return (
    <svg {...common}><path d="M13 2L3 14h8l-1 8 11-14h-8l0-6z" stroke="currentColor" strokeWidth="2" strokeLinejoin="round"/></svg>
  )
  if(name==='alert') return (
    <svg {...common}><path d="M12 9v4" stroke="currentColor" strokeWidth="2" strokeLinecap="round"/>
    <path d="M12 17h.01" stroke="currentColor" strokeWidth="3" strokeLinecap="round"/>
    <path d="M10.3 3.6l-8.4 14.5A2 2 0 0 0 3.6 21h16.8a2 2 0 0 0 1.7-2.9L13.7 3.6a2 2 0 0 0-3.4 0z" stroke="currentColor" strokeWidth="2"/></svg>
  )
  if(name==='chart') return (
    <svg {...common}>
      <path d="M4 19V5" stroke="currentColor" strokeWidth="2" strokeLinecap="round"/>
      <path d="M4 19h16" stroke="currentColor" strokeWidth="2" strokeLinecap="round"/>
      <path d="M7 16l3-4 3 2 4-6 2 3" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"/>
    </svg>
  )
  if(name==='users') return (
    <svg {...common}>
      <path d="M17 21v-2a4 4 0 0 0-4-4H7a4 4 0 0 0-4 4v2" stroke="currentColor" strokeWidth="2" strokeLinecap="round"/>
      <path d="M12 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8z" stroke="currentColor" strokeWidth="2"/>
      <path d="M21 21v-2a3 3 0 0 0-2-2.82" stroke="currentColor" strokeWidth="2" strokeLinecap="round"/>
      <path d="M17 11a3 3 0 1 0 0-6" stroke="currentColor" strokeWidth="2"/>
    </svg>
  )
  return (
    <svg {...common}>
      <path d="M12 3l8 4v6c0 4.5-2.5 7.9-8 8-5.5-.1-8-3.5-8-8V7l8-4z" stroke="currentColor" strokeWidth="2"/>
      <path d="M8 12h8" stroke="currentColor" strokeWidth="2" strokeLinecap="round"/>
      <path d="M10 16h4" stroke="currentColor" strokeWidth="2" strokeLinecap="round"/>
      <path d="M9 8h6" stroke="currentColor" strokeWidth="2" strokeLinecap="round"/>
    </svg>
  )
}
