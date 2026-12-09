import { afterEach, beforeEach, expect, test, vi } from 'vitest'


import { aScene, allKeys, aTabOn, pass, type Page } from '@/test/draft-model-tab'
import { modelClients, owner, setUpTheModel, tearDownTheModel, tokensIn, world, type Row } from '@/test/draft-model-world'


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

test('a held text that another held text starts with stays, and both reach the server', async () => {
  const storage = aScene()
  world.isDown = true
  const held = (clientSessionId: string, writer: string, words: string) =>
    storage.setItem(
      `recall.unsent.${owner}.${writer}.1`,
      JSON.stringify({ key: `${clientSessionId}.raw`, channel: 'raw', clientSessionId, startedAt: '2026-11-07T00:00:00.000Z', sessionId: null, baseRevision: 0, baseText: '', change: null, held: words }),
    )
  held('entry-1', 'tab-gone-1', 'w1x')
  held('entry-2', 'tab-gone-2', 'w1x w2x')

  const tab = await aTabOn('entry-3')
  await pass(1000)
  world.isDown = false
  await pass(60_000)

  expect(world.rows.map(({ text }) => tokensIn(text).join(' ')).sort()).toEqual(['w1x', 'w1x w2x'])
  tab.run(() => tab.mod.stopDraftSavers())
})

test('a lost save whose reply did not come is lost again at the replay, and a merge puts its words and the chunk in the Draft', async () => {
  const storage = aScene()
  const tab = await aTabOn('entry-1')
  tab.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  world.appendChunk(row, 'c2x')
  world.losesNextReply = true
  tab.type('w3x')
  await pass(10_000)

  expect(tokensIn(row.text)).toEqual(['w1x', 'c2x', 'w3x'])
  expect(tokensIn(tab.page?.editor ?? '')).toEqual(['w1x', 'c2x', 'w3x'])
  expect(tab.page?.saver.getSnapshot().conflict).toBeNull()
  expect(tokensIn(allKeys(storage))).toEqual([])
  tab.run(() => tab.mod.stopDraftSavers())
})

test('a won save whose reply did not come raises no notice, and the read gives the base', async () => {
  aScene()
  const tab = await aTabOn('entry-1')
  tab.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  world.appendChunk(row, 'c2x')
  tab.run(() => (tab.page as Page).saver.moveBaseTo(row.draftRevision, row.text))
  world.losesNextReply = true
  tab.type('w3x')
  await pass(10_000)

  expect(tokensIn(row.text)).toContain('w3x')
  expect(tab.page?.saver.getSnapshot().conflict).toBeNull()
  expect(tab.page?.saver.getSnapshot().baseRevision).toBe(row.draftRevision)
  expect(tab.page?.saver.lastSavedWords()).toBe(row.text)
  tab.run(() => tab.mod.stopDraftSavers())
})

test('a merge whose reply did not come finds its words in the Draft at the replay, and nothing repeats', async () => {
  aScene()
  const tab = await aTabOn('entry-1')
  tab.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  world.appendChunk(row, 'c2x')
  tab.type('w3x')
  world.losesNextReply = true
  await pass(1000)
  world.losesNextReply = true
  await pass(10_000)

  expect(tokensIn(row.text)).toEqual(['w1x', 'c2x', 'w3x'])
  expect(tab.page?.saver.getSnapshot().conflict).toBeNull()
  tab.run(() => tab.mod.stopDraftSavers())
})

test('a save that won with no reply, then a chunk and more typing during the read, puts each word in the Draft once', async () => {
  aScene()
  const tab = await aTabOn('entry-1')
  tab.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  world.losesNextReply = true
  world.readsTakeMs = 1500
  tab.type('w2x')
  await pass(1000)
  world.appendChunk(row, 'c3x')
  tab.type('w4x')
  await pass(15_000)

  expect([...tokensIn(row.text)].sort()).toEqual(['c3x', 'w1x', 'w2x', 'w4x'])
  expect([...tokensIn(tab.page?.editor ?? '')].sort()).toEqual(['c3x', 'w1x', 'w2x', 'w4x'])
  expect(tab.page?.saver.getSnapshot().conflict).toBeNull()
  tab.run(() => tab.mod.stopDraftSavers())
})

