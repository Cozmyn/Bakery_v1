import React from 'react'
import { ResponsiveContainer, LineChart, Line, XAxis, YAxis, Tooltip, CartesianGrid } from 'recharts'
import { ChartColors, PremiumTooltip, type ChartValueFormatter } from '../components/charts'

const litersFormatter: ChartValueFormatter = (value) => `${value.toFixed(3)} L`

export default function LiveTrendChart({ chartPoints, metricLabel, note }:{ chartPoints: any[], metricLabel?: string, note?: string | null }){
  return (
    <section className="card liveChartCard">
      <div className="cardHeader">
        <h2>Current vs Avg last 10 vs Best last 10</h2>
        <span className="badge">Metric: {metricLabel ?? 'P3 Volume (L)'} • Best = lowest OOT rate</span>
      </div>
      {note ? <div className="hint" style={{ marginTop: -4, marginBottom: 8 }}>{note}</div> : null}
      <div style={{ height: 170 }}>
        <ResponsiveContainer width="100%" height="100%">
          <LineChart data={chartPoints}>
            <CartesianGrid stroke="rgba(148,163,184,0.20)" vertical={false} />
            <XAxis dataKey="idx" tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
            <YAxis tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
            <Tooltip content={<PremiumTooltip labelPrefix="idx" valueFormatter={litersFormatter} />} />
            <Line type="monotone" dataKey="current" name="Current" dot={false} stroke={ChartColors.current} strokeWidth={2.5} />
            <Line type="monotone" dataKey="avg10" name="Avg last 10" dot={false} stroke={ChartColors.avg} strokeWidth={2.2} strokeDasharray="6 4" />
            <Line type="monotone" dataKey="best10" name="Best last 10" dot={false} stroke={ChartColors.best} strokeWidth={2.2} />
          </LineChart>
        </ResponsiveContainer>
      </div>
    </section>
  )
}
