import React from 'react'
import { Button, Pill, UiChip } from '../components/ui'
import type {
  Ingredient,
  Product,
  ProductEditState,
  ProcessLimits,
  ProductsBusyState,
  ProductSection,
  Readiness,
  RecipeLineEdit,
  Segment,
  Tolerance,
} from './products.types'

export function ProductField({
  id,
  label,
  value,
  onChange,
  type = 'text',
  minWidth = 170,
}: {
  id?: string
  label: string
  value: string | number
  onChange: (value: string) => void
  type?: string
  minWidth?: number
}){
  const inputId = id ?? label.toLowerCase().replace(/[^a-z0-9]+/g, '-')
  return (
    <div className="productsField" style={{ minWidth }}>
      <label className="productsFieldLabel" htmlFor={inputId}>{label}</label>
      <input id={inputId} type={type} value={value} onChange={e => onChange(e.target.value)} className="productsInput" />
    </div>
  )
}

export function ProductsHeader({
  products,
  selected,
  current,
  section,
  onSelect,
  onSectionChange,
  onCreate,
  busyState,
}: {
  products: Product[]
  selected: string
  current: Product | null
  section: ProductSection
  onSelect: (value: string) => void
  onSectionChange: (value: ProductSection) => void
  onCreate: () => void
  busyState: ProductsBusyState | null
}){
  const sections: { key: ProductSection, label: string }[] = [
    { key: 'overview', label: 'Overview' },
    { key: 'quality', label: 'Quality gates' },
    { key: 'process', label: 'Process limits' },
    { key: 'recipe', label: 'Recipe' },
    { key: 'segments', label: 'Segments' },
  ]

  return (
    <div className="card">
      <div className="productsToolbar">
        <div>
          <div className="productsEyebrow">Products</div>
          <div className="productsTitleRow">
            <div>
              <div className="productsPageTitle">Master Data</div>
              <div className="productsPageSubtitle">Admin-ready product setup with publish gating and recipe versioning.</div>
            </div>
            {current && <Pill tone={current.publishedAtUtc ? 'good' : 'warn'}>{current.publishedAtUtc ? 'Published' : 'Draft'}</Pill>}
          </div>
        </div>

        <div className="productsToolbarGroup productsToolbarGroupEnd">
          <Button tone="primary" onClick={onCreate} busy={busyState === 'create'} busyText="Creating…">+ Create product</Button>
          <div className="productsSelectWrap">
            <label className="productsFieldLabel" htmlFor="products-select">Selected product</label>
            <select id="products-select" value={selected} onChange={e => onSelect(e.target.value)} className="productsInput">
              {products.map(product => (
                <option key={product.id} value={product.id}>{product.code} — {product.name}</option>
              ))}
            </select>
          </div>
        </div>
      </div>

      <div className="productsSectionNav" aria-label="Product section tabs">
        {sections.map(item => (
          <UiChip key={item.key} selected={section === item.key} onClick={() => onSectionChange(item.key)}>{item.label}</UiChip>
        ))}
      </div>
    </div>
  )
}

export function OverviewSection({
  current,
  readiness,
  edit,
  setEdit,
  onPublish,
  onSaveBasics,
  busyState,
}: {
  current: Product
  readiness: Readiness | null
  edit: ProductEditState
  setEdit: React.Dispatch<React.SetStateAction<ProductEditState>>
  onPublish: () => void
  onSaveBasics: () => void
  busyState: ProductsBusyState | null
}){
  return (
    <>
      <div className="productsSplitGrid">
        <ReadinessCard current={current} readiness={readiness} onPublish={onPublish} busyState={busyState} />
        <BasicsCard current={current} edit={edit} setEdit={setEdit} onSaveBasics={onSaveBasics} busyState={busyState} />
      </div>

      <div className="card productsStatusCard">
        <div className="cardHeader"><h2>Product snapshot</h2><span className="badge">Shareable URL state</span></div>
        <div className="productsStatGrid">
          <SnapshotStat label="Code" value={current.code} />
          <SnapshotStat label="Name" value={current.name} />
          <SnapshotStat label="Proofing" value={`${current.proofingMinMinutes ?? '—'}–${current.proofingMaxMinutes ?? '—'} min`} />
          <SnapshotStat label="Nominal P3 weight" value={current.nominalUnitWeightG_P3 != null ? `${current.nominalUnitWeightG_P3} g` : '—'} />
        </div>
      </div>
    </>
  )
}

