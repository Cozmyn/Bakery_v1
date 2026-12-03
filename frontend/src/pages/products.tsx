import React, { useEffect, useMemo, useState } from 'react'
import { api } from '../components/api'
import { Button, Modal, StatusBanner } from '../components/ui'
import {
  OverviewSection,
  ProductField,
  ProductsHeader,
  QualitySection,
  ProcessLimitsSection,
  RecipeSection,
  SegmentsSection,
} from './productsSections'
import {
  buildProductsSearch,
  defaultDensities,
  defaultProcessLimits,
  defaultSegments,
  defaultTolerances,
  onlyDigits,
  parseKg,
  parseProductsState,
  uid,
  type Ingredient,
  type Product,
  type ProductEditState,
  type ProcessLimits,
  type ProductsBusyState,
  type Readiness,
  type RecipeLineEdit,
  type Segment,
  type Tolerance,
} from './products.types'

type Props = { token: string }

type NewIngredientPrompt = { lineIdx: number, code: string, name: string }

function toMessage(error: unknown){
  return error instanceof Error ? error.message : 'Unexpected error'
}

export default function ProductsPage({ token }: Props){
  const initialState = parseProductsState(window.location.search)

  const [products, setProducts] = useState<Product[]>([])
  const [selected, setSelected] = useState(initialState.productId ?? '')
  const [section, setSection] = useState(initialState.section)
  const [readiness, setReadiness] = useState<Readiness | null>(null)
  const [err, setErr] = useState<string | null>(null)
  const [busy, setBusy] = useState<ProductsBusyState | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [lastUpdatedAt, setLastUpdatedAt] = useState<string | null>(null)

  const [ingredients, setIngredients] = useState<Ingredient[]>([])
  const [recipeLines, setRecipeLines] = useState<RecipeLineEdit[]>([])
  const [recipeVersion, setRecipeVersion] = useState<number | null>(null)
  const [recipeProductsPerBatch, setRecipeProductsPerBatch] = useState('')
  const [newIngPrompt, setNewIngPrompt] = useState<NewIngredientPrompt | null>(null)
  const [deleteIngredientId, setDeleteIngredientId] = useState('')
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null)

  const [createModal, setCreateModal] = useState(false)
  const [newCode, setNewCode] = useState('BREAD-NEW')
  const [newName, setNewName] = useState('New Product')

  const [edit, setEdit] = useState<ProductEditState>({})
  const [dens, setDens] = useState(defaultDensities)
  const [tols, setTols] = useState<Tolerance[]>(defaultTolerances)
  const [segs, setSegs] = useState<Segment[]>(defaultSegments)
  const [processLimits, setProcessLimits] = useState<ProcessLimits>(defaultProcessLimits)

  const current = useMemo(() => products.find(product => product.id === selected) ?? null, [products, selected])

  function markSuccess(message: string){
    setNotice(message)
    setLastUpdatedAt(new Date().toISOString())
  }

  function clearFeedback(){
    setErr(null)
    setNotice(null)
  }

  useEffect(() => {
    const nextSearch = buildProductsSearch({ section, productId: selected || null })
    const currentSearch = window.location.search
    if(currentSearch !== nextSearch){
      window.history.replaceState({}, '', `${window.location.pathname}${nextSearch}`)
    }
  }, [section, selected])

  async function load(){
    setErr(null)
    try{
      const list = await api<Product[]>(`/products`, token)
      setProducts(list)
      setLastUpdatedAt(new Date().toISOString())
      if(list.length === 0){
        setSelected('')
        return
      }

      setSelected(previous => {
        const preferred = previous || initialState.productId || ''
        if(preferred && list.some(item => item.id === preferred)) return preferred
        return list[0].id
      })
    }catch(error){
      setErr(toMessage(error))
    }
  }

  async function loadIngredients(){
    try{
      const raw = await api<Record<string, unknown>[]>(`/ingredients`, token)
      const list: Ingredient[] = (raw ?? []).map(item => ({
        id: String(item.id ?? item.Id ?? ''),
        itemNumber: Number(item.itemNumber ?? item.ItemNumber ?? item.code ?? item.Code ?? 0),
        name: String(item.name ?? item.Name ?? ''),
        defaultUnit: (item.defaultUnit ?? item.DefaultUnit ?? null) as string | null,
      })).filter(item => item.id && Number.isFinite(item.itemNumber) && item.itemNumber > 0 && item.name)
      setIngredients(list)
    }catch{
      setIngredients([])
    }
  }

  function matchIngredientItemNumber(itemNumberText: string): Ingredient | null {
    const digits = onlyDigits(itemNumberText)
    if(!digits) return null
    const itemNumber = Number(digits)
    if(!Number.isFinite(itemNumber) || itemNumber <= 0) return null
    return ingredients.find(item => item.itemNumber === itemNumber) ?? null
  }

  function setLineItemNumberFromInput(lineIdx: number, input: string){
    const code = (input || '').trim()
    const match = matchIngredientItemNumber(code)
    setRecipeLines(state => {
      const copy = [...state]
      if(!copy[lineIdx]) return copy
      copy[lineIdx] = {
        ...copy[lineIdx],
        itemNumber: onlyDigits(code),
        ingredientId: match ? match.id : '',
        ingredientName: match ? match.name : (copy[lineIdx].ingredientId ? '' : copy[lineIdx].ingredientName),
      }
      return copy
    })
  }

  function requestCreateIngredient(lineIdx: number){
    const code = (recipeLines[lineIdx]?.itemNumber || '').trim()
    if(!code) return
    if(matchIngredientItemNumber(code)) return
    const name = (recipeLines[lineIdx]?.ingredientName || '').trim()
    setNewIngPrompt({ lineIdx, code, name })
  }

  async function loadRecipe(productId: string){
    try{
      const response = await api<Record<string, any>>(`/products/${productId}/recipe`, token)
      if(!response?.exists){
        setRecipeVersion(null)
        setRecipeLines([])
        setRecipeProductsPerBatch('')
        return
      }
      setRecipeVersion(response.recipe?.version ?? null)
      setRecipeProductsPerBatch(response.recipe?.productsPerBatch != null ? String(response.recipe.productsPerBatch) : '')
      const lines: RecipeLineEdit[] = (response.recipe?.ingredients ?? []).map((item: Record<string, any>) => {
        const ingredientId = item.ingredient?.ingredientId ?? item.ingredientId ?? ''
        const found = ingredientId ? ingredients.find(entry => entry.id === ingredientId) : null
        const code = item.ingredient?.itemNumber ?? item.ingredient?.ItemNumber ?? found?.itemNumber ?? ''
        const name = item.ingredient?.name ?? item.ingredient?.Name ?? found?.name ?? ''
        return {
          rowId: ingredientId || uid(),
          ingredientId,
          itemNumber: String(code ?? ''),
          ingredientName: String(name ?? ''),
          quantityKg: String(item.quantity ?? ''),
        }
      })
      setRecipeLines(lines)
    }catch{
      setRecipeVersion(null)
      setRecipeLines([])
    }
  }

  async function loadReadiness(productId: string){
    try{
      setReadiness(await api<Readiness>(`/products/${productId}/readiness`, token))
    }catch{
      setReadiness(null)
    }
  }


  async function loadProcessLimits(productId: string){
    try{
      const response = await api<{ exists: boolean, limits: ProcessLimits }>(`/products/${productId}/process-limits`, token)
      setProcessLimits(response.limits ?? defaultProcessLimits())
    }catch{
      setProcessLimits(defaultProcessLimits())
    }
  }

  useEffect(() => { load(); loadIngredients() }, [token])
  useEffect(() => {
    if(!selected) return
    setEdit({})
    loadReadiness(selected)
    loadProcessLimits(selected)
    loadRecipe(selected)
  }, [selected, ingredients])

  function openCreate(){
    setNewCode('BREAD-NEW')
    setNewName('New Product')
    setCreateModal(true)
  }

  async function confirmCreate(){
    const code = newCode.trim()
    const name = newName.trim()
    if(!code || !name) return
    setBusy('create')
    clearFeedback()
    try{
      const response = await api<{ id: string }>(`/products`, token, { method: 'POST', body: JSON.stringify({ code, name }) })
      setCreateModal(false)
      await load()
      if(response.id){
        setSelected(response.id)
        setSection('overview')
      }
      markSuccess('Product created successfully.')
    }catch(error){
      setErr(toMessage(error))
    }finally{
      setBusy(null)
    }
  }

  async function saveBasics(){
    if(!current) return
    setBusy('basics')
    clearFeedback()
    try{
      await api(`/products/${current.id}`, token, {
        method: 'PUT',
        body: JSON.stringify({
          name: edit.name ?? current.name,
          proofingMinMinutes: Number(edit.proofingMinMinutes ?? current.proofingMinMinutes ?? 40),
          proofingMaxMinutes: Number(edit.proofingMaxMinutes ?? current.proofingMaxMinutes ?? 70),
          nominalUnitWeightG_P3: Number(edit.nominalUnitWeightG_P3 ?? current.nominalUnitWeightG_P3 ?? 500),
          costPerUnit: Number(edit.costPerUnit ?? 1.2),
          idealCycleTimeSec: Number(edit.idealCycleTimeSec ?? 2),
        }),
      })
      await load()
      await loadReadiness(current.id)
      markSuccess('Product basics saved.')
    }catch(error){
      setErr(toMessage(error))
    }finally{
      setBusy(null)
    }
  }

  async function saveDens(){
    if(!current) return
    setBusy('dens')
    clearFeedback()
    try{
      await api(`/products/${current.id}/density-defaults`, token, {
        method: 'PUT',
        body: JSON.stringify(dens),
      })
      await loadReadiness(current.id)
      markSuccess('Density defaults saved.')
    }catch(error){
      setErr(toMessage(error))
    }finally{
      setBusy(null)
    }
  }

  async function saveTols(){
    if(!current) return
    setBusy('tols')
    clearFeedback()
    try{
      await api(`/products/${current.id}/tolerances`, token, { method: 'PUT', body: JSON.stringify(tols) })
      await loadReadiness(current.id)
      markSuccess('Tolerance thresholds saved.')
    }catch(error){
      setErr(toMessage(error))
    }finally{
      setBusy(null)
    }
  }

  async function saveSegs(){
    if(!current) return
    setBusy('segs')
    clearFeedback()
    try{
      await api(`/products/${current.id}/segments`, token, { method: 'PUT', body: JSON.stringify(segs) })
      await loadReadiness(current.id)
      markSuccess('Segment targets saved.')
    }catch(error){
      setErr(toMessage(error))
    }finally{
      setBusy(null)
    }
  }


  async function saveProcessLimits(){
    if(!current) return
    setBusy('process-limits')
    clearFeedback()
    try{
      await api(`/products/${current.id}/process-limits`, token, { method: 'PUT', body: JSON.stringify(processLimits) })
      await loadReadiness(current.id)
      markSuccess('Process and packaging limits saved.')
    }catch(error){
      setErr(toMessage(error))
    }finally{
      setBusy(null)
    }
  }

  async function publish(){
    if(!current) return
    setBusy('publish')
    clearFeedback()
    try{
      await api(`/products/${current.id}/publish`, token, { method: 'POST' })
      await load()
      await loadReadiness(current.id)
      markSuccess('Product published and ready for production.')
    }catch(error){
      setErr(toMessage(error))
    }finally{
      setBusy(null)
    }
  }

  async function saveRecipe(){
    if(!current) return
    setBusy('recipe')
    clearFeedback()
    try{
      const payload = {
        version: null,
        productsPerBatch: Number(recipeProductsPerBatch || 0),
        ingredients: recipeLines
          .filter(line => line.ingredientId && parseKg(line.quantityKg) > 0)
          .map(line => ({ ingredientId: line.ingredientId, quantity: parseKg(line.quantityKg), unit: 'kg' })),
      }
      await api(`/products/${current.id}/recipe`, token, { method: 'PUT', body: JSON.stringify(payload) })
      await loadReadiness(current.id)
      await loadRecipe(current.id)
      markSuccess('Recipe version saved.')
    }catch(error){
      setErr(toMessage(error))
    }finally{
      setBusy(null)
    }
  }

  async function confirmCreateIngredient(){
    if(!newIngPrompt) return
    const { lineIdx } = newIngPrompt
    const code = newIngPrompt.code.trim()
    const name = newIngPrompt.name.trim()
    if(!code || !name) return
    const itemNumber = Number(onlyDigits(code))
    if(!Number.isFinite(itemNumber) || itemNumber <= 0) return
    setBusy('ingredient-create')
    clearFeedback()
    try{
      const response = await api<{ id?: string, Id?: string }>(`/ingredients`, token, { method: 'POST', body: JSON.stringify({ itemNumber, name, defaultUnit: 'kg' }) })
      await loadIngredients()
      const newId = response.id ?? response.Id ?? ''
      setRecipeLines(state => {
        const copy = [...state]
        if(copy[lineIdx]){
          copy[lineIdx] = { ...copy[lineIdx], ingredientId: newId, itemNumber: code, ingredientName: name }
        }
        return copy
      })
      setNewIngPrompt(null)
      markSuccess('Ingredient registered in master data.')
    }catch(error){
      setErr(toMessage(error))
    }finally{
      setBusy(null)
    }
  }

  async function deleteIngredient(id: string){
    setBusy('ingredient-delete')
    clearFeedback()
    try{
      await api(`/ingredients/${id}`, token, { method: 'DELETE' })
      await loadIngredients()
      setRecipeLines(state => state.map(line => line.ingredientId === id ? { ...line, ingredientId: '', itemNumber: '', ingredientName: '' } : line))
      if(deleteIngredientId === id) setDeleteIngredientId('')
      setConfirmDeleteId(null)
      markSuccess('Ingredient deleted from master data.')
    }catch(error){
      setErr(toMessage(error))
    }finally{
      setBusy(null)
    }
  }

  const totalBatchKg = useMemo(() => recipeLines.reduce((acc, line) => acc + parseKg(line.quantityKg), 0), [recipeLines])
  const canSaveRecipe = useMemo(() => Number(recipeProductsPerBatch) > 0 && recipeLines.some(line => line.ingredientId && parseKg(line.quantityKg) > 0) && busy === null, [recipeLines, recipeProductsPerBatch, busy])

  function updateTolerance(index: number, key: keyof Tolerance, value: string){
    setTols(state => {
      const copy = [...state]
      copy[index] = { ...copy[index], [key]: value === '' ? null : Number(value) }
      return copy
    })
  }

  function updateSegment(index: number, key: keyof Segment, value: string){
    setSegs(state => {
      const copy = [...state]
      copy[index] = { ...copy[index], [key]: Number(value) }
      return copy
    })
  }


  function updateProcessLimit(key: keyof ProcessLimits, value: string){
    setProcessLimits(state => ({ ...state, [key]: value === '' ? null : Number(value) }))
  }

  function addRecipeLine(){
    setRecipeLines(state => [...state, { rowId: uid(), ingredientId: '', itemNumber: '', ingredientName: '', quantityKg: '' }])
  }

  function removeRecipeLine(idx: number){
    setRecipeLines(state => state.filter((_, index) => index !== idx))
  }

  function updateRecipeLine(idx: number, key: keyof RecipeLineEdit, value: string){
    setRecipeLines(state => {
      const copy = [...state]
      copy[idx] = { ...copy[idx], [key]: value }
      return copy
    })
  }

  const sectionContent = current ? (
    section === 'overview' ? (
      <OverviewSection
        current={current}
        readiness={readiness}
        edit={edit}
        setEdit={setEdit}
        onPublish={publish}
        onSaveBasics={saveBasics}
        busyState={busy}
      />
    ) : section === 'quality' ? (
      <QualitySection
        dens={dens}
        setDens={setDens}
        tols={tols}
        onUpdateTolerance={updateTolerance}
        onSaveDens={saveDens}
        onSaveTols={saveTols}
        busyState={busy}
      />
    ) : section === 'process' ? (
      <ProcessLimitsSection
        limits={processLimits}
        onUpdateLimit={updateProcessLimit}
        onSaveLimits={saveProcessLimits}
        busyState={busy}
      />
    ) : section === 'recipe' ? (
      <RecipeSection
        recipeVersion={recipeVersion}
        productsPerBatch={recipeProductsPerBatch}
        setProductsPerBatch={setRecipeProductsPerBatch}
        ingredients={ingredients}
        recipeLines={recipeLines}
        totalBatchKg={totalBatchKg}
        canSaveRecipe={canSaveRecipe}
        busyState={busy}
        deleteIngredientId={deleteIngredientId}
        setDeleteIngredientId={setDeleteIngredientId}
        onReload={() => current && loadRecipe(current.id)}
        onSaveRecipe={saveRecipe}
        onAddRecipeLine={addRecipeLine}
        onRemoveRecipeLine={removeRecipeLine}
        onSetItemNumber={(index, input) => setLineItemNumberFromInput(index, input)}
        onRequestCreateIngredient={requestCreateIngredient}
        onUpdateRecipeLine={updateRecipeLine}
        onConfirmDelete={() => setConfirmDeleteId(deleteIngredientId)}
      />
    ) : (
      <SegmentsSection
        segs={segs}
        onUpdateSegment={updateSegment}
        onSaveSegments={saveSegs}
        busyState={busy}
      />
    )
  ) : (
    <div className="card">
      <div className="cardHeader"><h2>No products yet</h2><span className="badge">Create your first product</span></div>
      <p className="muted">Set up a product to define recipe, tolerances, and segment targets.</p>
      <div className="actions"><Button tone="primary" onClick={openCreate}>+ Create product</Button></div>
    </div>
  )

  return (
    <>
      <Modal
        open={!!newIngPrompt}
        onClose={() => setNewIngPrompt(null)}
        title="Register new ingredient?"
        subtitle="This will add the ingredient to master data for all products. Item # must be unique."
        actions={
          <>
            <Button tone="ghost" disabled={busy !== null} onClick={() => setNewIngPrompt(null)}>No</Button>
            <Button tone="primary" disabled={busy !== null || !(newIngPrompt?.code?.trim()) || !(newIngPrompt?.name?.trim())} onClick={confirmCreateIngredient} busy={busy === 'ingredient-create'} busyText="Registering…">Yes, register</Button>
          </>
        }
      >
        <div className="productsModalBody">
          <div><b>Item #:</b> {newIngPrompt?.code}</div>
          <ProductField
            id="new-ingredient-name"
            label="Ingredient name"
            value={newIngPrompt?.name ?? ''}
            onChange={value => setNewIngPrompt(state => state ? ({ ...state, name: value }) : state)}
          />
          <div className="hint">Default unit: kg</div>
          {err && <div className="errorInline">{err}</div>}
        </div>
      </Modal>

      <Modal
        open={!!confirmDeleteId}
        onClose={() => setConfirmDeleteId(null)}
        title="Delete ingredient?"
        subtitle="This deletes the ingredient from master data. It will fail if the ingredient is still used by any recipe."
        actions={
          <>
            <Button tone="ghost" disabled={busy !== null} onClick={() => setConfirmDeleteId(null)}>No</Button>
            <Button tone="danger" disabled={busy !== null} onClick={() => confirmDeleteId && deleteIngredient(confirmDeleteId)} busy={busy === 'ingredient-delete'} busyText="Deleting…">Yes, delete</Button>
          </>
        }
      >
        <div>
          {confirmDeleteId
            ? (() => {
                const ingredient = ingredients.find(item => item.id === confirmDeleteId)
                return ingredient ? <div><b>{ingredient.itemNumber} — {ingredient.name}</b></div> : <div>Selected ingredient</div>
              })()
            : null}
        </div>
      </Modal>

      <Modal
        open={createModal}
        onClose={() => setCreateModal(false)}
        title="Create product"
        subtitle="Fast setup: code + name now, details later."
        actions={
          <>
            <Button tone="ghost" onClick={() => setCreateModal(false)}>Cancel</Button>
            <Button tone="primary" disabled={busy !== null || !newCode.trim() || !newName.trim()} onClick={confirmCreate} busy={busy === 'create'} busyText="Creating…">Create</Button>
          </>
        }
      >
        <div className="productsModalBody">
          <ProductField id="new-product-code" label="Product code" value={newCode} onChange={setNewCode} />
          <ProductField id="new-product-name" label="Product name" value={newName} onChange={setNewName} />
          <div className="hint">Tip: complete the rest of the master data after creation.</div>
        </div>
      </Modal>

      <div className="grid">
        <ProductsHeader
          products={products}
          selected={selected}
          current={current}
          section={section}
          onSelect={setSelected}
          onSectionChange={setSection}
          onCreate={openCreate}
          busyState={busy}
        />

        <div className="pageStatusStack">
          {busy ? (
            <StatusBanner tone="info" title={busy === 'create' ? 'Creating product…' : busy === 'basics' ? 'Saving product basics…' : busy === 'dens' ? 'Saving density defaults…' : busy === 'tols' ? 'Saving tolerance thresholds…' : busy === 'recipe' ? 'Saving recipe version…' : busy === 'ingredient-create' ? 'Registering ingredient…' : busy === 'ingredient-delete' ? 'Deleting ingredient…' : busy === 'segs' ? 'Saving segment targets…' : busy === 'process-limits' ? 'Saving process limits…' : 'Publishing product…'} message={lastUpdatedAt ? `Last synced ${new Date(lastUpdatedAt).toLocaleString()}.` : 'Applying changes without touching backend contracts.'} busy />
          ) : null}
          {!busy && notice ? (
            <StatusBanner tone="success" title={notice} message={lastUpdatedAt ? `Last synced ${new Date(lastUpdatedAt).toLocaleString()}.` : undefined} />
          ) : null}
          {err ? <StatusBanner tone="error" title="Product admin action failed" message={err} /> : null}
        </div>

        {sectionContent}
      </div>
    </>
  )
}
