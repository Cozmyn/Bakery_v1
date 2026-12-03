import React from 'react'
import { ResponsiveContainer, LineChart, Line, XAxis, YAxis, Tooltip, CartesianGrid, Legend, BarChart, Bar, ReferenceLine } from 'recharts'
import { AppLegend, ChartColors, PremiumTooltip, type ChartValueFormatter } from '../components/charts'

const percentFormatter: ChartValueFormatter = (value) => `${(value * 100).toFixed(1)}%`
const minutesFormatter: ChartValueFormatter = (value) => `${value.toFixed(1)} min`
const countFormatter: ChartValueFormatter = (value, name) => {
  if(name.toLowerCase().includes('speed')) return `${value.toFixed(3)} m/s`
  return `${Math.round(value)}`
}
const wasteFormatter: ChartValueFormatter = (value, name) => {
  if(name.toLowerCase().includes('giveaway')) return `${value.toFixed(3)} kg`
  return `${value.toFixed(2)} u`
}
const explainFormatter: ChartValueFormatter = (value, name) => {
  const label = name.toLowerCase()
  if(label.includes('speed')) return `${value.toFixed(3)} m/s`
  if(label.includes('growth')) return `${value.toFixed(2)} mm`
  if(label.includes('stop')) return `${value.toFixed(1)} min`
  return `${Math.round(value)}`
}

function timeTick(iso: string){
  return new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
}

export function ReportsTrendsCharts({ trendData }:{ trendData: Array<Record<string, unknown>> }){
  return (
    <div className="grid2" style={{ marginTop: 12 }}>
      <div className="cardSub">
        <div className="cardTitle reportsSubTitle">OEE & Defects</div>
        <div style={{ height: 260, marginTop: 8 }}>
          <ResponsiveContainer width="100%" height="100%">
            <LineChart data={trendData}>
              <CartesianGrid stroke="rgba(148,163,184,0.20)" vertical={false} />
              <XAxis dataKey="label" tick={{ fill: 'var(--muted)', fontSize: 11 }} tickLine={false} axisLine={{ stroke: 'var(--border)' }} minTickGap={24} />
              <YAxis tick={{ fill: 'var(--muted)', fontSize: 11 }} tickFormatter={(value) => `${Math.round(Number(value) * 100)}%`} axisLine={{ stroke: 'var(--border)' }} tickLine={false} domain={[0, 'auto']} />
              <ReferenceLine y={0.85} stroke="var(--border2)" strokeDasharray="4 4" ifOverflow="extendDomain" />
              <Tooltip content={<PremiumTooltip valueFormatter={percentFormatter} />} />
              <Legend content={<AppLegend />} />
              <Line type="monotone" dataKey="oee" name="OEE" dot={false} activeDot={{ r: 5 }} connectNulls stroke={ChartColors.avg} strokeWidth={2.8} />
              <Line type="monotone" dataKey="defectRate" name="Defect rate" dot={false} activeDot={{ r: 4 }} connectNulls stroke={ChartColors.danger} strokeWidth={2.2} />
            </LineChart>
          </ResponsiveContainer>
        </div>
      </div>

      <div className="cardSub">
        <div className="cardTitle reportsSubTitle">Waste & Giveaway</div>
        <div style={{ height: 260, marginTop: 8 }}>
          <ResponsiveContainer width="100%" height="100%">
            <LineChart data={trendData}>
              <CartesianGrid stroke="rgba(148,163,184,0.20)" vertical={false} />
              <XAxis dataKey="label" tick={{ fill: 'var(--muted)', fontSize: 11 }} tickLine={false} axisLine={{ stroke: 'var(--border)' }} minTickGap={24} />
              <YAxis yAxisId="left" tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
              <YAxis yAxisId="right" orientation="right" tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
              <Tooltip content={<PremiumTooltip valueFormatter={wasteFormatter} />} />
              <Legend content={<AppLegend />} />
              <Line yAxisId="left" type="monotone" dataKey="mixScrap" name="Mix scrap (u)" dot={false} activeDot={{ r: 4 }} connectNulls stroke={ChartColors.warn} strokeWidth={2.2} />
              <Line yAxisId="right" type="monotone" dataKey="giveaway" name="Giveaway (kg)" dot={false} activeDot={{ r: 4 }} connectNulls stroke={ChartColors.current} strokeWidth={2.2} strokeDasharray="6 4" />
            </LineChart>
          </ResponsiveContainer>
        </div>
      </div>
    </div>
  )
}

