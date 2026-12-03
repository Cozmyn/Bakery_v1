import React, { Suspense, lazy, useEffect, useMemo, useRef, useState } from 'react'
import { Button, UiChip, Icon, Modal, Pill, SkeletonCard } from './components/ui'
import { refreshAccessToken, revokeRefreshToken, setAuthRefreshHandler } from './components/api'
import { availableLocales, getLocale, setLocale, t } from './i18n'

const LoginPage = lazy(() => import('./pages/login'))
const LivePage = lazy(() => import('./pages/live'))
const DashboardPage = lazy(() => import('./pages/dashboard'))
const ProductsPage = lazy(() => import('./pages/products'))
const AnalyticsPage = lazy(() => import('./pages/analytics'))
const OeePage = lazy(() => import('./pages/oee'))
const ReportsPage = lazy(() => import('./pages/reports'))
const AlertsPage = lazy(() => import('./pages/alerts'))
const AcquisitionPage = lazy(() => import('./pages/acquisition'))
const AIAdvisorPage = lazy(() => import('./pages/aiAdvisor'))
const UsersPage = lazy(() => import('./pages/users'))
const AuditPage = lazy(() => import('./pages/audit'))
const SessionsPage = lazy(() => import('./pages/sessions'))

type Route = 'live' | 'dashboard' | 'alerts' | 'acquisition' | 'aiAdvisor' | 'analytics' | 'oee' | 'reports' | 'products' | 'users' | 'audit' | 'sessions'
type Theme = 'light' | 'dark'

type RouteMeta = {
  key: Route
  path: string
  label: string
  title: string
  icon: 'live'|'admin'|'logout'|'bolt'|'alert'|'factory'|'chart'|'users'|'audit'
  adminOnly?: boolean
}

const ROUTE_META: RouteMeta[] = [
  { key:'live', path:'/live', label:'nav.live', title:'title.live', icon:'live' },
  { key:'dashboard', path:'/dashboard', label:'nav.dashboard', title:'title.dashboard', icon:'factory' },
  { key:'alerts', path:'/alerts', label:'nav.alerts', title:'title.alerts', icon:'alert' },
  { key:'acquisition', path:'/acquisition', label:'nav.acquisition', title:'title.acquisition', icon:'factory' },
  { key:'aiAdvisor', path:'/ai-advisor', label:'nav.aiAdvisor', title:'title.aiAdvisor', icon:'bolt' },
  { key:'analytics', path:'/analytics', label:'nav.analytics', title:'title.analytics', icon:'chart' },
  { key:'oee', path:'/oee', label:'nav.oee', title:'title.oee', icon:'bolt' },
  { key:'reports', path:'/reports', label:'nav.reports', title:'title.reports', icon:'factory' },
  { key:'sessions', path:'/sessions', label:'nav.sessions', title:'title.sessions', icon:'users' },
  { key:'products', path:'/products', label:'nav.products', title:'title.products', icon:'admin', adminOnly:true },
  { key:'users', path:'/users', label:'nav.users', title:'title.users', icon:'users', adminOnly:true },
  { key:'audit', path:'/audit', label:'nav.audit', title:'title.audit', icon:'audit', adminOnly:true }
]

const ROUTE_BY_PATH = new Map(ROUTE_META.map(route => [route.path, route]))
const DEFAULT_AUTH_PATH = '/live'
const LOGIN_PATH = '/login'

const DEMO_MODE = String(import.meta.env.VITE_DEMO_MODE || '').toLowerCase() === 'true'
const DEMO_LABEL = import.meta.env.VITE_DEMO_LABEL || 'CLIENT DEMO - ISOLATED FROM PRODUCTION'

function normalizePath(pathname: string){
  if(!pathname || pathname === '/') return '/'
  const normalized = pathname.replace(/\/+$/, '')
  return normalized || '/'
}

function routeForPath(pathname: string){
  return ROUTE_BY_PATH.get(normalizePath(pathname)) ?? null
}

function canAccessRoute(route: RouteMeta | null, role: string | null){
  if(!route) return false
  return !route.adminOnly || role === 'Admin'
}

function syncPath(nextPath: string, mode: 'push' | 'replace' = 'push'){
  const target = normalizePath(nextPath)
  const current = normalizePath(window.location.pathname)
  if(current === target) return target
  const action = mode === 'replace' ? 'replaceState' : 'pushState'
  window.history[action]({}, '', target)
  return target
}

