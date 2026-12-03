import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
const sections=readFileSync(new URL('./liveSections.tsx',import.meta.url),'utf8')
const view=readFileSync(new URL('./industrialPieceView.tsx',import.meta.url),'utf8')
const live=readFileSync(new URL('./live.tsx',import.meta.url),'utf8')
test('new visual supplements, rather than replaces, existing point tiles and all measurement fields',()=>{
  assert.match(sections,/<IndustrialPieceView point=\{title\} items=\{items\} mode=\{mode\} \/>/)
  assert.match(sections,/<PieceTiles items=\{items\} mode=\{mode\} \/>/)
  for(const field of ['volumeMm3','heightMm','widthMm','lengthMm','estimatedWeightG','weightConfidence','doughTemperatureC','rowIndex','posInRow']) assert.ok(sections.includes(field),field)
  assert.match(sections,/const display = items/)
  for(const section of ['LiveHero','LiveKpiRail','AcquisitionSourceStrip','LiveAttentionZone','ProcessPackagingPanel','LiveBatchPanel','LiveTrendChart','VisionPanel']) assert.ok(live.includes('<'+section),section)
})
test('visual uses existing inputs only and explicitly distinguishes schematics from hardware',()=>{
  assert.match(view,/Schematic · not camera footage/)
  assert.match(view,/slots are not physical lanes/)
  assert.doesNotMatch(view,/\bfetch\(|\bapi\(|WebSocket|setInterval|requestAnimationFrame|@bakery\/shared/)
})