function ReadinessCard({
  current,
  readiness,
  onPublish,
  busyState,
}: {
  current: Product
  readiness: Readiness | null
  onPublish: () => void
  busyState: ProductsBusyState | null
}){
  return (
    <div className="card">
      <div className="cardHeader"><h2>Readiness gate</h2><span className="badge">No run until published</span></div>
      <div className="productsReadinessRow">
        <div className="badge">Published: {current.publishedAtUtc ? 'YES' : 'NO'}</div>
        <Button tone="primary" disabled={!readiness?.canPublish} onClick={onPublish} busy={busyState === 'publish'} busyText="Publishing…">Publish</Button>
      </div>
      <div className="productsListTitle">Missing</div>
      <ul className="productsChecklist">
        {(readiness?.missing ?? []).map(item => <li key={item}>{item}</li>)}
        {(readiness?.missing?.length ?? 0) === 0 && <li>Nothing — product is ready.</li>}
      </ul>
    </div>
  )
}

function BasicsCard({
  current,
  edit,
  setEdit,
  onSaveBasics,
  busyState,
}: {
  current: Product
  edit: ProductEditState
  setEdit: React.Dispatch<React.SetStateAction<ProductEditState>>
  onSaveBasics: () => void
  busyState: ProductsBusyState | null
}){
  return (
    <div className="card">
      <div className="cardHeader"><h2>Basics</h2><span className="badge">Production defaults</span></div>
      <div className="row">
        <ProductField label="Name" value={edit.name ?? current.name} onChange={value => setEdit(state => ({ ...state, name: value }))} />
        <ProductField label="Proofing min (min)" type="number" value={edit.proofingMinMinutes ?? String(current.proofingMinMinutes ?? 40)} onChange={value => setEdit(state => ({ ...state, proofingMinMinutes: value }))} />
        <ProductField label="Proofing max (min)" type="number" value={edit.proofingMaxMinutes ?? String(current.proofingMaxMinutes ?? 70)} onChange={value => setEdit(state => ({ ...state, proofingMaxMinutes: value }))} />
      </div>
      <div className="row">
        <ProductField label="Nominal unit weight P3 (g)" type="number" value={edit.nominalUnitWeightG_P3 ?? String(current.nominalUnitWeightG_P3 ?? 500)} onChange={value => setEdit(state => ({ ...state, nominalUnitWeightG_P3: value }))} />
        <ProductField label="Cost / unit (€)" type="number" value={edit.costPerUnit ?? '1.2'} onChange={value => setEdit(state => ({ ...state, costPerUnit: value }))} />
        <ProductField label="Ideal cycle (sec)" type="number" value={edit.idealCycleTimeSec ?? '2'} onChange={value => setEdit(state => ({ ...state, idealCycleTimeSec: value }))} />
      </div>
      <div className="actions" style={{ marginTop: 10 }}>
        <Button tone="primary" onClick={onSaveBasics} busy={busyState === 'basics'} busyText="Saving basics…">Save basics</Button>
      </div>
    </div>
  )
}

function SnapshotStat({ label, value }:{ label: string, value: string }){
  return (
    <div className="mini">
      <div className="miniLabel">{label}</div>
      <div className="miniValue">{value}</div>
    </div>
  )
}

