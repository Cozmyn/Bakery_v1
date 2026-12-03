import React, { useId, useMemo, useState } from 'react'
import { Modal, Button } from '../components/ui'
import { BreadThumbnail } from './industrialBreadArtwork'
import { finiteMeasurement, measurementText, snapshotStats, pieceLabel, latestPieceTime, type IndustrialPiece, type PointName } from './industrialPieceLayout'
import { fmtLocal } from './live.types'

const summaryFields = [
  { key: 'heightMm', label: 'Height', unit: 'mm', divisor: 1, digits: 1 },
  { key: 'widthMm', label: 'Width', unit: 'mm', divisor: 1, digits: 1 },
  { key: 'lengthMm', label: 'Length', unit: 'mm', divisor: 1, digits: 1 },
  { key: 'volumeMm3', label: 'Volume', unit: 'L', divisor: 1000000, digits: 3 },
  { key: 'estimatedWeightG', label: 'Est. weight', unit: 'g', divisor: 1, digits: 1 },
] as const
const stages={P1:'Before proofing',P2:'After proofing',P3:'Finished product after cooling / freezing'} as const
function volumeText(value: unknown){
  const n = finiteMeasurement(value)
  return n === null ? '—' : (n / 1000000).toFixed(3)
}

type GridProps={point:PointName,items:IndustrialPiece[],mode:'row'|'flow',scale:number,prefix:string,onSelect:(piece:IndustrialPiece)=>void}
export function PieceMeasurementGrid({point,items,mode,scale,prefix,onSelect}:GridProps){
  return <div className="pieceMeasurementGrid" data-point-grid={point}>
    {items.map((piece,index)=>{
      const label=pieceLabel(piece,mode,index)
      const rowText=piece.rowIndex!=null ? 'Row '+piece.rowIndex : mode==='flow'?'Flow':'Row —'
      return <button type="button" className="pieceMeasurementCard" data-piece-card={point} key={`${piece.pieceUid ?? 'sample'}:${index}`} onClick={()=>onSelect(piece)}>
        <span className="pieceMeasurementTop"><strong>{label}</strong><span>{rowText}</span></span>
        <span className="pieceThumbnailWell"><BreadThumbnail prefix={prefix+'-'+index} point={point} piece={piece} scale={scale}/></span>
        <span className="pieceDimensions" aria-label="Dimensions in millimetres">
          <span><small>W · mm</small><b>{measurementText(piece.widthMm)}</b></span>
          <span><small>L · mm</small><b>{measurementText(piece.lengthMm)}</b></span>
          <span><small>H · mm</small><b>{measurementText(piece.heightMm)}</b></span>
        </span>
        <span className="pieceValues"><span><small>Volume</small><b>{volumeText(piece.volumeMm3)} <em>L</em></b></span><span><small>Est. weight</small><b>{measurementText(piece.estimatedWeightG)} <em>g</em></b></span></span>
        <span className="pieceMeasurementFooter"><span>Confidence: <b>{piece.weightConfidence ?? '—'}</b></span>{piece.doughTemperatureC!=null?<span>Dough: <b>{measurementText(piece.doughTemperatureC)} °C</b></span>:null}</span>
        <span className="pieceDetailsLink">Details <span aria-hidden="true">›</span></span>
      </button>
    })}
  </div>
}

// P3 is a flow of samples, not a row of physical lanes. A compact, split
// table shows the complete recent sample set without making the page excessively tall.
function PieceFlowTable({point,items,scale,prefix,onSelect}:GridProps){
  const half=Math.ceil(items.length/2)
  const groups=items.length>12?[items.slice(0,half),items.slice(half)]:[items]
  return <div className="pieceFlowGrid" data-point-grid={point}>
    {groups.map((group,g)=><div className="pieceFlowTableWrap" key={g}>
      <table className="pieceFlowTable">
        <thead><tr><th scope="col">Sample</th><th scope="col">W / L / H <small>mm</small></th><th scope="col">Vol. <small>L</small></th><th scope="col">Est. wt. <small>g</small></th><th scope="col">Confidence / temp.</th></tr></thead>
        <tbody>{group.map((piece,i)=>{
          const index=(g===0?0:half)+i
          return <tr key={`${piece.pieceUid??'sample'}:${index}`} data-piece-card={point}>
            <td><button className="pieceFlowSelect" type="button" onClick={()=>onSelect(piece)} aria-label={'Details for sample '+(index+1)}>
              <span className="pieceFlowArt"><BreadThumbnail prefix={prefix+'-'+index} point={point} piece={piece} scale={scale}/></span>
              <span className="pieceFlowId"><strong>#{index+1}</strong><small>{piece.rowIndex!=null?'Row '+piece.rowIndex:'Flow'}</small><span aria-hidden="true">›</span></span>
            </button></td>
            <td><span className="pieceFlowDims">{measurementText(piece.widthMm)} / {measurementText(piece.lengthMm)} / {measurementText(piece.heightMm)}</span></td>
            <td className="pieceFlowNumber">{volumeText(piece.volumeMm3)}</td>
            <td className="pieceFlowNumber">{measurementText(piece.estimatedWeightG)}</td>
            <td><span className="pieceFlowConfidence">Confidence: <b>{piece.weightConfidence??'—'}</b></span>{piece.doughTemperatureC!=null?<small className="pieceFlowSecondary">Dough: {measurementText(piece.doughTemperatureC)} °C</small>:null}{piece.posInRow!=null?<small className="pieceFlowSecondary">Reported pos. {piece.posInRow}</small>:null}</td>
          </tr>
        })}</tbody>
      </table>
    </div>)}
  </div>
}

