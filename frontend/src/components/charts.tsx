import React from 'react'

export type ChartValueFormatter = (value: number, name: string) => string
export type ChartLabelFormatter = (label: string) => string

function metricLabel(name: string){
  return String(name || '').toLowerCase()
}

export function defaultChartValueFormatter(value: number, name: string){
  const label = metricLabel(name)
  if(!Number.isFinite(value)) return '—'
  if(label.includes('%') || label.includes('rate') || label.includes('oee') || label.includes('availability') || label.includes('performance') || label.includes('quality')){
    return `${(value * 100).toFixed(1)}%`
  }
  if(label.includes('eur') || label.includes('cost') || label.includes('value') || label.includes('€')){
    return `€${value.toFixed(2)}`
  }
  if(label.includes('kg')) return `${value.toFixed(2)} kg`
  if(label.includes('min')) return `${value.toFixed(1)} min`
  if(label.includes('gram') || label.includes('_g') || label.endsWith(' g') || label.includes('delta')) return `${value.toFixed(1)} g`
  if(label.includes('unit') || label.includes('count') || label.includes('pieces') || label === 'actual' || label === 'ideal' || label === 'good' || label === 'defects'){
    return `${Math.round(value)}`
  }
  if(Math.abs(value) >= 100) return value.toFixed(0)
  if(Math.abs(value) >= 10) return value.toFixed(1)
  return value.toFixed(2)
}

export function AppLegend({ payload }: { payload?: Array<{ value?: string, color?: string }> }){
  if(!payload?.length) return null
  return (
    <div className="chartLegend" aria-hidden="true">
      {payload.map((entry, idx) => (
        <div key={`${entry.value ?? 'series'}-${idx}`} className="chartLegendItem">
          <span className="chartLegendSwatch" style={{ background: entry.color ?? 'var(--muted)' }} />
          <span>{entry.value ?? 'Series'}</span>
        </div>
      ))}
    </div>
  )
}

// Premium chart helpers (consistent tooltips across the app)
export function PremiumTooltip({
  active,
  payload,
  label,
  labelPrefix,
  valueFormatter,
  labelFormatter,
}: {
  active?: boolean
  payload?: any[]
  label?: any
  labelPrefix?: string
  valueFormatter?: ChartValueFormatter
  labelFormatter?: ChartLabelFormatter
}) {
  if (!active || !payload?.length) return null

  const rows = payload
    .filter(p => p && p.value != null)
    .map(p => ({
      name: p.name ?? p.dataKey,
      value: typeof p.value === 'number' ? p.value : Number(p.value),
      color: p.color,
    }))

  const resolvedLabel = labelFormatter ? labelFormatter(String(label ?? '')) : String(label)
  const formatter = valueFormatter ?? defaultChartValueFormatter

  return (
    <div className="chartTip">
      <div className="t">{labelPrefix ? `${labelPrefix} ${resolvedLabel}` : resolvedLabel}</div>
      {rows.map((r, idx) => (
        <div key={idx} className="r">
          <span className="chartTipSwatch" style={{ background: r.color }} />
          <span className="chartTipLabel">{r.name}</span>
          <span className="tabular chartTipValue">
            {Number.isFinite(r.value) ? formatter(r.value, r.name) : '—'}
          </span>
        </div>
      ))}
    </div>
  )
}

export const ChartColors = {
  current: 'var(--accent)',
  avg: 'var(--accent2)',
  best: 'var(--good)',
  danger: 'var(--bad)',
  warn: 'var(--warn)',
  neutral: 'rgba(148,163,184,0.75)'
}
