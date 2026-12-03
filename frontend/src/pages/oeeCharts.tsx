import React from 'react'
import { BarChart, Bar, CartesianGrid, Tooltip, XAxis, YAxis, ResponsiveContainer, LineChart, Line, Legend } from 'recharts'
import { PremiumTooltip, ChartColors, AppLegend, type ChartValueFormatter } from '../components/charts'

const percentFormatter: ChartValueFormatter = (value) => `${(value * 100).toFixed(1)}%`
const mixedLossFormatter: ChartValueFormatter = (value, name) => name.includes('(min)') ? `${value.toFixed(1)} min` : `${Math.round(value)} u`

export function OeeWaterfallChartCard({ wfRows }:{ wfRows: Array<Record<string, unknown>> }){
  return (
    <div className="card">
      <div className="cardTitle">Waterfall losses (per segment)</div>
      <div className="hint">Availability is shown in minutes; performance and quality losses are shown in units.</div>
      <div style={{ height: 320, marginTop: 10 }}>
        <ResponsiveContainer width="100%" height="100%">
          <BarChart data={wfRows}>
            <CartesianGrid stroke="rgba(148,163,184,0.20)" vertical={false} />
            <XAxis dataKey="segment" tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
            <YAxis tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
            <Tooltip content={<PremiumTooltip valueFormatter={mixedLossFormatter} />} />
            <Legend content={<AppLegend />} />
            <Bar dataKey="Avail loss (min)" fill={ChartColors.warn} radius={[8,8,0,0]} />
            <Bar dataKey="Perf loss (u)" fill={ChartColors.current} radius={[8,8,0,0]} />
            <Bar dataKey="Quality loss (u)" fill={ChartColors.danger} radius={[8,8,0,0]} />
          </BarChart>
        </ResponsiveContainer>
      </div>
    </div>
  )
}

export function OeeApqChartCard({ apqRows }:{ apqRows: Array<Record<string, unknown>> }){
  return (
    <div className="card">
      <div className="cardTitle">APQ overview</div>
      <div className="hint">Each segment: Availability, Performance, Quality → OEE.</div>
      <div style={{ height: 320, marginTop: 10 }}>
        <ResponsiveContainer width="100%" height="100%">
          <LineChart data={apqRows}>
            <CartesianGrid stroke="rgba(148,163,184,0.20)" vertical={false} />
            <XAxis dataKey="segment" tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
            <YAxis domain={[0,1]} tickFormatter={v => `${Math.round(Number(v) * 100)}%`} tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
            <Tooltip content={<PremiumTooltip valueFormatter={percentFormatter} />} />
            <Legend content={<AppLegend />} />
            <Line dataKey="availability" name="Availability" dot={false} stroke={ChartColors.best} strokeWidth={2.2} />
            <Line dataKey="performance" name="Performance" dot={false} stroke={ChartColors.current} strokeWidth={2.2} />
            <Line dataKey="quality" name="Quality" dot={false} stroke={ChartColors.warn} strokeWidth={2.2} strokeDasharray="6 4" />
            <Line dataKey="oee" name="OEE" dot={false} stroke={ChartColors.avg} strokeWidth={2.6} />
          </LineChart>
        </ResponsiveContainer>
      </div>
    </div>
  )
}
