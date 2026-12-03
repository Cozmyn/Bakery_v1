import React, { useEffect, useState } from 'react'
import { api } from '../components/api'
import { AnalyticsBucketsSection, AnalyticsHeader, AnalyticsPerSection } from './analyticsSections'
import {
  buildAnalyticsSearch,
  parseAnalyticsState,
  type AnalyticsPageState,
  type AnalyticsTab,
  type Bucket20Resp,
  type PerBreadResp,
} from './analytics.types'
import '../styles/industrialAnalytics.css'

type Props = { token: string, role: string }

const DEFAULT_ANALYTICS_STATE: AnalyticsPageState = { tab: 'per' }

function normalizeSearch(search: string) {
  return search.startsWith('?') ? search : (search ? `?${search}` : '')
}

function syncAnalyticsSearch(nextState: AnalyticsPageState, mode: 'push' | 'replace' = 'push') {
  const nextSearch = buildAnalyticsSearch(nextState)
  const currentSearch = normalizeSearch(window.location.search)
  if (currentSearch === nextSearch) return nextSearch
  const nextUrl = `${window.location.pathname}${nextSearch}${window.location.hash}`
  window.history[mode === 'replace' ? 'replaceState' : 'pushState']({}, '', nextUrl)
  return nextSearch
}

export default function AnalyticsPage({ token }: Props) {
  const [pageState, setPageState] = useState<AnalyticsPageState>(() => parseAnalyticsState(window.location.search))
  const [per, setPer] = useState<PerBreadResp | null>(null)
  const [perErr, setPerErr] = useState<string | null>(null)
  const [buckets, setBuckets] = useState<Bucket20Resp | null>(null)
  const [bucketsErr, setBucketsErr] = useState<string | null>(null)

  const tab = pageState.tab

  const setTab = (nextTab: AnalyticsTab) => {
    const nextState = { tab: nextTab }
    syncAnalyticsSearch(nextState)
    setPageState(nextState)
  }

  useEffect(() => {
    const onPopState = () => setPageState(parseAnalyticsState(window.location.search))
    window.addEventListener('popstate', onPopState)
    return () => window.removeEventListener('popstate', onPopState)
  }, [])

  useEffect(() => {
    syncAnalyticsSearch(pageState, 'replace')
  }, [])

  useEffect(() => {
    if (tab !== 'per') return
    let alive = true

    async function load() {
      const response = await api<PerBreadResp>('/analytics/per-bread?sampleEveryMinutes=3&maxInstances=30', token)
      if (!alive) return
      setPer(response)
      setPerErr(null)
    }

    load().catch(error => {
      if (alive) setPerErr(error?.message || 'Failed to load per-bread')
    })

    const timer = window.setInterval(() => {
      load().catch(() => {})
    }, 15_000)

    return () => {
      alive = false
      window.clearInterval(timer)
    }
  }, [token, tab])

  useEffect(() => {
    if (tab !== 'buckets') return
    let alive = true

    async function load() {
      const response = await api<Bucket20Resp>('/analytics/buckets20?maxBuckets=12', token)
      if (!alive) return
      setBuckets(response)
      setBucketsErr(null)
    }

    load().catch(error => {
      if (alive) setBucketsErr(error?.message || 'Failed to load buckets')
    })

    const timer = window.setInterval(() => {
      load().catch(() => {})
    }, 15_000)

    return () => {
      alive = false
      window.clearInterval(timer)
    }
  }, [token, tab])

  return (
    <div className="page analyticsPage">
      <AnalyticsHeader tab={tab} onTabChange={setTab} />

      {tab === 'per' ? (
        <AnalyticsPerSection data={per} error={perErr} />
      ) : (
        <AnalyticsBucketsSection data={buckets} error={bucketsErr} />
      )}
    </div>
  )
}