export function QualitySection({
  dens,
  setDens,
  tols,
  onUpdateTolerance,
  onSaveDens,
  onSaveTols,
  busyState,
}: {
  dens: { densityP1: number, densityP2: number, densityP3: number }
  setDens: React.Dispatch<React.SetStateAction<{ densityP1: number, densityP2: number, densityP3: number }>>
  tols: Tolerance[]
  onUpdateTolerance: (index: number, key: keyof Tolerance, value: string) => void
  onSaveDens: () => void
  onSaveTols: () => void
  busyState: ProductsBusyState | null
}){
  return (
    <div className="grid">
      <div className="card">
        <div className="cardHeader"><h2>Densities (g/cm³)</h2><span className="badge">Used for estimated weight</span></div>
        <div className="row">
          <ProductField label="P1" type="number" value={dens.densityP1} onChange={value => setDens(state => ({ ...state, densityP1: Number(value) }))} />
          <ProductField label="P2" type="number" value={dens.densityP2} onChange={value => setDens(state => ({ ...state, densityP2: Number(value) }))} />
          <ProductField label="P3" type="number" value={dens.densityP3} onChange={value => setDens(state => ({ ...state, densityP3: Number(value) }))} />
        </div>
        <div className="actions" style={{ marginTop: 10 }}>
          <Button tone="primary" onClick={onSaveDens} busy={busyState === 'dens'} busyText="Saving densities…">Save densities</Button>
        </div>
      </div>

      <div className="card">
        <div className="cardHeader"><h2>Tolerances (P1/P2/P3) incl. weight</h2><span className="badge">Gate for production</span></div>
        {tols.map((item, idx) => (
          <div key={item.point} className="productsToleranceCard">
            <div className="productsToleranceHead">
              <div className="productsToleranceTitle">{item.point}</div>
              <span className="badge">mm / mm³ / g</span>
            </div>
            <div className="row" style={{ marginTop: 8 }}>
              <ProductField label="W min" type="number" value={item.widthMinMm ?? ''} onChange={value => onUpdateTolerance(idx, 'widthMinMm', value)} />
              <ProductField label="W max" type="number" value={item.widthMaxMm ?? ''} onChange={value => onUpdateTolerance(idx, 'widthMaxMm', value)} />
              <ProductField label="L min" type="number" value={item.lengthMinMm ?? ''} onChange={value => onUpdateTolerance(idx, 'lengthMinMm', value)} />
              <ProductField label="L max" type="number" value={item.lengthMaxMm ?? ''} onChange={value => onUpdateTolerance(idx, 'lengthMaxMm', value)} />
              <ProductField label="H min" type="number" value={item.heightMinMm ?? ''} onChange={value => onUpdateTolerance(idx, 'heightMinMm', value)} />
              <ProductField label="H max" type="number" value={item.heightMaxMm ?? ''} onChange={value => onUpdateTolerance(idx, 'heightMaxMm', value)} />
            </div>
            <div className="row" style={{ marginTop: 8 }}>
              <ProductField label="Vol min" type="number" value={item.volumeMinMm3 ?? ''} onChange={value => onUpdateTolerance(idx, 'volumeMinMm3', value)} />
              <ProductField label="Vol max" type="number" value={item.volumeMaxMm3 ?? ''} onChange={value => onUpdateTolerance(idx, 'volumeMaxMm3', value)} />
              <ProductField label="Weight min" type="number" value={item.weightMinG ?? ''} onChange={value => onUpdateTolerance(idx, 'weightMinG', value)} />
              <ProductField label="Weight max" type="number" value={item.weightMaxG ?? ''} onChange={value => onUpdateTolerance(idx, 'weightMaxG', value)} />
            </div>
          </div>
        ))}
        <div className="actions">
          <Button tone="primary" onClick={onSaveTols} busy={busyState === 'tols'} busyText="Saving tolerances…">Save tolerances</Button>
        </div>
      </div>
    </div>
  )
}


type LimitKey = keyof ProcessLimits

type LimitRow = {
  icon: string
  title: string
  subtitle: string
  targetKey: LimitKey
  minKey: LimitKey
  maxKey: LimitKey
  targetLabel: string
  minLabel: string
  maxLabel: string
}

