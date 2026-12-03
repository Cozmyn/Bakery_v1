import React, { useId, useMemo, useState } from 'react'
import { Modal, Button } from '../components/ui'
import { BreadArtwork, BreadDefinitions } from './industrialBreadArtwork'
import { industrialPieceLayout, finiteMeasurement, measurementText, snapshotStats, type IndustrialPiece } from './industrialPieceLayout'
import { fmtLocal } from './live.types'

const summaryFields = [
  { key: 'heightMm', label: 'Height', unit: 'mm', divisor: 1, digits: 1 },
  { key: 'widthMm', label: 'Width', unit: 'mm', divisor: 1, digits: 1 },
  { key: 'lengthMm', label: 'Length', unit: 'mm', divisor: 1, digits: 1 },
  { key: 'volumeMm3', label: 'Volume', unit: 'L', divisor: 1000000, digits: 3 },
  { key: 'estimatedWeightG', label: 'Estimated weight', unit: 'g', divisor: 1, digits: 1 },
] as const

function volumeText(value: unknown){
  const n = finiteMeasurement(value)
  return n === null ? '—' : (n / 1000000).toFixed(3) + ' L'
}

export function IndustrialPieceView({ point, items, mode }:{ point:string, items:IndustrialPiece[], mode:'row'|'flow' }){
  const id = 'industrial-' + useId().replace(/[^a-zA-Z0-9_-]/g, '')
  const [selected, setSelected] = useState<IndustrialPiece | null>(null)
  const layout = useMemo(() => industrialPieceLayout(items, mode), [items, mode])
  const summaries = useMemo(() => summaryFields.map(field => ({...field, stats:snapshotStats(items, field.key, field.divisor)})), [items])
  const dough = point === 'P1' || point === 'P2'
  if(!items.length) return null
  return (
    <section className="industrialPointView" aria-label={point + ' schematic measured pieces'}>
      <div className="industrialPointHeading">
        <div><strong>{dough ? 'Dough' : 'Baked product'} · measured pieces</strong><span> {items.length} measurements</span></div>
        <span className="industrialSchematicLabel">Schematic · not camera footage</span>
      </div>
      <p className="industrialPointHint">{mode==='row' ? 'Reported row order, left to right. ' : 'Latest P3 samples in received order; slots are not physical lanes or tracked P1/P2 identities. '}Illustrated width/length use a common scale within this snapshot. Click or select a piece for details.</p>
      <div className="industrialBeltWindow">
        <div className="industrialBeltHeader"><span>{point} / {mode==='row' ? 'ROW VIEW' : 'RECENT SAMPLE VIEW'}</span><span>TOP VIEW</span></div>
        <div className="industrialBeltScroll" tabIndex={0} aria-label={point + ' scrollable piece illustration'}>
          <svg className="industrialBeltSvg" viewBox={`0 0 ${layout.width} ${layout.height}`} style={{ minWidth: layout.columns * 76 }} role="group" aria-label={point + ' measured product schematic'}>
            <BreadDefinitions prefix={id}/>
            <defs>
              <g id={id+'-art'}><BreadArtwork prefix={id} stage={dough ? 'dough' : 'baked'}/></g>
              <linearGradient id={id+'-belt'} x1="0" x2="0" y1="0" y2="1"><stop stopColor="#303a45"/><stop offset=".5" stopColor="#222b35"/><stop offset="1" stopColor="#303a45"/></linearGradient>
              <pattern id={id+'-slats'} width="28" height="22" patternUnits="userSpaceOnUse"><path d="M0 0 H28 M0 11 H28" stroke="#748292" opacity=".13" strokeWidth=".9"/><path d="M0 2 H28 M0 13 H28" stroke="#111820" opacity=".32"/></pattern>
            </defs>
            <rect width={layout.width} height={layout.height} fill={'url(#'+id+'-belt)'}/>
            <rect width={layout.width} height={layout.height} fill={'url(#'+id+'-slats)'}/>
            {layout.entries.map(entry => {
              const {piece, index, x, y, width, length, label} = entry
              const title = label + ' · W ' + measurementText(piece.widthMm) + ' · L ' + measurementText(piece.lengthMm) + ' · H ' + measurementText(piece.heightMm) + ' mm'
              const slotLeft = (index % layout.columns) * layout.cellWidth
              const slotTop = Math.floor(index / layout.columns) * layout.cellHeight
              return <g key={`${piece.pieceUid ?? 'sample'}:${index}`} className="industrialPieceTarget" role="button" tabIndex={0} aria-label={'Details: ' + title}
                onClick={()=>setSelected(piece)} onKeyDown={e=>{if(e.key==='Enter'||e.key===' '){e.preventDefault();setSelected(piece)}}}>
                <title>{title}</title>
                <rect className="industrialPieceHit" x={slotLeft+2} y={slotTop+2} width={layout.cellWidth-4} height={layout.cellHeight-4} rx={8} fill="transparent" stroke="#8193a6" strokeOpacity=".38" strokeDasharray={mode==='row'?'4 5':undefined} strokeWidth="1"/>
                <text x={x} y={slotTop+16} fill="#dbe5ed" textAnchor="middle" fontSize="10" fontWeight="600" pointerEvents="none">{label}</text>
                {width !== null && length !== null ? (
                  <g transform={`translate(${x-width/2} ${y-length/2}) scale(${width/100} ${length/200})`} pointerEvents="none"><use href={'#'+id+'-art'}/></g>
                ) : <g pointerEvents="none">
                  <rect x={x-21} y={y-31} width="42" height="62" rx="8" fill="none" stroke="#c3cfdb" strokeDasharray="3 4"/>
                  <text x={x} y={y+3} textAnchor="middle" fill="#dbe5ed" fontSize="10">N/A</text>
                </g>}
                <text x={x} y={slotTop+144} fill="#dbe5ed" textAnchor="middle" fontSize="10" pointerEvents="none">H {measurementText(piece.heightMm)} mm</text>
              </g>
            })}
          </svg>
        </div>
        <div className="industrialBeltHeader"><span>{mode==='row' ? 'Reported positions only' : 'Sample layout only'}</span><span>Illustration · not measured surface or position</span></div>
      </div>
      <div className="industrialSnapshotStats" aria-label="Statistics for displayed snapshot only">
        {summaries.map(s=><div key={s.key} className="industrialStat">
          <span>{s.label}</span><strong>{s.stats ? measurementText(s.stats.mean,s.digits) : '—'} <small>{s.unit}</small></strong>
          <span>Min {s.stats ? measurementText(s.stats.min,s.digits) : '—'} · Max {s.stats ? measurementText(s.stats.max,s.digits) : '—'}</span>
          <span>Mean · {s.stats?.count ?? 0}/{items.length} available</span>
        </div>)}
      </div>
      <Modal open={selected!==null} title={point+' · Piece measurements'} subtitle="Values from the selected snapshot; the drawing is illustrative." onClose={()=>setSelected(null)}
        actions={<Button tone="primary" onClick={()=>setSelected(null)}>Close</Button>}>
        {selected ? <dl className="industrialPieceDetails">
          {[
            ['Piece UID', selected.pieceUid ?? '—'],
            ['Timestamp', fmtLocal(selected.tsUtc)],
            ...(mode==='row' ? [['Row', selected.rowIndex ?? '—'], ['Position (left to right)', selected.posInRow ?? '—']] : []),
            ['Width', measurementText(selected.widthMm)+' mm'],
            ['Length', measurementText(selected.lengthMm)+' mm'],
            ['Height', measurementText(selected.heightMm)+' mm'],
            ['Volume', volumeText(selected.volumeMm3)],
            ['Estimated weight', measurementText(selected.estimatedWeightG)+' g'],
            ['Weight confidence', selected.weightConfidence ?? '—'],
            ['Dough temperature', selected.doughTemperatureC == null ? '—' : measurementText(selected.doughTemperatureC)+' °C'],
            ...(mode==='row' && selected.cohortId != null ? [['Cohort ID',selected.cohortId]] : []),
          ].map(([label,value])=><div key={String(label)}><dt>{label}</dt><dd>{value}</dd></div>)}
        </dl>:null}
      </Modal>
    </section>
  )
}
