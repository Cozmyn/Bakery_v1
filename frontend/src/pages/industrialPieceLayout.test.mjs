import test from 'node:test'
import assert from 'node:assert/strict'
import { measurementScale, measuredFootprint, finiteMeasurement, measurementText, snapshotStats, pieceLabel, activePointPieces, pointNeedsRead, reconcilePoint } from './industrialPieceLayout.ts'
const ts='2026-12-03T20:00:00Z', now=Date.parse(ts)
const mk=(point,pieces,runId='r1')=>({point,pieces,runId,running:true})
test('actual measured aspect ratio, horizontal length, and common scale across all points',()=>{
  const p1={widthMm:68,lengthMm:154,heightMm:48},p2={widthMm:71.944,lengthMm:160.006,heightMm:57.84},p3={widthMm:70.65,lengthMm:157.13,heightMm:56.8}
  const scale=measurementScale([p1,p2,p3])
  const a=measuredFootprint(p1,scale),b=measuredFootprint(p2,scale),c=measuredFootprint(p3,scale)
  assert.ok(a.length>a.width && b.length>a.length && c.length<b.length)
  assert.ok(Math.abs(a.length/a.width-154/68)<1e-10)
  assert.ok(b.length<=128 && b.width<=56)
})
test('genuine baguette dimensions remain distinct and invalid dimensions are not invented',()=>{
  const baguette={widthMm:54,lengthMm:310},scale=measurementScale([baguette])
  assert.ok(measuredFootprint(baguette,scale).length/measuredFootprint(baguette,scale).width>5)
  assert.equal(measuredFootprint({widthMm:null,lengthMm:100},scale),null)
  assert.equal(measuredFootprint({widthMm:-1,lengthMm:100},scale),null)
  assert.equal(finiteMeasurement(null),null)
  assert.equal(finiteMeasurement(''),null)
  assert.equal(measurementText(undefined),'—')
  assert.equal(measurementText(0),'0.0')
})
test('all delivered measurements remain available, including P3 samples without inferred lanes',()=>{
  const items=Array.from({length:30},(_,i)=>({pieceUid:'p'+i,posInRow:i+1}))
  assert.equal(activePointPieces(mk('P3',items),'r1').length,30)
  assert.equal(pieceLabel(items[29],'flow',29),'Sample 30')
  assert.equal(pieceLabel(items[13],'row',13),'L→R #14')
  assert.deepEqual(activePointPieces(mk('P3',items,'old'),'r1'),[])
  assert.deepEqual(activePointPieces(mk('P3',items),null),[])
})
test('connected stream still reads missing or stale downstream points, not fresh points',()=>{
  assert.equal(pointNeedsRead(null,'r1',true,now),true)
  const p=mk('P2',[{tsUtc:ts}])
  assert.equal(pointNeedsRead(p,'r1',true,now),false)
  assert.equal(pointNeedsRead(p,'r1',true,now+120001),true)
  assert.equal(pointNeedsRead(p,'r1',false,now),true)
  assert.equal(pointNeedsRead(p,'r2',true,now),true)
})
test('late or incomplete responses cannot erase a newer same-run measurement',()=>{
  const old=mk('P2',[{tsUtc:ts},{tsUtc:ts}])
  assert.equal(reconcilePoint(old,mk('P2',[])),old)
  assert.equal(reconcilePoint(old,mk('P2',[{tsUtc:'2026-12-03T19:59:59Z'}])),old)
  assert.equal(reconcilePoint(old,mk('P2',[{tsUtc:ts}])),old)
  const newer=mk('P2',[{tsUtc:'2026-12-03T20:00:01Z'}])
  assert.equal(reconcilePoint(old,newer),newer)
})
test('snapshot stats exclude missing data and convert units exactly',()=>{
  const pieces=[{volumeMm3:1000000},{volumeMm3:null},{volumeMm3:3000000}]
  assert.deepEqual(snapshotStats(pieces,'volumeMm3',1000000),{min:1,mean:2,max:3,count:2})
  assert.equal(snapshotStats(pieces,'heightMm'),null)
})
