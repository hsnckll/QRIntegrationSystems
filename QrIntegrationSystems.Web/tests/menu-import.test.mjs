import assert from 'node:assert/strict'
import test from 'node:test'
import { readImportPrice, menuNameKey, menuImportDescription, menuImportResearchNeeds, researchMenuQueue } from '../src/features/superadmin/menu-import.js'

test('research queue finishes each product before moving on and retries a temporary limit', async () => {
  const calls = []
  const results = []
  const pauses = []
  let remainingFailures = 1
  await researchMenuQueue([1, 2, 3], {
    signal: new AbortController().signal,
    async lookup(id) {
      calls.push(id)
      if (id === 2 && remainingFailures-- > 0) throw { status: 429, details: { retryable: true } }
      return `result ${id}`
    },
    onResult: (id, result) => results.push([id, result]),
    pause: async (delay) => { pauses.push(delay) },
  })
  assert.deepEqual(calls, [1, 2, 2, 3])
  assert.deepEqual(results, [[1, 'result 1'], [2, 'result 2'], [3, 'result 3']])
  assert.equal(pauses.length, 1)
})

test('a per-project quota stops the queue and keeps completed results', async () => {
  const completed = []
  const quota = { status: 429, details: { retryable: false } }
  await assert.rejects(researchMenuQueue([1, 2, 3], {
    signal: new AbortController().signal,
    async lookup(id) {
      if (id !== 1) throw quota
      return id
    },
    onResult: (id) => completed.push(id),
    pause: () => assert.fail('The project quota cannot recover on retry'),
  }), (error) => error === quota)
  assert.deepEqual(completed, [1])
})

test('printed ingredients and energy keep their labels, portion and original units', () => {
  assert.equal(menuImportDescription({ description: 'Sıcak servis edilir.', ingredients: 'Kaşar, ekmek', energy: '320 kcal / porsiyon' }),
    'Sıcak servis edilir.\nİçerik:\n1. Kaşar\n2. ekmek\nEnerji: 320 kcal / porsiyon')
  assert.equal(menuImportDescription({ ingredients: ['Domates', 'Kırmızı biber, isteğe bağlı', 'Tuz'] }),
    'İçerik:\n1. Domates\n2. Kırmızı biber, isteğe bağlı\n3. Tuz')
  assert.equal(menuImportDescription({ description: null, ingredients: '', energy: null }), '')
  const long = menuImportDescription({ description: 'a'.repeat(2000), energy: '320 kcal' })
  assert.equal(long.length, 2000)
  assert.ok(long.endsWith('\nEnerji: 320 kcal'))
})

test('beverages import and research energy only, including Ayran in a generic category', () => {
  const info = { name: 'Ev yapımı şerbet', category: 'SOĞUK İÇECEKLER', description: 'Bol buzlu',
    ingredients: 'Su, şeker', energy: '45 kcal / 100 ml' }
  assert.equal(menuImportDescription(info), 'Enerji: 45 kcal / 100 ml')
  assert.equal(menuImportDescription({ ...info, energy: null }), '')
  assert.deepEqual(menuImportResearchNeeds({ name: 'Ayran (30 cl)', category: 'Diğer' }),
    { needIngredients: false, needEnergy: true })
  assert.deepEqual(menuImportResearchNeeds({ name: 'Türk Kahvesi', category: 'Kahveler', hasEnergy: true }),
    { needIngredients: false, needEnergy: false })
  assert.deepEqual(menuImportResearchNeeds({ name: 'Ayran Aşı Çorbası', category: 'Çorbalar' }),
    { needIngredients: true, needEnergy: true })
  assert.deepEqual(menuImportResearchNeeds({ name: 'Çikolatalı Pasta', category: 'Tatlılar ve İçecekler' }),
    { needIngredients: true, needEnergy: true })
})

test('menu prices require explicit, valid Turkish or decimal input', () => {
  for (const [value, expected] of [['', null], [' ', null], ['0', 0], ['195,50', 195.5], ['195.50', 195.5], ['1.250,50', 1250.5], ['1.250', 1250], ['-2', null], ['3e2', null], ['10,999', null], ['100000000,01', null]]) {
    assert.equal(readImportPrice(value), expected, value)
  }
})

test('menu names match Turkish case and composed characters', () => {
  assert.equal(menuNameKey(' İÇECEKLER '), menuNameKey('içecekler'))
  assert.equal(menuNameKey('Islak Burger'), menuNameKey('ıslak burger'))
})
