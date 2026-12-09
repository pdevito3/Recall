import { afterEach, beforeEach, expect, test, vi } from 'vitest'


import { aScene, aSecondTabOn, allKeys, aTabOn, pass } from '@/test/draft-model-tab'
import { everyTab, freshModel, modelClients, setUpTheModel, storageWith, tearDownTheModel, tokensIn, world, type Row } from '@/test/draft-model-world'


vi.mock('@/api/generated/sessions/clients/add-session', () => ({ addSession: modelClients.addSession }))
vi.mock('@/api/generated/sessions/clients/save-raw-draft', () => ({ saveRawDraft: modelClients.saveRawDraft }))
vi.mock('@/api/generated/sessions/clients/save-cleaned-draft', () => ({ saveCleanedDraft: modelClients.saveCleanedDraft }))
vi.mock('@/api/generated/sessions/clients/get-session', () => ({ getSession: modelClients.getSession }))
vi.mock('@/api/generated/sessions/clients/get-raw-revision', () => ({ getRawRevision: modelClients.getRawRevision }))
vi.mock('@/api/generated/sessions/clients/get-cleaned-revision', () => ({ getCleanedRevision: modelClients.getCleanedRevision }))
vi.mock('@/components/notification', () => ({ Notification: { error: () => undefined, success: () => undefined, info: () => undefined } }))
vi.mock('../apis/timeline-cache', () => ({ patchTimelineRow: () => undefined, refreshTimelineHead: () => Promise.resolve() }))

beforeEach(setUpTheModel)

afterEach(tearDownTheModel)

test('a second tab on the entry shows the words of the editor, and edits only after Edit here', async () => {
  aScene()
  const first = await aTabOn('entry-1')
  first.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row

  const second = await aSecondTabOn(row)
  expect(first.page?.place).toBe('here')
  expect(second.page?.place).toBe('elsewhere')
  expect(second.wordsOfTheEditor()).toBeNull()
  expect(second.type('w2x')).toBe(false)

  world.isDown = true
  first.type('w3x')
  await pass(1000)
  expect(second.wordsOfTheEditor()).toBe('w1x w3x')
  world.isDown = false
  second.editHere()
  await pass(1000)
  expect(first.page?.place).toBe('elsewhere')
  expect(second.page?.place).toBe('here')
  expect(tokensIn(second.page?.editor ?? '')).toEqual(['w1x', 'w3x'])
  expect(first.type('w4x')).toBe(false)
  second.type('w5x')
  await pass(5000)

  expect(tokensIn(row.text)).toEqual(['w1x', 'w3x', 'w5x'])
  expect(second.page?.saver.getSnapshot().conflict).toBeNull()
  first.run(() => first.mod.stopDraftSavers())
  second.run(() => second.mod.stopDraftSavers())
})

for (const state of ['saved', 'waiting to save', 'saving', 'offline'] as const) {
  test(`Edit here while the editor is ${state} moves each word once, with its base`, async () => {
    const storage = aScene()
    world.latencyMs = () => 300
    const first = await aTabOn('entry-1')
    first.type('w1x')
    await pass(3000)
    const row = world.rows[0] as Row
    const second = await aSecondTabOn(row)
    world.appendChunk(row, 'c2x')
    if (state === 'offline') world.isDown = true
    if (state !== 'saved') first.type('w3x')
    if (state === 'saving') await pass(1000)

    second.editHere()
    await pass(600)
    expect(second.page?.place).toBe('here')
    expect(first.page?.place).toBe('elsewhere')
    if (state === 'offline') expect(tokensIn(allKeys(storage))).toContain('w3x')
    world.isDown = false
    second.type('w4x')
    await pass(60_000)

    const words = state === 'saved' ? ['w1x', 'c2x', 'w4x'] : ['w1x', 'c2x', 'w3x', 'w4x']
    expect(tokensIn(row.text)).toEqual(words)
    expect(tokensIn(second.page?.editor ?? '')).toEqual(words)
    expect(second.page?.saver.getSnapshot().conflict).toBeNull()
    expect(tokensIn(allKeys(storage))).toEqual([])
    first.run(() => first.mod.stopDraftSavers())
    second.run(() => second.mod.stopDraftSavers())
  })
}

test('words that a take brings during the read of an older take keep their base, so the words of another device stay', async () => {
  aScene()
  const first = await aTabOn('entry-1')
  first.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  const second = await aSecondTabOn(row)
  // The read of a take waits up to 3 s, and this read answers just before.
  world.readsTakeMs = 2_800
  second.editHere()
  await pass(700)
  expect(second.page?.place).toBe('waiting')

  world.readsTakeMs = null
  world.isDown = true
  first.editHere()
  await pass(700)
  world.appendChunk(row, 'c2x')
  first.type('w3x')
  await pass(500)
  second.editHere()
  await pass(600)
  expect(second.page?.place).toBe('here')
  expect(tokensIn(second.page?.editor ?? '')).toEqual(['w1x', 'w3x'])
  // The read of the first take answers now, with c2x.
  await pass(5_000)
  world.isDown = false
  await pass(60_000)

  expect(tokensIn(row.text)).toEqual(['w1x', 'c2x', 'w3x'])
  expect(tokensIn(second.page?.editor ?? '')).toEqual(['w1x', 'c2x', 'w3x'])
  first.run(() => first.mod.stopDraftSavers())
  second.run(() => second.mod.stopDraftSavers())
})