const processLimitRows: LimitRow[] = [
  { icon: '🌡️', title: 'Proofer temperature', subtitle: 'Fermentation chamber', targetKey: 'prooferTemperatureTargetC', minKey: 'prooferTemperatureMinC', maxKey: 'prooferTemperatureMaxC', targetLabel: 'Set °C', minLabel: 'Min °C', maxLabel: 'Max °C' },
  { icon: '⏱️', title: 'Proofer time', subtitle: 'Residence time', targetKey: 'prooferTimeTargetMinutes', minKey: 'prooferTimeMinMinutes', maxKey: 'prooferTimeMaxMinutes', targetLabel: 'Set min', minLabel: 'Min min', maxLabel: 'Max min' },
  { icon: '↔️', title: 'Line speed', subtitle: 'Transport belt', targetKey: 'lineSpeedTargetMps', minKey: 'lineSpeedMinMps', maxKey: 'lineSpeedMaxMps', targetLabel: 'Set m/s', minLabel: 'Min m/s', maxLabel: 'Max m/s' },
  { icon: '📦', title: 'Products/hour', subtitle: 'Throughput window', targetKey: 'productsPerHourTarget', minKey: 'productsPerHourMin', maxKey: 'productsPerHourMax', targetLabel: 'Set /h', minLabel: 'Min/h', maxLabel: 'Max/h' },
  { icon: '🔥', title: 'Oven zone 1', subtitle: 'First oven section', targetKey: 'ovenZone1TemperatureTargetC', minKey: 'ovenZone1TemperatureMinC', maxKey: 'ovenZone1TemperatureMaxC', targetLabel: 'Set °C', minLabel: 'Min °C', maxLabel: 'Max °C' },
  { icon: '🔥', title: 'Oven zone 2', subtitle: 'Second oven section', targetKey: 'ovenZone2TemperatureTargetC', minKey: 'ovenZone2TemperatureMinC', maxKey: 'ovenZone2TemperatureMaxC', targetLabel: 'Set °C', minLabel: 'Min °C', maxLabel: 'Max °C' },
  { icon: '🔥', title: 'Oven zone 3', subtitle: 'Third oven section', targetKey: 'ovenZone3TemperatureTargetC', minKey: 'ovenZone3TemperatureMinC', maxKey: 'ovenZone3TemperatureMaxC', targetLabel: 'Set °C', minLabel: 'Min °C', maxLabel: 'Max °C' },
  { icon: '🔥', title: 'Oven zone 4', subtitle: 'Fourth oven section', targetKey: 'ovenZone4TemperatureTargetC', minKey: 'ovenZone4TemperatureMinC', maxKey: 'ovenZone4TemperatureMaxC', targetLabel: 'Set °C', minLabel: 'Min °C', maxLabel: 'Max °C' },
  { icon: '❄️', title: 'Cooler temperature', subtitle: 'Cooling tunnel', targetKey: 'coolerTemperatureTargetC', minKey: 'coolerTemperatureMinC', maxKey: 'coolerTemperatureMaxC', targetLabel: 'Set °C', minLabel: 'Min °C', maxLabel: 'Max °C' },
  { icon: '🧊', title: 'Freezer temperature', subtitle: 'Freezer tunnel', targetKey: 'freezerTemperatureTargetC', minKey: 'freezerTemperatureMinC', maxKey: 'freezerTemperatureMaxC', targetLabel: 'Set °C', minLabel: 'Min °C', maxLabel: 'Max °C' },
  { icon: '🤖', title: 'Products in box', subtitle: 'Automatic packaging target and allowed range', targetKey: 'packProductsPerBoxTarget', minKey: 'packProductsPerBoxMin', maxKey: 'packProductsPerBoxMax', targetLabel: 'Set pcs', minLabel: 'Min pcs', maxLabel: 'Max pcs' },
  { icon: '⚖️', title: 'Box weight', subtitle: 'Scale target and allowed range', targetKey: 'packAverageWeightTargetG', minKey: 'packAverageWeightMinG', maxKey: 'packAverageWeightMaxG', targetLabel: 'Set g', minLabel: 'Min g', maxLabel: 'Max g' },
]

export function ProcessLimitsSection({
  limits,
  onUpdateLimit,
  onSaveLimits,
  busyState,
}: {
  limits: ProcessLimits
  onUpdateLimit: (key: keyof ProcessLimits, value: string) => void
  onSaveLimits: () => void
  busyState: ProductsBusyState | null
}){
  return (
    <div className="card productsProcessLimitsCard">
      <div className="cardHeader">
        <div>
          <h2>Process & packaging setpoints</h2>
          <div className="hint">Manual process values are stored here per product. Simulator and alerts use these setpoints plus min/max limits.</div>
        </div>
        <span className="badge">Per product</span>
      </div>
      <div className="productsProcessLimitRow" style={{ marginBottom: 12 }}>
        <div className="productsProcessLimitIcon" aria-hidden="true">🖼️</div>
        <div className="productsProcessLimitCopy">
          <div className="productsProcessLimitTitle">VIS image TTL override</div>
          <div className="productsProcessLimitSub">Optional seconds per product; blank uses global Redis image TTL.</div>
        </div>
        <ProductField minWidth={140} label="TTL seconds" type="number" value={limits.visTtlOverrideSeconds ?? ''} onChange={value => onUpdateLimit('visTtlOverrideSeconds', value)} />
      </div>
      <div className="productsProcessLimitGrid">
        {processLimitRows.map(row => (
          <div key={row.title} className="productsProcessLimitRow">
            <div className="productsProcessLimitIcon" aria-hidden="true">{row.icon}</div>
            <div className="productsProcessLimitCopy">
              <div className="productsProcessLimitTitle">{row.title}</div>
              <div className="productsProcessLimitSub">{row.subtitle}</div>
            </div>
            <ProductField minWidth={105} label={row.targetLabel} type="number" value={limits[row.targetKey] ?? ''} onChange={value => onUpdateLimit(row.targetKey, value)} />
            <ProductField minWidth={105} label={row.minLabel} type="number" value={limits[row.minKey] ?? ''} onChange={value => onUpdateLimit(row.minKey, value)} />
            <ProductField minWidth={105} label={row.maxLabel} type="number" value={limits[row.maxKey] ?? ''} onChange={value => onUpdateLimit(row.maxKey, value)} />
          </div>
        ))}
      </div>
      <div className="actions" style={{ marginTop: 12 }}>
        <Button tone="primary" onClick={onSaveLimits} busy={busyState === 'process-limits'} busyText="Saving process setpoints…">Save process setpoints</Button>
      </div>
    </div>
  )
}

