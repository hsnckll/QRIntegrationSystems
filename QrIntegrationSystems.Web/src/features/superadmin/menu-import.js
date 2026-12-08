export function readImportPrice(input) {
  const value = input.trim()
  const grouped = /^\d{1,3}(\.\d{3})+(,\d{1,2})?$/.test(value)
  const plain = /^\d+([,.]\d{1,2})?$/.test(value)
  if (!grouped && !plain) return null
  const price = Number((grouped ? value.replaceAll('.', '') : value).replace(',', '.'))
  return price <= 100_000_000 ? price : null
}

export function menuNameKey(value) {
  return value.trim().normalize('NFC').toLocaleLowerCase('tr')
}

function beverageKey(value = '') {
  return menuNameKey(value).normalize('NFD').replace(/\p{M}/gu, '').replaceAll('ı', 'i')
}

export function isMenuBeverage({ name, category }) {
  const group = beverageKey(category)
  const mixedGroup = /\b(tatlilar?|yemekler?|pastalar?|atistirmaliklar?)\b/.test(group)
  if (!mixedGroup && /\b(icecek\w*|mesrubat\w*|kahve\w*|kokteyl\w*)\b/.test(group)) return true

  const product = beverageKey(name).replace(/\s*[(\[]?\d+(?:[.,]\d+)?\s*(?:ml|cl|l|lt)[)\]]?$/, '').trim()
  return /^(?:(?:acik|demli|soguk|sicak|buyuk|kucuk|taze|ev yapimi) )*(?:ayran|su|soda|maden suyu|limonata|salgam(?: suyu)?|cay|turk kahvesi|filtre kahve|espresso|americano|latte|cappuccino|sicak cikolata|salep|kola|coca[ -]cola|fanta|sprite|(?:portakal|elma|visne|seftali|nar|meyve) suyu)$/.test(product)
}

export function menuImportResearchNeeds(row) {
  return { needIngredients: !isMenuBeverage(row) && !row.hasIngredients, needEnergy: !row.hasEnergy }
}

export function menuImportIngredients(value) {
  const items = Array.isArray(value) ? value : (value || '').split(/,(?!\d)|;|\r?\n/)
  const lines = []
  let length = 'İçerik:'.length
  for (const item of items) {
    const ingredient = item.trim().replace(/\s+/g, ' ')
    if (!ingredient) continue
    const line = `${lines.length + 1}. ${ingredient}`
    if (length + line.length + 1 > 1500) break
    lines.push(line)
    length += line.length + 1
  }
  return lines.length ? ['İçerik:', ...lines].join('\n') : ''
}

export function menuImportDescription(item) {
  const { description, ingredients, energy } = item
  if (isMenuBeverage(item)) return energy?.trim() ? `Enerji: ${energy.trim().slice(0, 200)}` : ''
  const details = [
    menuImportIngredients(ingredients),
    energy?.trim() && `Enerji: ${energy.trim().slice(0, 200)}`,
  ].filter(Boolean).join('\n')
  const limit = details ? 2000 - details.length - 1 : 2000
  return [description?.trim().slice(0, limit).trimEnd(), details].filter(Boolean).join('\n')
}

function waitForResearchRetry(delay, signal) {
  return new Promise((resolve, reject) => {
    signal.throwIfAborted()
    const abort = () => {
      clearTimeout(timer)
      reject(signal.reason)
    }
    const timer = setTimeout(() => {
      signal.removeEventListener('abort', abort)
      resolve()
    }, delay)
    signal.addEventListener('abort', abort, { once: true })
  })
}

export async function researchMenuQueue(rows, { lookup, signal, onResult, onProgress, pause = waitForResearchRetry }) {
  for (const [index, row] of rows.entries()) {
    for (let attempt = 0; ; attempt++) {
      signal.throwIfAborted()
      onProgress?.(index, row, attempt)
      try {
        const result = await lookup(row)
        signal.throwIfAborted()
        onResult(row, result, index + 1)
        break
      } catch (error) {
        signal.throwIfAborted()
        const delays = error.status === 429 ? [12000, 25000, 45000] : [1000, 3000, 8000]
        const retryable = error.details?.retryable ?? [0, 429, 502, 503, 504].includes(error.status)
        if (!retryable || attempt >= delays.length) throw error
        await pause(delays[attempt], signal)
      }
    }
  }
}