test('a crash of the editor frees the entry, and the next tab takes its words from storage', async () => {
  const storage = aScene()
  const first = await aTabOn('entry-1')
  first.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  world.isDown = true
  first.type('w2x')
  await pass(1000)
  first.kill(storage)

  world.isDown = false
  const next = await aSecondTabOn(row)
  await pass(1000)
  expect(next.page?.place).toBe('here')
  expect(tokensIn(next.page?.editor ?? '')).toEqual(['w1x', 'w2x'])
  next.type('w3x')
  await pass(60_000)

  expect(tokensIn(row.text)).toEqual(['w1x', 'w2x', 'w3x'])
  expect(tokensIn(allKeys(storage))).toEqual([])
  next.run(() => next.mod.stopDraftSavers())
})

test('a close of the editor gives the entry to a tab that shows it, and that tab edits from the words of the editor', async () => {
  const storage = aScene()
  const first = await aTabOn('entry-1')
  first.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  const second = await aSecondTabOn(row)
  world.isDown = true
  first.type('w2x')
  await pass(1000)
  expect(second.wordsOfTheEditor()).toBe('w1x w2x')

  // The tab that waits in line gets the lock with no click, and it takes the key that the editor left.
  first.close()
  await pass(1000)
  expect(second.page?.place).toBe('here')
  expect(tokensIn(second.page?.editor ?? '')).toEqual(['w1x', 'w2x'])
  world.isDown = false
  await pass(60_000)

  expect(tokensIn(row.text)).toEqual(['w1x', 'w2x'])
  expect(tokensIn(allKeys(storage))).toEqual([])
  second.run(() => second.mod.stopDraftSavers())
})

test('a frozen editor that wakes after a steal shows the words of the new editor, and no word repeats', async () => {
  const storage = aScene()
  const first = await aTabOn('entry-1')
  first.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  world.isDown = true
  first.type('w2x')
  await pass(1000)
  first.freeze()

  const second = await aSecondTabOn(row)
  second.editHere()
  await pass(1000)
  expect(second.page?.place).toBe('here')
  expect(tokensIn(second.page?.editor ?? '')).toEqual(['w1x', 'w2x'])
  second.type('w3x')
  await pass(1000)

  first.wake()
  await pass(1000)
  expect(first.page?.place).toBe('elsewhere')
  expect(first.type('w4x')).toBe(false)
  world.isDown = false
  await pass(60_000)

  expect(tokensIn(row.text)).toEqual(['w1x', 'w2x', 'w3x'])
  expect(tokensIn(allKeys(storage))).toEqual([])
  first.run(() => first.mod.stopDraftSavers())
  second.run(() => second.mod.stopDraftSavers())
})

test('on a full storage, a steal moves the words of the editor over the channel, and the new editor merges them once from their base', async () => {
  let isFull = false
  const storage = storageWith(() => isFull)
  vi.stubGlobal('localStorage', storage)
  freshModel()
  everyTab.clear()
  const first = await aTabOn('entry-1')
  first.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  const second = await aSecondTabOn(row)
  isFull = true
  world.isDown = true
  first.type('w2x')
  await pass(1000)
  expect(tokensIn(allKeys(storage))).not.toContain('w2x')
  world.isDown = false
  world.appendChunk(row, 'c3x')

  second.editHere()
  await pass(1000)
  expect(first.page?.place).toBe('elsewhere')
  expect(second.page?.place).toBe('here')
  second.type('w4x')
  await pass(60_000)

  // Both sides added after w1x, so the other device goes first, then the person, as for each merge.
  expect(tokensIn(row.text)).toEqual(['w1x', 'c3x', 'w2x', 'w4x'])
  expect(tokensIn(second.page?.editor ?? '')).toEqual(['w1x', 'c3x', 'w2x', 'w4x'])
  expect(second.page?.saver.getSnapshot().conflict).toBeNull()
  first.run(() => first.mod.stopDraftSavers())
  second.run(() => second.mod.stopDraftSavers())
})

test('on a full storage, words that a frozen editor hands over when it wakes show in a notice of the new editor at once', async () => {
  let isFull = false
  const storage = storageWith(() => isFull)
  vi.stubGlobal('localStorage', storage)
  freshModel()
  everyTab.clear()
  const first = await aTabOn('entry-1')
  first.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  const second = await aSecondTabOn(row)
  isFull = true
  world.isDown = true
  first.type('w2x')
  await pass(1000)
  first.freeze()
  second.editHere()
  await pass(1000)
  expect(second.page?.place).toBe('here')

  first.wake()
  await pass(1)
  // The words are only in the memory of the new editor now, so its notice must name them before the next change of a saver.
  expect(first.page?.place).toBe('elsewhere')
  expect(tokensIn(second.notices().map((notice) => ('words' in notice ? notice.words : '')).join(' '))).toContain('w2x')
  world.isDown = false
  isFull = false
  await pass(60_000)
  expect(tokensIn(row.text)).toEqual(['w1x', 'w2x'])
  expect(tokensIn(allKeys(storage))).toEqual([])
  first.run(() => first.mod.stopDraftSavers())
  second.run(() => second.mod.stopDraftSavers())
})