export function RecipeSection({
  recipeVersion,
  ingredients,
  recipeLines,
  totalBatchKg,
  productsPerBatch,
  setProductsPerBatch,
  canSaveRecipe,
  busyState,
  deleteIngredientId,
  setDeleteIngredientId,
  onReload,
  onSaveRecipe,
  onAddRecipeLine,
  onRemoveRecipeLine,
  onSetItemNumber,
  onRequestCreateIngredient,
  onUpdateRecipeLine,
  onConfirmDelete,
}: {
  recipeVersion: number | null
  ingredients: Ingredient[]
  recipeLines: RecipeLineEdit[]
  totalBatchKg: number
  productsPerBatch: string
  setProductsPerBatch: (value: string) => void
  canSaveRecipe: boolean
  busyState: ProductsBusyState | null
  deleteIngredientId: string
  setDeleteIngredientId: (value: string) => void
  onReload: () => void
  onSaveRecipe: () => void
  onAddRecipeLine: () => void
  onRemoveRecipeLine: (index: number) => void
  onSetItemNumber: (index: number, input: string) => void
  onRequestCreateIngredient: (index: number) => void
  onUpdateRecipeLine: (index: number, key: keyof RecipeLineEdit, value: string) => void
  onConfirmDelete: () => void
}){
  const busy = busyState !== null

  return (
    <div className="card">
      <div className="cardHeader"><h2>Recipe (Ingredients per batch)</h2><span className="badge">kg • audit-ready versioning</span></div>
      <div className="reportsSectionIntro">
        <div>
          <Pill tone="info">Version: {recipeVersion ?? '—'}</Pill>
          <div className="reportsSectionHint hint">Saving creates a new recipe version for audit traceability. Products per batch is used by OEE when a full dough batch is discarded before the line.</div>
        </div>
        <div className="reportsSectionActions">
          <Button tone="ghost" disabled={busy} onClick={onReload}>Reload</Button>
          <Button tone="primary" disabled={!canSaveRecipe} onClick={onSaveRecipe} busy={busyState === 'recipe'} busyText="Saving recipe…">Save recipe</Button>
        </div>
      </div>

      <div className="grid2" style={{ marginTop: 12 }}>
        <label>Products per batch
          <input className="productsInput" inputMode="numeric" pattern="[0-9]*" value={productsPerBatch} onChange={e => setProductsPerBatch(e.target.value.replace(/[^0-9]/g, ""))} placeholder="e.g. 500" />
          <div className="hint">Virtual product count lost when a whole dough batch is discarded.</div>
        </label>
        <div className="mini">
          <div className="miniLabel">Batch recipe total</div>
          <div className="miniValue">{totalBatchKg.toFixed(3)} kg</div>
          <div className="miniSub">OEE mix-scrap units use Products per batch, not kg/estimated density.</div>
        </div>
      </div>

      <datalist id="ingredientOptions">
        {ingredients.map(item => (
          <option key={item.id} value={String(item.itemNumber)} label={item.name} />
        ))}
      </datalist>

      <div className="tableWrap">
        <table className="table">
          <thead>
            <tr><th style={{ width: 160 }}>Item #</th><th>Ingredient name</th><th style={{ width: 180 }}>Weight (kg)</th><th style={{ width: 90 }}></th></tr>
          </thead>
          <tbody>
            {recipeLines.map((line, idx) => (
              <tr key={line.rowId}>
                <td>
                  <label className="srOnly" htmlFor={`recipe-item-${line.rowId}`}>Ingredient item number</label>
                  <input
                    id={`recipe-item-${line.rowId}`}
                    list="ingredientOptions"
                    value={line.itemNumber}
                    placeholder="Item #"
                    inputMode="numeric"
                    pattern="[0-9]*"
                    onChange={e => onSetItemNumber(idx, e.target.value)}
                    onBlur={e => onSetItemNumber(idx, e.target.value)}
                    onKeyDown={e => {
                      if(e.key === 'Enter'){
                        e.preventDefault()
                        onRequestCreateIngredient(idx)
                      }
                    }}
                    className="productsInput"
                  />
                </td>
                <td>
                  <label className="srOnly" htmlFor={`recipe-name-${line.rowId}`}>Ingredient name</label>
                  <input
                    id={`recipe-name-${line.rowId}`}
                    value={line.ingredientName}
                    placeholder="Ingredient name"
                    onChange={e => onUpdateRecipeLine(idx, 'ingredientName', e.target.value)}
                    className="productsInput"
                    disabled={!!line.ingredientId}
                  />
                </td>
                <td>
                  <label className="srOnly" htmlFor={`recipe-qty-${line.rowId}`}>Ingredient quantity in kilograms</label>
                  <input id={`recipe-qty-${line.rowId}`} type="number" step="0.001" value={line.quantityKg} onChange={e => onUpdateRecipeLine(idx, 'quantityKg', e.target.value)} className="productsInput" />
                </td>
                <td>
                  <Button tone="ghost" onClick={() => onRemoveRecipeLine(idx)} disabled={busy}>Remove</Button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div className="productsRecipeFooter">
        <Button tone="ghost" disabled={busy} onClick={onAddRecipeLine}>+ Add ingredient</Button>
        <Pill tone="good">Total: {totalBatchKg.toFixed(3)} kg / batch</Pill>
      </div>

      <div className="productsDeleteRow">
        <div className="productsDeleteField">
          <label className="productsFieldLabel" htmlFor="delete-ingredient-select">Delete ingredient (global)</label>
          <select id="delete-ingredient-select" value={deleteIngredientId} onChange={e => setDeleteIngredientId(e.target.value)} className="productsInput">
            <option value="">Select…</option>
            {ingredients.map(item => (
              <option key={item.id} value={item.id}>{item.itemNumber} — {item.name}</option>
            ))}
          </select>
        </div>
        <Button tone="danger" disabled={!deleteIngredientId || busyState === 'ingredient-create'} onClick={onConfirmDelete} busy={busyState === 'ingredient-delete'} busyText="Deleting…">Delete</Button>
      </div>
    </div>
  )
}

export function SegmentsSection({
  segs,
  onUpdateSegment,
  onSaveSegments,
  busyState,
}: {
  segs: Segment[]
  onUpdateSegment: (index: number, key: keyof Segment, value: string) => void
  onSaveSegments: () => void
  busyState: ProductsBusyState | null
}){
  return (
    <div className="card">
      <div className="cardHeader"><h2>Segments 1..4 (length & target speed)</h2><span className="badge">Used for OEE per segment</span></div>
      <div className="tableWrap">
        <table className="table">
          <thead>
            <tr><th>Segment</th><th>Length (m)</th><th>Target speed (m/s)</th></tr>
          </thead>
          <tbody>
            {segs.map((segment, idx) => (
              <tr key={segment.segmentId}>
                <td>{segment.segmentId}</td>
                <td>
                  <label className="srOnly" htmlFor={`segment-length-${segment.segmentId}`}>Segment {segment.segmentId} length in meters</label>
                  <input id={`segment-length-${segment.segmentId}`} value={segment.lengthM} onChange={e => onUpdateSegment(idx, 'lengthM', e.target.value)} className="productsInput" />
                </td>
                <td>
                  <label className="srOnly" htmlFor={`segment-speed-${segment.segmentId}`}>Segment {segment.segmentId} target speed in meters per second</label>
                  <input id={`segment-speed-${segment.segmentId}`} value={segment.targetSpeedMps} onChange={e => onUpdateSegment(idx, 'targetSpeedMps', e.target.value)} className="productsInput" />
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="actions">
        <Button tone="primary" onClick={onSaveSegments} busy={busyState === 'segs'} busyText="Saving segments…">Save segments</Button>
      </div>
    </div>
  )
}