function LoadingPanel({ title = 'Loading page…' }:{ title?: string }){
  return (
    <div className="grid" aria-live="polite">
      <div className="card">
        <div className="cardHeader">
          <h2>{title}</h2>
          <div className="badge">Preparing UI</div>
        </div>
        <SkeletonCard lines={4} />
      </div>
      <div className="card">
        <SkeletonCard lines={5} />
      </div>
    </div>
  )
}


class PageErrorBoundary extends React.Component<{ routeTitle: string, onRetry: () => void, children: React.ReactNode }, { error: Error | null }>{
  constructor(props: { routeTitle: string, onRetry: () => void, children: React.ReactNode }){
    super(props)
    this.state = { error: null }
  }

  static getDerivedStateFromError(error: Error){
    return { error }
  }

  componentDidUpdate(prevProps: { routeTitle: string }){
    if(prevProps.routeTitle !== this.props.routeTitle && this.state.error){
      this.setState({ error: null })
    }
  }

  render(){
    if(this.state.error){
      return (
        <div className="card" role="alert">
          <div className="cardHeader">
            <div>
              <h2>{this.props.routeTitle} could not render</h2>
              <div className="muted">The rest of the application is still available. This usually means one API response field is missing or still loading.</div>
            </div>
            <Pill tone="bad">UI fallback</Pill>
          </div>
          <pre style={{ whiteSpace: 'pre-wrap', overflow: 'auto', marginTop: 12 }}>{this.state.error.message}</pre>
          <div style={{ marginTop: 12 }}>
            <Button onClick={() => { this.setState({ error: null }); this.props.onRetry() }}>Retry page</Button>
          </div>
        </div>
      )
    }
    return this.props.children
  }
}

function ShellNavLink({ route, active, onNavigate }:{ route: RouteMeta, active: boolean, onNavigate: (nextPath: string) => void }){
  return (
    <a
      href={route.path}
      className={`navItem ${active ? 'navItemActive' : ''}`}
      aria-current={active ? 'page' : undefined}
      onClick={e => {
        if(
          e.defaultPrevented ||
          e.button !== 0 ||
          e.metaKey ||
          e.ctrlKey ||
          e.shiftKey ||
          e.altKey
        ) return
        e.preventDefault()
        onNavigate(route.path)
      }}
    >
      <Icon name={route.icon} />
      <span className="label">{t(route.label)}</span>
    </a>
  )
}

function renderPage(route: Route, token: string, role: string){
  switch(route){
    case 'live': return <LivePage token={token} role={role} />
    case 'dashboard': return <DashboardPage token={token} role={role} />
    case 'alerts': return <AlertsPage token={token} role={role} />
    case 'acquisition': return <AcquisitionPage token={token} role={role} />
    case 'aiAdvisor': return <AIAdvisorPage token={token} role={role} />
    case 'analytics': return <AnalyticsPage token={token} role={role} />
    case 'oee': return <OeePage token={token} />
    case 'reports': return <ReportsPage token={token} role={role} />
    case 'products': return role === 'Admin' ? <ProductsPage token={token} /> : null
    case 'users': return role === 'Admin' ? <UsersPage token={token} role={role} /> : null
    case 'audit': return role === 'Admin' ? <AuditPage token={token} role={role} /> : null
    case 'sessions': return <SessionsPage token={token} />
    default: return null
  }
}

