import test from 'node:test'
import assert from 'node:assert/strict'
import { industrialPieceLayout, finiteMeasurement, measurementText, snapshotStats } from './industrialPieceLayout.ts'

test('P1/P2 schematic preserves every reported measurement and position in input order', ()=>{
  const pieces=Array.from({length:14},(_,i)=>({pieceUid:'p'+i,posInRow:i+1,widthMm:80+i,lengthMm:160+i,heightMm:40}))
  const result=industrialPieceLayout(pieces,'row')
  assert.equal(result.entries.length,14)
  assert.equal(result.columns,14)
  assert.deepEqual(result.entries.map(e=>e.piece),pieces)
  assert.equal(result.entries[13].label,'L→R #14')
})
test('P3 uses all recent samples, never invents lanes or matches upstream identities', ()=>{
  const pieces=Array.from({length:25},(_,i)=>({pieceUid:'p3-'+i,widthMm:100,lengthMm:200,posInRow:4}))
  const result=industrialPieceLayout(pieces,'flow')
  assert.equal(result.entries.length,25)
  assert.equal(result.rows,4)
  assert.equal(result.entries[24].label,'Sample 25')
  assert.deepEqual(result.entries.map(e=>e.piece),pieces)
})
test('common scale preserves width/length proportions and relative size', ()=>{
  const [a,b]=industrialPieceLayout([{widthMm:50,lengthMm:100},{widthMm:100,lengthMm:200}],'row').entries
  assert.equal(a.width/a.length,0.5)
  assert.equal(b.width/a.width,2)
  assert.equal(b.length/a.length,2)
})
test('unknown or invalid dimensions are not fabricated; missing values are not zero', ()=>{
  assert.equal(finiteMeasurement(null),null)
  assert.equal(finiteMeasurement(''),null)
  assert.equal(measurementText(undefined),'—')
  assert.equal(measurementText(0),'0.0')
  const result=industrialPieceLayout([{widthMm:null,lengthMm:100},{widthMm:-1,lengthMm:20}],'row')
  assert.ok(result.entries.every(e=>e.width===null&&e.length===null))
})
test('snapshot stats exclude missing data, use original measurements and correct units', ()=>{
  const pieces=[{volumeMm3:1000000},{volumeMm3:null},{volumeMm3:3000000}]
  assert.deepEqual(snapshotStats(pieces,'volumeMm3',1000000),{min:1,mean:2,max:3,count:2})
  assert.equal(snapshotStats(pieces,'heightMm'),null)
})