test('a read after a replay that sees a later save of this page raises no notice of a loss', async () => {
  aScene()
  const tab = await aTabOn('entry-1')
  tab.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  world.losesNextReply = true
  tab.type('w2x')
  await pass(1000)
  tab.type('w3x')
  world.readsTakeMs = 1500
  await pass(10_000)

  expect(tokensIn(row.text)).toContain('w3x')
  expect(tab.page?.saver.getSnapshot().conflict).not.toBe('wordsMovedToHistory')
  tab.run(() => tab.mod.stopDraftSavers())
})

test('a read after a replay that sees a later save before its reply raises no notice of a loss', async () => {
  aScene()
  const tab = await aTabOn('entry-1')
  tab.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  world.losesNextReply = true
  tab.type('w2x')
  await pass(1000)
  tab.type('w3x')
  world.latencyMs = () => 2000
  world.readsTakeMs = 1500
  const saver = (tab.page as Page).saver
  const conflicts: unknown[] = []
  saver.subscribe(() => conflicts.push(saver.getSnapshot().conflict))
  await pass(15_000)

  expect(tokensIn(row.text)).toContain('w3x')
  expect(conflicts).not.toContain('wordsMovedToHistory')
  tab.run(() => tab.mod.stopDraftSavers())
})

test('a save with an old base after a chunk merges with no click: the chunk stays, and each word of the person is in the Draft once', async () => {
  aScene()
  const tab = await aTabOn('entry-1')
  tab.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  world.appendChunk(row, 'c2x')
  tab.type('w3x')
  await pass(2000)
  tab.type('w4x')
  await pass(2000)

  expect(tokensIn(row.text)).toEqual(['w1x', 'c2x', 'w3x', 'w4x'])
  expect(tokensIn(tab.page?.editor ?? '')).toEqual(['w1x', 'c2x', 'w3x', 'w4x'])
  expect(tab.page?.saver.getSnapshot().conflict).toBeNull()
  tab.run(() => tab.mod.stopDraftSavers())
})

for (const paceMs of [1000, 250, 100, 50]) {
  test(`against a writer that saves each ${paceMs} ms, the words of the page are in the Draft once after the writer stops, and the page waits after 3 losses`, async () => {
    aScene()
    world.latencyMs = () => 60
    const tab = await aTabOn('entry-1')
    tab.type('w1x')
    await pass(2000)
    const row = world.rows[0] as Row
    const saves: { at: number; outcome: string }[] = []
    const save = world.saveRaw.bind(world)
    world.saveRaw = async (request) => {
      const at = Date.now()
      const reply = await save(request)
      saves.push({ at, outcome: reply.outcome })
      return reply
    }
    let writes = 0
    const writer = setInterval(() => world.appendChunk(row, `c${(writes += 1)}x`), paceMs)
    for (let word = 2; word <= 7; word += 1) {
      tab.type(`w${word}x`)
      await pass(1000)
    }
    clearInterval(writer)
    await pass(120_000)

    const words = tokensIn(row.text).filter((token) => token.startsWith('w'))
    expect(words).toEqual(['w1x', 'w2x', 'w3x', 'w4x', 'w5x', 'w6x', 'w7x'])
    expect(tokensIn(row.text).filter((token) => token.startsWith('c'))).toHaveLength(writes)
    expect(tab.page?.saver.getSnapshot().conflict).toBeNull()
    let lostInARow = 0
    for (const [at, { outcome }] of saves.entries()) {
      if (at > 0 && lostInARow >= 3) expect(saves[at].at - saves[at - 1].at).toBeGreaterThanOrEqual(Math.min(1000 * 2 ** (lostInARow - 3), 30_000))
      lostInARow = outcome === 'Lost' ? lostInARow + 1 : 0
    }
    expect(saves[saves.length - 1]?.outcome).not.toBe('Lost')
    tab.run(() => tab.mod.stopDraftSavers())
  })
}
