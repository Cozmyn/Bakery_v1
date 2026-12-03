import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
const sections=readFileSync(new URL('./liveSections.tsx',import.meta.url),'utf8')
const view=readFileSync(new URL('./industrialPieceView.tsx',import.meta.url),'utf8')
const art=readFileSync(new URL('./industrialBreadArtwork.tsx',import.meta.url),'utf8')
const live=readFileSync(new URL('./live.tsx',import.meta.url),'utf8')
test('one integrated card per measurement replaces old duplicate tiles and belt',()=>{
  assert.match(sections,/<IndustrialPieceView point=\{title\} items=\{items\}/)
  assert.doesNotMatch(sections,/<PieceTiles|function PieceTiles/)
  assert.doesNotMatch(view,/industrialBeltWindow|industrialBeltSvg/)
  assert.match(view,/items\.map\(\(piece,index\)/)
  assert.match(view,/function PieceFlowTable/)
  assert.match(view,/items\.slice\(0,half\),items\.slice\(half\)/) // partition only; both halves rendered
  assert.match(view,/groups\.map/)
  assert.match(view,/group\.map/)
  for(const field of ['volumeMm3','heightMm','widthMm','lengthMm','estimatedWeightG','weightConfidence','doughTemperatureC','rowIndex','posInRow']) assert.ok(view.includes(field),field)
  for(const section of ['LiveHero','LiveKpiRail','AcquisitionSourceStrip','LiveAttentionZone','ProcessPackagingPanel','LiveBatchPanel','LiveTrendChart','VisionPanel']) assert.ok(live.includes('<'+section),section)
})
test('all three point panels are rendered, including honest empty and stale states',()=>{
  for(const point of ['P1','P2','P3']) assert.match(live,new RegExp('title="'+point+'"[^\\n]*items=\\{pointItems\\.'+point+'\\}'))
  assert.match(view,/Awaiting measurements/)
  assert.match(view,/Last available samples/)
  assert.match(view,/not physical lanes/)
  assert.match(view,/not a camera image/)
  assert.doesNotMatch(view+art,/\bfetch\(|\bapi\(|WebSocket|setInterval|requestAnimationFrame|@bakery\/shared/)
})
test('missing downstream measurements use independent existing read-only REST fallback',()=>{
  assert.match(live,/pointNeedsRead\(pointSnapshotsRef\.current\[point\]/)
  assert.match(live,/api<PointResp>\(`\/live\/points\/\$\{point\}`/)
  assert.match(live,/Promise\.all\(names\.filter/)
})