export default function App(){
  const [token, setToken] = useState<string | null>(null)
  const [role, setRole] = useState<string | null>(null)
  const [authChecked, setAuthChecked] = useState(false)
  const [pathname, setPathname] = useState(() => normalizePath(window.location.pathname))
  const [kiosk, setKiosk] = useState(false)
  const [theme, setTheme] = useState<Theme>(() => (localStorage.getItem('theme') as Theme) || 'light')
  const [cmd, setCmd] = useState(false)
  const [routeAnnouncement, setRouteAnnouncement] = useState('')
  const [locale, setLocaleState] = useState(() => getLocale())
  const pendingPathRef = useRef<string>(DEFAULT_AUTH_PATH)

  useEffect(() => {
    const handler = () => setLocaleState(getLocale())
    window.addEventListener('localechange', handler as EventListener)
    return () => window.removeEventListener('localechange', handler as EventListener)
  }, [])
  const mainContentRef = useRef<HTMLDivElement | null>(null)

  const navigate = (nextPath: string, mode: 'push' | 'replace' = 'push') => {
    const target = syncPath(nextPath, mode)
    setPathname(target)
  }

  useEffect(() => {
    const onPopState = () => setPathname(normalizePath(window.location.pathname))
    window.addEventListener('popstate', onPopState)
    return () => window.removeEventListener('popstate', onPopState)
  }, [])

  useEffect(() => {
    localStorage.removeItem('token')
    localStorage.removeItem('refreshToken')
    localStorage.removeItem('role')
  }, [])

  useEffect(() => {
    let cancelled = false

    setAuthRefreshHandler((nextToken, nextRole) => {
      if(cancelled) return
      setToken(nextToken)
      if(nextRole) setRole(nextRole)
    })

    const onExpired = () => {
      setToken(null)
      setRole(null)
      pendingPathRef.current = DEFAULT_AUTH_PATH
      navigate(LOGIN_PATH, 'replace')
    }

    window.addEventListener('auth-expired', onExpired)

    refreshAccessToken()
      .catch(() => null)
      .finally(() => {
        if(!cancelled) setAuthChecked(true)
      })

    return () => {
      cancelled = true
      setAuthRefreshHandler(null)
      window.removeEventListener('auth-expired', onExpired)
    }
  }, [])

  useEffect(() => {
    localStorage.setItem('theme', theme)
    document.documentElement.setAttribute('data-theme', theme)
  }, [theme])

  const routes = useMemo(() => {
    return ROUTE_META.filter(route => !route.adminOnly || role === 'Admin')
  }, [role])

  const currentRoute = routeForPath(pathname)

  useEffect(() => {
    const pageTitle = token
      ? `${currentRoute?.title ?? 'Bakery Ops'} · Bakery Ops`
      : 'Login · Bakery Ops'
    document.title = pageTitle
  }, [token, currentRoute])

  useEffect(() => {
    if(!token || !currentRoute) return
    setRouteAnnouncement(`${currentRoute.title} loaded`)
  }, [token, currentRoute])

  useEffect(() => {
    if(!token || pathname === LOGIN_PATH) return
    window.scrollTo({ top: 0, left: 0, behavior: 'auto' })
    mainContentRef.current?.focus()
  }, [token, pathname])

  useEffect(() => {
    if(!token){
      if(pathname !== LOGIN_PATH){
        pendingPathRef.current = pathname === '/' ? DEFAULT_AUTH_PATH : pathname
        navigate(LOGIN_PATH, 'replace')
      }
      return
    }

    if(pathname === '/' || pathname === LOGIN_PATH){
      navigate(DEFAULT_AUTH_PATH, 'replace')
      return
    }

    if(!currentRoute){
      navigate(DEFAULT_AUTH_PATH, 'replace')
      return
    }

    if(!canAccessRoute(currentRoute, role)){
      navigate(DEFAULT_AUTH_PATH, 'replace')
    }
  }, [token, role, pathname, currentRoute])

  useEffect(() => {
    if(!token) return
    const onKey = (e: KeyboardEvent) => {
      if((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k'){
        e.preventDefault()
        setCmd(v => !v)
      }
      if(e.key === 'F1'){
        e.preventDefault()
        window.dispatchEvent(new CustomEvent('app-action', { detail: { type: 'downtime' } }))
      }
      if(e.key === 'F2'){
        e.preventDefault()
        window.dispatchEvent(new CustomEvent('app-action', { detail: { type: 'batch' } }))
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [token])

  function handleLogin(nextToken: string, nextRole: string){
    setToken(nextToken)
    setRole(nextRole)
    const requestedRoute = routeForPath(pendingPathRef.current)
    const destination = canAccessRoute(requestedRoute, nextRole)
      ? requestedRoute?.path ?? DEFAULT_AUTH_PATH
      : DEFAULT_AUTH_PATH
    navigate(destination, 'replace')
  }

  function handleLogout(){
    revokeRefreshToken()
    setToken(null)
    setRole(null)
    pendingPathRef.current = DEFAULT_AUTH_PATH
    navigate(LOGIN_PATH, 'replace')
  }

  if(!authChecked){
    return <div className="container" style={{ maxWidth: 520 }}><LoadingPanel title="Checking session…" /></div>
  }

  if(!token){
    return (
      <Suspense fallback={<div className="container" style={{ maxWidth: 520 }}><LoadingPanel title="Loading login…" /></div>}>
        <LoginPage onLoggedIn={handleLogin} />
      </Suspense>
    )
  }

  const activeRoute = currentRoute && canAccessRoute(currentRoute, role) ? currentRoute : ROUTE_BY_PATH.get(DEFAULT_AUTH_PATH)!
  const roleLabel = role === 'Admin' ? 'Admin' : 'Operator'

  return (
    <>
      <a href="#app-main-content" className="skipLink">Skip to main content</a>
      <div className="srOnly" aria-live="polite" aria-atomic="true">{routeAnnouncement}</div>
      {DEMO_MODE && (
        <div className="demoEnvironmentBanner" role="status" aria-label="Demo environment notice">
          {DEMO_LABEL} · Data, accounts, and Docker volumes are separate from production.
        </div>
      )}
      <div className={`shell ${kiosk ? 'kiosk' : ''} ${DEMO_MODE ? 'shellWithDemoBanner' : ''}`}>
      <aside className="sidebar">
        <div className="sideBrand">
          <div className="t">Bakery Ops</div>
          <div className="s">{roleLabel} • UTC DB → Local UI</div>
          {DEMO_MODE && <div className="demoMiniPill">Demo stack</div>}
        </div>

        <nav className="nav" aria-label="Primary">
          {routes.map(route => (
            <ShellNavLink
              key={route.key}
              route={route}
              active={activeRoute.key===route.key}
              onNavigate={navigate}
            />
          ))}
          <div style={{ marginTop: 8 }} />
          <button className="navItem" onClick={handleLogout} aria-label="Log out">
            <Icon name="logout" />
            <span className="label">Logout</span>
          </button>
        </nav>
      </aside>

      <main className="main" id="app-main-content">
        <div className="topbar2">
          <div>
            <div className="title">{t(activeRoute.title)}</div>
            <div className="subtitle">Fast actions, minimal typing, audit-ready</div>
          </div>
          <div className="row">
            <Pill tone="info"><Icon name="factory" /> {roleLabel}</Pill>
            <label className="localeSelect" aria-label={t('locale.label')}>
              <span>{t('locale.label')}</span>
              <select value={locale} onChange={e => { setLocale(e.target.value); setLocaleState(getLocale()) }}>
                {availableLocales().map(item => <option key={item} value={item}>{item.toUpperCase()}</option>)}
              </select>
            </label>
            <Button tone="ghost" size="sm" onClick={() => setTheme(t => t === 'light' ? 'dark' : 'light')} aria-label={`Switch to ${theme === 'light' ? 'dark' : 'light'} theme`}>
              {theme === 'light' ? 'Dark' : 'Light'}
            </Button>
            <Button tone="ghost" size="sm" onClick={() => setKiosk(v => !v)} aria-pressed={kiosk}>
              {kiosk ? 'Exit kiosk' : 'Kiosk'}
            </Button>
            <Button tone="ghost" size="sm" onClick={() => setCmd(true)} aria-label="Open quick actions">Ctrl+K</Button>
          </div>
        </div>

        <div ref={mainContentRef} className="container" style={{ marginTop: 14 }} tabIndex={-1}>
          <PageErrorBoundary routeTitle={t(activeRoute.title)} onRetry={() => window.location.reload()}>
            <Suspense fallback={<LoadingPanel />}>
              {renderPage(activeRoute.key, token, role ?? 'Operator')}
            </Suspense>
          </PageErrorBoundary>
        </div>

        <Modal
          open={cmd}
          onClose={() => setCmd(false)}
          title="Quick actions"
          subtitle="Ctrl+K • F1 Downtime • F2 Batch"
          actions={<Button tone="ghost" onClick={() => setCmd(false)}>Close</Button>}
        >
          <div className="row" style={{ flexWrap:'wrap', gap: 8 }}>
            {routes.map(route => (
              <UiChip key={route.key} selected={activeRoute.key===route.key} onClick={() => { navigate(route.path); setCmd(false) }}>{t(route.label)}</UiChip>
            ))}
            <UiChip onClick={() => { window.dispatchEvent(new CustomEvent('app-action', { detail: { type:'downtime' } })); setCmd(false) }}>Downtime (F1)</UiChip>
            <UiChip onClick={() => { window.dispatchEvent(new CustomEvent('app-action', { detail: { type:'batch' } })); setCmd(false) }}>Batch (F2)</UiChip>
            <UiChip onClick={() => { setTheme(t => t === 'light' ? 'dark' : 'light'); setCmd(false) }}>Toggle theme</UiChip>
          </div>
          <div className="hint" style={{ marginTop: 10 }}>Kiosk mode hides menus for large screens.</div>
        </Modal>
      </main>
      </div>
    </>
  )
}