export function ReportsParetoCharts({ kind, data }:{ kind: 'downtime'|'defects', data: Array<Record<string, unknown>> }){
  const isDowntime = kind === 'downtime'
  return (
    <div style={{ height: 260, marginTop: 8 }}>
      <ResponsiveContainer width="100%" height="100%">
        <BarChart data={data} barCategoryGap="22%">
          <CartesianGrid stroke="rgba(148,163,184,0.16)" vertical={false} />
          <XAxis dataKey="name" tick={{ fill: 'var(--muted)', fontSize: 10 }} interval={0} angle={-20} textAnchor="end" height={56} tickLine={false} axisLine={{ stroke: 'var(--border)' }} />
          <YAxis tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
          <Tooltip content={<PremiumTooltip valueFormatter={isDowntime ? minutesFormatter : countFormatter} />} />
          <Bar dataKey={isDowntime ? 'minutes' : 'count'} name={isDowntime ? 'Minutes' : 'Defects'} fill={isDowntime ? ChartColors.warn : ChartColors.danger} radius={[8,8,0,0]} />
        </BarChart>
      </ResponsiveContainer>
    </div>
  )
}

export function ReportsExplainCharts({ chartData }:{ chartData: Array<Record<string, unknown>> }){
  return (
    <div className="grid2" style={{ marginTop: 12 }}>
      <div className="cardSub">
        <div className="cardTitle reportsSubTitle">Defects & Speed (seg3)</div>
        <div style={{ height: 260, marginTop: 8 }}>
          <ResponsiveContainer width="100%" height="100%">
            <LineChart data={chartData}>
              <CartesianGrid stroke="rgba(148,163,184,0.16)" vertical={false} />
              <XAxis dataKey="t" tickFormatter={timeTick} tick={{ fill: 'var(--muted)', fontSize: 11 }} tickLine={false} axisLine={{ stroke: 'var(--border)' }} minTickGap={20} />
              <YAxis tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
              <Tooltip content={<PremiumTooltip valueFormatter={explainFormatter} labelFormatter={timeTick} labelPrefix="Bucket" />} />
              <Legend content={<AppLegend />} />
              <Line type="monotone" dataKey="defects" name="Defects" dot={false} stroke={ChartColors.danger} strokeWidth={2.2} />
              <Line type="monotone" dataKey="speed" name="Seg3 speed" dot={false} stroke={ChartColors.current} strokeWidth={2.2} />
            </LineChart>
          </ResponsiveContainer>
        </div>
      </div>
      <div className="cardSub">
        <div className="cardTitle reportsSubTitle">Stops & P2 growth delta</div>
        <div style={{ height: 260, marginTop: 8 }}>
          <ResponsiveContainer width="100%" height="100%">
            <LineChart data={chartData}>
              <CartesianGrid stroke="rgba(148,163,184,0.16)" vertical={false} />
              <XAxis dataKey="t" tickFormatter={timeTick} tick={{ fill: 'var(--muted)', fontSize: 11 }} tickLine={false} axisLine={{ stroke: 'var(--border)' }} minTickGap={20} />
              <YAxis tick={{ fill: 'var(--muted)', fontSize: 11 }} axisLine={{ stroke: 'var(--border)' }} tickLine={false} />
              <Tooltip content={<PremiumTooltip valueFormatter={explainFormatter} labelFormatter={timeTick} labelPrefix="Bucket" />} />
              <Legend content={<AppLegend />} />
              <Line type="monotone" dataKey="stopS3" name="Stop S3 (min)" dot={false} stroke={ChartColors.warn} strokeWidth={2.2} />
              <Line type="monotone" dataKey="growth" name="P2 growth ΔH" dot={false} stroke={ChartColors.avg} strokeWidth={2.2} strokeDasharray="6 4" />
            </LineChart>
          </ResponsiveContainer>
        </div>
      </div>
    </div>
  )
}
