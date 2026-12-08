import React, { useEffect, useRef, useState } from "react"
import { Button, Icon } from "../../../shared/components"
import { commitMenuImport, readMenuPhotos, researchMenuProducts } from "../api-repository"
import { isMenuBeverage, menuImportDescription, menuImportIngredients, menuImportResearchNeeds, menuNameKey, readImportPrice, researchMenuQueue } from "../menu-import"
import "./menu-import.css"

const imageTypes = "image/jpeg,image/png,image/webp"

export default function MenuImport({ business, categories, products, onClose, onImport }) {
  const [pages, setPages] = useState([])
  const [rows, setRows] = useState([])
  const [busy, setBusy] = useState("")
  const [error, setError] = useState("")
  const [editingDescription, setEditingDescription] = useState(null)
  const [researchSummary, setResearchSummary] = useState("")
  const [researchProgress, setResearchProgress] = useState(null)
  const operation = useRef(null)
  const heading = useRef(null)
  const reviewHeading = useRef(null)

  useEffect(() => {
    heading.current?.focus()
    return () => operation.current?.abort()
  }, [])
  useEffect(() => {
    if (rows.length && reviewHeading.current) reviewHeading.current.focus()
  }, [rows.length])

  const categoryNames = new Map(categories.map((category) => [category.id, category.name]))
  const keyOf = (category, name) => JSON.stringify([menuNameKey(category), menuNameKey(name)])
  const seen = new Set(products.map((product) => keyOf(categoryNames.get(product.category) || "", product.name)))
  const duplicates = new Set()
  for (const row of rows) {
    const key = keyOf(row.category, row.name)
    if (row.name.trim() && row.category.trim() && seen.has(key)) duplicates.add(row.id)
    if (row.selected) seen.add(key)
  }
  const selected = rows.filter((row) => row.selected)
  const needsResearch = selected.filter((row) => row.name.trim() && !row.researchDone
    && Object.values(menuImportResearchNeeds(row)).some(Boolean))
  const invalidPrices = selected.filter((row) => readImportPrice(row.price) === null).length
  const invalidNames = selected.some((row) => !row.name.trim() || !row.category.trim())
  const updateRow = (id, changes) => setRows((previous) => previous.map((row) => {
    if (row.id !== id) return row
    const updated = { ...row, ...changes }
    if (("name" in changes || "category" in changes) && !isMenuBeverage(row) && isMenuBeverage(updated)) {
      updated.ingredientUrl = undefined
      if (!row.descriptionEdited) {
        updated.description = row.description.split("\n").filter((line) => /^(Enerji:|Tahmini enerji )/.test(line)).join("\n")
      }
    }
    return updated
  }))

  async function run(message, action) {
    if (operation.current) return
    const controller = new AbortController()
    operation.current = controller
    setBusy(message)
    setError("")
    try {
      await action(controller.signal)
    } catch (err) {
      if (!controller.signal.aborted) setError(err.message || "İşlem tamamlanamadı.")
    } finally {
      operation.current = null
      if (!controller.signal.aborted) setBusy("")
    }
  }

  function choosePages(event) {
    const chosen = Array.from(event.target.files)
    event.target.value = ""
    if (!chosen.length) return
    setError("")
    if (chosen.length > 4 || chosen.some((page) => !imageTypes.split(",").includes(page.type) || !page.size || page.size > 4 * 1024 * 1024)) {
      setError("Her biri en fazla 4 MB olan 1–4 JPEG, PNG veya WebP fotoğraf seçin.")
      return
    }
    if (chosen.reduce((total, page) => total + page.size, 0) > 14 * 1024 * 1024) {
      setError("Menü fotoğraflarının toplam boyutu en fazla 14 MB olabilir.")
      return
    }
    setPages(chosen)
  }

  function extract() {
    run("Menü fotoğrafları okunuyor…", async (signal) => {
      const { items } = await readMenuPhotos(business.id, pages, signal)
      setRows(items.map((item, index) => ({
        id: index + 1, selected: true,
        category: (item.category || "").slice(0, 120),
        name: (item.name || "").slice(0, 120),
        price: item.price == null ? "" : String(item.price).replace(".", ","),
        description: menuImportDescription(item),
        hasIngredients: Boolean(menuImportIngredients(item.ingredients)),
        hasEnergy: Boolean(item.energy?.trim()),
      })))
    })
  }

  function research() {
    run("İçerik ve kalori kaynakları aranıyor…", async (signal) => {
      const total = needsResearch.length
      setResearchSummary("")
      let found = 0
      try {
        await researchMenuQueue(needsResearch, {
          signal,
          onProgress: (done, row, retry) => setResearchProgress({ done, total, name: row.name, retry, status: "active" }),
          lookup: (row) => researchMenuProducts(business.id, [{
            id: row.id, name: row.name.trim(), category: row.category.trim(),
            ...menuImportResearchNeeds(row),
          }], signal),
          onResult: (row, suggestions, done) => {
            const suggestion = suggestions.find((item) => item.id === row.id)
            const ingredients = !isMenuBeverage(row) && menuImportIngredients(suggestion?.ingredients)
            const energy = suggestion?.energy && `Tahmini enerji (benzer ürün): ${suggestion.energy}`
            let description = row.description
            for (const addition of [ingredients, energy].filter(Boolean)) {
              const extended = [description, addition].filter(Boolean).join("\n")
              if (extended.length <= 2000) description = extended
            }
            if (suggestion) found++
            updateRow(row.id, {
              description,
              researchDone: true,
              ingredientUrl: ingredients ? suggestion.ingredientUrl : undefined,
              energyUrl: suggestion?.energyUrl,
            })
            setResearchProgress((previous) => ({ ...previous, done }))
            setResearchSummary(`${found} ürün için öneri bulundu, ${done - found} ürün için uygun kaynak bulunamadı.`)
          },
        })
        setResearchProgress({ done: total, total, status: "complete" })
      } catch (err) {
        if (!signal.aborted) setResearchProgress((previous) => ({ ...previous, status: "interrupted" }))
        throw err
      }
    })
  }

  function commit() {
    run("Ürünler menüye ekleniyor…", async (signal) => {
      const payload = selected.map((row) => ({
        name: row.name.trim(), category: row.category.trim(), description: row.description.trim(),
        price: readImportPrice(row.price),
      }))
      const result = await commitMenuImport(business.id, payload, signal)
      onImport(result)
    })
  }

  return (
    <section className="surface menu-import" aria-labelledby="menu-import-title">
      <header className="menu-import-header">
        <div>
          <h2 id="menu-import-title" tabIndex={-1} ref={heading}>Fotoğraftan menü aktar</h2>
          <p>{business.name} işletmesinin menüsü</p>
        </div>
        <Button type="button" disabled={Boolean(busy)} onClick={onClose}>Menüye dön</Button>
      </header>
      <ol className="menu-import-steps" aria-label="Aktarım adımları">
        <li aria-current={rows.length ? undefined : "step"}>1. Fotoğraflar</li>
        <li aria-current={rows.length ? "step" : undefined}>2. Ürün önizlemesi</li>
      </ol>

      {rows.length === 0 ? (
        <div className="menu-import-upload">
          <div className="menu-import-file">
            <span className="menu-import-file-icon"><Icon name="upload" size={22} /></span>
            <div>
              <h3>Basılı menü fotoğrafları</h3>
              <p>Ürün adları ve fiyatları net görünen 1–4 sayfa seç. JPEG, PNG veya WebP. Fotoğraf başına en fazla 4 MB, toplam 14 MB.</p>
              <label className="button menu-import-file-button">
                {pages.length ? "Fotoğrafları değiştir" : "Fotoğrafları seç"}
                <input type="file" accept={imageTypes} multiple disabled={Boolean(busy)} onChange={choosePages} />
              </label>
            </div>
          </div>
          {pages.length > 0 && <ul className="menu-import-pages">{pages.map((page, index) => <li key={index}>{page.name}</li>)}</ul>}
        </div>
      ) : (
        <>
          <div className="menu-import-review">
            <div>
              <h3 tabIndex={-1} ref={reviewHeading}>Ürün önizlemesi <span>({rows.length})</span></h3>
              <p>Hücreleri düzenle ve aktarılacak ürünleri seç. Kaynaklardan gelen besin önerilerini işletmeyle doğrula.</p>
            </div>
            <Button type="button" disabled={Boolean(busy) || !needsResearch.length} onClick={research}>
              İçerik ve kalori araştır{needsResearch.length ? ` (${needsResearch.length})` : ""}
            </Button>
          </div>
          {researchProgress && <div className="menu-import-progress" data-status={researchProgress.status}>
            <div className="menu-import-progress-heading">
              <label htmlFor="menu-import-research-progress">
                {researchProgress.status === "complete" ? "Araştırma tamamlandı" :
                  researchProgress.status === "interrupted" ? "Araştırma durdu" : "Araştırılıyor"}
              </label>
              <span>%{Math.floor(100 * researchProgress.done / researchProgress.total)}</span>
            </div>
            <progress id="menu-import-research-progress" value={researchProgress.done} max={researchProgress.total} />
            <p aria-live="polite">
              {researchProgress.done}/{researchProgress.total} ürün kontrol edildi
              {researchProgress.status === "active" && ` · ${researchProgress.name}${researchProgress.retry ? " yeniden deneniyor" : ""}`}
            </p>
          </div>}
          <datalist id="menu-import-categories">
            {[...new Set([...categories.map((category) => category.name), ...rows.map((row) => row.category)])].filter(Boolean)
              .map((name) => <option key={name} value={name} />)}
          </datalist>
          <div className="menu-import-grid" role="region" aria-label="Kaydırılabilir ürün önizleme tablosu" tabIndex={0}>
            <table className="menu-import-table" aria-label="Aktarılacak ürünler">
              <thead>
                <tr>
                  <th scope="col" className="menu-import-select">
                    <input type="checkbox" aria-label="Tüm ürünleri seç" checked={selected.length === rows.length}
                      ref={(checkbox) => { if (checkbox) checkbox.indeterminate = selected.length > 0 && selected.length < rows.length }}
                      disabled={Boolean(busy)}
                      onChange={(event) => setRows(rows.map((row) => ({ ...row, selected: event.target.checked })))} />
                  </th>
                  <th scope="col">Ürün adı</th>
                  <th scope="col" className="menu-import-category">Kategori</th>
                  <th scope="col" className="menu-import-price">Fiyat (TL)</th>
                  <th scope="col" className="menu-import-note">Açıklama</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((row) => {
                  const rowLabel = row.name || `Ürün ${row.id}`
                  const priceInvalid = row.selected && readImportPrice(row.price) === null
                  const expanded = editingDescription === row.id
                  return (
                    <React.Fragment key={row.id}>
                      <tr>
                        <td className="menu-import-select">
                          <input type="checkbox" aria-label={`${rowLabel} ürününü seç`} checked={row.selected}
                            disabled={Boolean(busy)}
                            onChange={(event) => updateRow(row.id, { selected: event.target.checked })} />
                        </td>
                        <td>
                          <input aria-label={`${row.id}. ürün adı`} maxLength={120} value={row.name}
                            disabled={Boolean(busy)} aria-invalid={row.selected && !row.name.trim()}
                            onChange={(event) => updateRow(row.id, { name: event.target.value })} />
                          {duplicates.has(row.id) && <span className="menu-import-duplicate">Aynı kategoride tekrar</span>}
                        </td>
                        <td>
                          <input aria-label={`${rowLabel} kategori`} list="menu-import-categories" maxLength={120} value={row.category}
                            disabled={Boolean(busy)} aria-invalid={row.selected && !row.category.trim()}
                            onChange={(event) => updateRow(row.id, { category: event.target.value })} />
                        </td>
                        <td>
                          <input aria-label={`${rowLabel} fiyat (TL)`} inputMode="decimal" value={row.price} placeholder="Fiyatı gir"
                            disabled={Boolean(busy)} aria-invalid={priceInvalid}
                            aria-describedby={priceInvalid ? "menu-import-price-warning" : undefined}
                            onChange={(event) => updateRow(row.id, { price: event.target.value })} />
                        </td>
                        <td>
                          <button className="menu-import-note-button" type="button" aria-expanded={expanded}
                            aria-label={`${rowLabel} açıklaması`} disabled={Boolean(busy)}
                            onClick={() => setEditingDescription(expanded ? null : row.id)}>
                            <span>{row.description || "Açıklama ekle"}</span><Icon name="edit" size={16} />
                          </button>
                        </td>
                      </tr>
                      {expanded && <tr className="menu-import-note-row">
                        <td colSpan={5}>
                          <label>
                            <span>{rowLabel} açıklaması</span>
                            <textarea autoFocus maxLength={2000} rows={Math.min(8, Math.max(3, row.description.split("\n").length))}
                              value={row.description} disabled={Boolean(busy)}
                              onKeyDown={(event) => {
                                if (event.key === "Escape") {
                                  event.currentTarget.closest("tr").previousElementSibling.querySelector("button").focus()
                                  setEditingDescription(null)
                                }
                              }}
                              onChange={(event) => updateRow(row.id, { description: event.target.value, descriptionEdited: true })} />
                          </label>
                          {(row.ingredientUrl || row.energyUrl) && <div className="menu-import-sources">
                            {row.ingredientUrl && <a href={row.ingredientUrl} target="_blank" rel="noreferrer">İçerik kaynağı</a>}
                            {row.energyUrl && <a href={row.energyUrl} target="_blank" rel="noreferrer">Kalori kaynağı</a>}
                          </div>}
                        </td>
                      </tr>}
                    </React.Fragment>
                  )
                })}
              </tbody>
            </table>
          </div>
        </>
      )}
      <footer className="menu-import-footer">
        <div>
          {error && <p className="menu-import-warning" role="alert">{error}</p>}
          {invalidPrices > 0 && <p className="menu-import-warning" id="menu-import-price-warning">{invalidPrices} üründe geçerli fiyat gerekli.</p>}
          {invalidNames && <p className="menu-import-warning">Seçili ürünlerin adını ve kategorisini doldur.</p>}
          <div role="status">{busy || (rows.length > 0
            ? `${selected.length} ürün seçili${duplicates.size ? " · Aynı kategoride eşleşen ürünler atlanır" : ""}`
            : pages.length > 0 ? `${pages.length} fotoğraf seçildi` : "")}</div>
          {researchSummary && <p aria-live="polite">{researchSummary}</p>}
        </div>
        {rows.length > 0
          ? <Button type="button" kind="primary" disabled={Boolean(busy) || !selected.length || invalidPrices > 0 || invalidNames}
            onClick={commit}>Onayla ve menüye aktar</Button>
          : <Button type="button" kind="primary" disabled={Boolean(busy) || !pages.length}
            onClick={extract}>Fotoğrafları oku</Button>}
      </footer>
    </section>
  )
}