type ViewProps={point:PointName,items:IndustrialPiece[],mode:'row'|'flow',scale:number,running:boolean,connected:boolean,readError?:string}
export function IndustrialPieceView({point,items,mode,scale,running,connected,readError}:ViewProps){
  const id='piece-'+useId().replace(/[^a-zA-Z0-9_-]/g,'')
  const [selected,setSelected]=useState<IndustrialPiece|null>(null)
  const summaries=useMemo(()=>summaryFields.map(field=>({...field,stats:snapshotStats(items,field.key,field.divisor)})),[items])
  const latest=latestPieceTime(items)
  const stale=latest!==null && Date.now()-latest>120000
  return <section className="industrialPointView" data-measurement-point={point} aria-label={point+' measurements'}>
    <div className="piecePointMeta">
      <span><strong>{stages[point]}</strong><span className="piecePointCount">{items.length} measurements</span></span>
      <span className={`piecePointState ${!items.length||!connected||stale?'is-muted':'is-current'}`}>{!running?'No active run':!items.length?'Awaiting measurements':!connected||stale?'Last available samples':'Live samples'}</span>
    </div>
    {!items.length ? <div className="piecePointEmpty" role="status">
      <strong>{!running?'No active production run':point+' has not reported measurements for this run yet.'}</strong>
      <span>{!running?'Start a production run or simulator to receive data.':point==='P1'?'Waiting for upstream measurements.':point==='P2'?'Measurements arrive after the product passes proofing.':'Measurements arrive after baking, inspection and cooling / freezing.'}</span>
      {readError?<span>Point read unavailable: {readError}</span>:null}
    </div>:<>
      <div className="piecePointCaption"><span>{mode==='row'?'Latest reported row · left to right':'Recent P3 samples · not physical lanes'}</span><span>Last measurement: {latest===null?'—':fmtLocal(new Date(latest).toISOString())}</span></div>
      {readError?<div className="pieceReadWarning">Point refresh unavailable; displaying last received measurements.</div>:null}
      {mode==='flow'?<PieceFlowTable point={point} items={items} mode={mode} scale={scale} prefix={id} onSelect={setSelected}/>:<PieceMeasurementGrid point={point} items={items} mode={mode} scale={scale} prefix={id} onSelect={setSelected}/>}

      <div className="pieceSummary" aria-label="Statistics for displayed snapshot">
        {summaries.map(s=><div key={s.key}><span>{s.label} · {s.unit}</span><strong>{s.stats?measurementText(s.stats.mean,s.digits):'—'} <small>avg</small></strong><span>Min {s.stats?measurementText(s.stats.min,s.digits):'—'} · Max {s.stats?measurementText(s.stats.max,s.digits):'—'}</span>{s.stats && s.stats.count!==items.length?<span>{s.stats.count}/{items.length} available</span>:null}</div>)}
      </div>
      <p className="pieceIllustrationNote">Top-view illustration uses a shared measurement scale for P1/P2/P3. Appearance is illustrative, not a camera image or physical belt position.</p>
    </>}
    <Modal open={selected!==null} title={point+' · Piece measurements'} subtitle="Values from the selected snapshot; the drawing is illustrative." onClose={()=>setSelected(null)} actions={<Button tone="primary" onClick={()=>setSelected(null)}>Close</Button>}>
      {selected?<dl className="industrialPieceDetails">
        {[
          ['Piece UID',selected.pieceUid??'—'],['Timestamp',fmtLocal(selected.tsUtc)],
          ['Row',selected.rowIndex??'—'],['Reported position',selected.posInRow??'—'],
          ['Width',measurementText(selected.widthMm)+' mm'],['Length',measurementText(selected.lengthMm)+' mm'],['Height',measurementText(selected.heightMm)+' mm'],
          ['Volume',volumeText(selected.volumeMm3)+' L'],['Estimated weight',measurementText(selected.estimatedWeightG)+' g'],
          ['Weight confidence',selected.weightConfidence??'—'],['Dough temperature',selected.doughTemperatureC==null?'—':measurementText(selected.doughTemperatureC)+' °C'],
          ...(selected.pieceSeqIndex!=null?[['Sequence',selected.pieceSeqIndex]]:[]),...(selected.cohortId!=null?[['Cohort ID',selected.cohortId]]:[])
        ].map(([label,value])=><div key={String(label)}><dt>{label}</dt><dd>{value}</dd></div>)}
      </dl>:null}
    </Modal>
  </section>
}