for (const isFullAtTheWake of [true, false]) {
  test(`a tab that wakes with an old grant of Edit here takes no words and no edit from the editor, with ${isFullAtTheWake ? 'a full storage' : 'room in storage'}`, async () => {
    let isFull = false
    const storage = storageWith(() => isFull)
    vi.stubGlobal('localStorage', storage)
    freshModel()
    everyTab.clear()
    const first = await aTabOn('entry-1')
    first.type('w1x')
    await pass(2000)
    const row = world.rows[0] as Row
    const frozen = await aSecondTabOn(row)
    frozen.editHere()
    frozen.freeze()
    await pass(100)
    first.editHere()
    await pass(1000)
    expect(first.page?.place).toBe('here')
    const third = await aSecondTabOn(row)
    isFull = isFullAtTheWake
    world.isDown = true
    first.type('w2x')
    await pass(1500)
    third.editHere()
    await pass(1000)
    first.editHere()
    await pass(1000)
    expect(first.page?.place).toBe('here')

    frozen.wake()
    await pass(1000)
    expect(first.type('w3x')).toBe(true)
    await pass(1000)

    expect(first.page?.place).toBe('here')
    expect(tokensIn(first.page?.editor ?? '')).toEqual(['w1x', 'w2x', 'w3x'])
    expect(frozen.page?.place).toBe('elsewhere')
    world.isDown = false
    isFull = false
    await pass(60_000)
    expect(tokensIn(row.text)).toEqual(['w1x', 'w2x', 'w3x'])
    for (const tab of [first, frozen, third]) tab.run(() => tab.mod.stopDraftSavers())
  })
}

test('on a full storage, a tab that gets the lock while the editor gives its words after a steal takes the words', async () => {
  let isFull = false
  const storage = storageWith(() => isFull)
  vi.stubGlobal('localStorage', storage)
  freshModel()
  everyTab.clear()
  const first = await aTabOn('entry-1')
  first.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  const second = await aSecondTabOn(row)
  isFull = true
  world.isDown = true
  first.type('w2x')
  await pass(1500)

  // The steal ends the lock of the editor, and the tab that stole reloads before it acts on the lock.
  second.editHere()
  second.close()
  const third = await aSecondTabOn(row)
  await pass(1000)

  expect(third.page?.place).toBe('here')
  expect(tokensIn(third.page?.editor ?? '')).toEqual(['w1x', 'w2x'])
  world.isDown = false
  isFull = false
  await pass(60_000)
  expect(tokensIn(row.text)).toEqual(['w1x', 'w2x'])
  for (const tab of [first, third]) tab.run(() => tab.mod.stopDraftSavers())
})

test('on a full storage, a tab that wakes with a grant that another tab stole since passes on the words that came for it', async () => {
  let isFull = false
  const storage = storageWith(() => isFull)
  vi.stubGlobal('localStorage', storage)
  freshModel()
  everyTab.clear()
  const first = await aTabOn('entry-1')
  first.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  const frozen = await aSecondTabOn(row)
  isFull = true
  world.isDown = true
  first.type('w2x')
  await pass(1500)

  // The editor gives its words to the tab that pressed Edit here and froze at once, and the editor closes.
  frozen.editHere()
  frozen.freeze()
  await pass(100)
  first.close()
  const third = await aSecondTabOn(row)
  third.editHere()
  await pass(1000)
  expect(third.page?.place).toBe('here')

  frozen.wake()
  await pass(1000)

  expect(frozen.page?.place).toBe('elsewhere')
  expect(third.page?.place).toBe('here')
  world.isDown = false
  isFull = false
  await pass(60_000)
  expect(tokensIn(row.text)).toEqual(['w1x', 'w2x'])
  for (const tab of [frozen, third]) tab.run(() => tab.mod.stopDraftSavers())
})

test('a reload with a second tab open keeps the words on the screen, whichever tab took the key', async () => {
  const storage = aScene()
  world.isDown = true
  const reloading = await aTabOn('entry-1')
  reloading.type('w1x')
  await pass(1000)
  const other = await aTabOn('entry-2')
  await pass(1000)

  reloading.close()
  await pass(1000)
  const back = await aTabOn('entry-1')
  await pass(1000)

  expect(back.page?.place).toBe('here')
  expect(back.page?.editor).toBe('w1x')
  expect(tokensIn(allKeys(storage))).toContain('w1x')
  world.isDown = false
  await pass(60_000)
  expect(tokensIn(world.rows.find(({ clientSessionId }) => clientSessionId === 'entry-1')?.text ?? '')).toEqual(['w1x'])
  back.run(() => back.mod.stopDraftSavers())
  other.run(() => other.mod.stopDraftSavers())
})
