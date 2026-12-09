import { afterEach, beforeEach, expect, test, vi } from 'vitest'


import { aScene, allKeys, aTabOn, pass } from '@/test/draft-model-tab'
import { freshModel, modelClients, owner, setUpTheModel, storageWith, tearDownTheModel, tokensIn, world, type Row } from '@/test/draft-model-world'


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

test('a discard removes only the words of its notice, also when a frozen tab wakes and types more', async () => {
  const storage = aScene()
  world.isDown = true
  const frozen = await aTabOn('entry-1')
  frozen.type('w1x')
  await pass(1000)
  frozen.freeze()

  const other = await aTabOn('entry-2')
  await pass(1000)
  const notice = other.notices().find((one) => 'words' in one && one.words.includes('w1x'))
  frozen.wake()
  await pass(10)
  frozen.type('w2x')
  await pass(1000)
  other.run(() => notice?.saver.discard())

  expect(tokensIn(allKeys(storage))).toContain('w2x')
  world.isDown = false
  await pass(60_000)
  expect(tokensIn(world.allText())).toContain('w2x')
  frozen.run(() => frozen.mod.stopDraftSavers())
  other.run(() => other.mod.stopDraftSavers())
})

test('a sign-out in one tab names the words that only the memory of another tab holds', async () => {
  let isFull = false
  const storage = storageWith(() => isFull)
  vi.stubGlobal('localStorage', storage)
  freshModel()
  world.isDown = true
  const typing = await aTabOn('entry-1')
  const leaving = await aTabOn('entry-2')
  await pass(1000)
  isFull = true
  typing.type('w1x')
  await pass(1000)

  const reports = leaving.run(() => leaving.keys.askOtherTabsToSettle(2000))
  await pass(5000)
  const shown = leaving.run(() => leaving.savers.unsentWordsOnThisDevice(owner, []))
  const ofOtherTab = leaving.run(() => leaving.savers.unsentWordsOnThisDevice(owner, []))
  const otherTabs = await reports

  expect(shown.concat(ofOtherTab).some(({ words }) => words.includes('w1x'))).toBe(false)
  const named = leaving.run(() => leaving.savers.unsentWordsOnThisDevice(owner, otherTabs))
  expect(named).toEqual(expect.arrayContaining([expect.objectContaining({ words: 'w1x', isOnlyInMemory: true })]))
  typing.run(() => typing.mod.stopDraftSavers())
  leaving.run(() => leaving.mod.stopDraftSavers())
})

test('a discard at sign-out leaves no readable text of the words that it named', async () => {
  const storage = aScene()
  world.isDown = true
  const gone = await aTabOn('entry-1')
  gone.type('w1x')
  await pass(1000)
  gone.close()
  storage.setItem(
    `recall.unsent.${owner}.tab-gone.1`,
    JSON.stringify({ key: 'entry-2.raw', channel: 'raw', clientSessionId: 'entry-2', startedAt: '2026-11-07T00:00:00.000Z', sessionId: null, baseRevision: 0, baseText: '', change: null, held: 'w2x' }),
  )

  const leaving = await aTabOn('entry-3')
  await pass(1000)
  const shown = leaving.run(() => leaving.savers.unsentWordsOnThisDevice(owner, []))
  expect(tokensIn(shown.map(({ words }) => words).join(' '))).toEqual(expect.arrayContaining(['w1x', 'w2x']))
  leaving.run(() => {
    for (const { discard } of shown) discard()
  })

  expect(tokensIn(allKeys(storage))).toEqual([])
  leaving.run(() => leaving.mod.stopDraftSavers())
})

test('a discard at sign-out removes the key of a tab that still lives, with the words that it named', async () => {
  const storage = aScene()
  world.isDown = true
  const live = await aTabOn('entry-1')
  live.type('w1x')
  await pass(1000)

  const leaving = await aTabOn('entry-2')
  await pass(1000)
  const shown = leaving.run(() => leaving.savers.unsentWordsOnThisDevice(owner, []))
  expect(tokensIn(shown.map(({ words }) => words).join(' '))).toEqual(['w1x'])
  leaving.run(() => {
    for (const { discard } of shown) discard()
  })

  expect(tokensIn(allKeys(storage))).toEqual([])
  live.run(() => live.mod.stopDraftSavers())
  leaving.run(() => leaving.mod.stopDraftSavers())
})

test('a discard at sign-out leaves words that the person typed after the list', async () => {
  const storage = aScene()
  world.isDown = true
  const tab = await aTabOn('entry-1')
  tab.type('w1x')
  await pass(1000)
  const shown = tab.run(() => tab.savers.unsentWordsOnThisDevice(owner, []))
  tab.type('w2x')
  await pass(1000)

  tab.run(() => {
    tab.mod.stopDraftSavers()
    for (const { discard } of shown) discard()
  })

  expect(tokensIn(allKeys(storage))).toContain('w2x')
})

test('a saver that took the key of a tab that left and moved to a new entry counts once', async () => {
  const storage = aScene()
  const tab = await aTabOn('entry-1')
  tab.type('w1x')
  await pass(2000)
  const row = world.rows[0] as Row
  storage.setItem(`recall.left.tab-gone`, '1')
  storage.setItem(
    `recall.unsent.${owner}.tab-gone.1`,
    JSON.stringify({ key: 'entry-1.raw', channel: 'raw', clientSessionId: 'entry-1', startedAt: '2026-11-07T00:00:00.000Z', sessionId: row.id, baseRevision: 1, baseText: row.text, change: { value: 'w2x', savedAt: '2026-11-07T00:00:01.000Z' }, held: null }),
  )
  world.rows = []
  world.refusesACreate = true

  tab.resume()
  await pass(40_000)

  const shown = tab.run(() => tab.savers.unsentWordsOnThisDevice(owner, [])).map(({ words }) => words)
  expect(shown.filter((words) => words === 'w2x')).toEqual(['w2x'])
  tab.run(() => tab.mod.stopDraftSavers())
})
