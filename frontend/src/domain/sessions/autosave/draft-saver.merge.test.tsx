import { QueryClient } from '@tanstack/react-query'
import { afterEach, expect, test, vi } from 'vitest'

import { addSession } from '@/api/generated/sessions/clients/add-session'
import { getSession } from '@/api/generated/sessions/clients/get-session'
import type { SessionDto } from '@/api/generated/models/types/session-dto'
import { saveRawDraft } from '@/api/generated/sessions/clients/save-raw-draft'
import { ProblemDetailsError } from '@/lib/problem-details'
import { aSaver, clientAnswering, doc, entryWith, entryWithWords, fromBase, keptAt, lostAt, lostWithNoNumber, owner, removeEachKey, storedByAnotherTab, target, wonAt, wordsInKeys } from '@/test/draft-saver'

import { SessionKeys } from '../apis/session.keys'
import { plainWordsOf } from '../editor/content'
import { DraftSaver } from './draft-saver'
import { waitAfterLosses, shownStatusOf } from './draft-state'
import { closeEntryLocks } from './entry-lock'
import { readOutbox } from './outbox'
import { removeNoticesOfWordsInHistory, unsentWordsOnThisDevice } from './tab-savers'

vi.mock('@/api/generated/sessions/clients/add-session')
vi.mock('@/api/generated/sessions/clients/get-raw-revision')
vi.mock('@/api/generated/sessions/clients/get-session')
vi.mock('@/api/generated/sessions/clients/save-cleaned-draft')
vi.mock('@/api/generated/sessions/clients/save-raw-draft')

// These tests run one tab with no Web Locks, as on plain HTTP, so the lock of an entry comes at once from the mark in
// storage. The lock reads the lock manager when its module loads, so this runs before the imports. The model test and
// the end-to-end tests run Web Locks.
vi.hoisted(() => {
  Object.defineProperty(navigator, 'locks', { configurable: true, get: () => undefined })
})

afterEach(() => {
  closeEntryLocks()
  localStorage.clear()
  vi.restoreAllMocks()
  vi.resetAllMocks()
})

test('after a loss, the page reads the Draft, merges the change of the person into it one time, and saves from the number of the read', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostAt(5))
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(6))
  const saver = new DraftSaver(fromBase, clientAnswering(doc('base', 'a chunk'), 5))
  const shown = vi.fn()
  saver.subscribeToNewWords(shown)

  saver.edit(doc('base', 'my words'))
  saver.flush()
  await vi.waitFor(() => expect(saver.getSnapshot().status.kind).toBe('saved'))

  const [lost, merge] = vi.mocked(saveRawDraft).mock.calls.map(([call]) => call.body)
  expect(saveRawDraft).toHaveBeenCalledTimes(2)
  expect(merge).toMatchObject({ text: doc('base', 'a chunk', 'my words'), baseRevision: 5 })
  expect(merge?.savedAt).not.toBe(lost?.savedAt)
  expect(shown).toHaveBeenCalledWith(doc('base', 'a chunk', 'my words'), 'mergedIntoNewest')
  expect(saver.getSnapshot()).toMatchObject({ baseRevision: 6, conflict: null })
  saver.stop()
})

test('a loss, then a delete of the entry on another device: the read finds no entry, and the words go to a new entry', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostAt(5))
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(1))
  vi.mocked(addSession).mockResolvedValue({ ...entryWithWords('', 0), id: 'session-2' })
  const queryClient = new QueryClient()
  vi.mocked(getSession).mockRejectedValue(new ProblemDetailsError({ type: 'about:blank', title: 'Gone', status: 404 }))
  const saver = new DraftSaver(fromBase, queryClient)

  saver.edit(doc('base', 'my words'))
  saver.flush()
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledTimes(2))
  await vi.waitFor(() => expect(saver.getSnapshot().status.kind).toBe('saved'))

  expect(addSession).toHaveBeenCalledOnce()
  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0]).toMatchObject({ path: { id: 'session-2' }, body: { text: doc('base', 'my words'), baseRevision: 0 } })
  expect(saver.getSnapshot()).toMatchObject({ sessionId: 'session-2', movedFromDeletedEntry: true, waitsForAnotherWriter: false })
  saver.stop()
})

test('a paragraph that the person changed and another device kept is not added a second time', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostAt(5))
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(6))
  const saver = new DraftSaver(fromBase, clientAnswering(doc('base', 'OTHERDEVICE', 'CHUNK'), 5))

  saver.edit(doc('base word1'))
  saver.flush()
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledTimes(2))

  expect(plainWordsOf(vi.mocked(saveRawDraft).mock.lastCall?.[0].body.text ?? '')).toBe('base word1\nOTHERDEVICE\nCHUNK')
  saver.stop()
})

test('after a loss, the words stay in the key of the tab until a save of the merge answers', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostAt(5))
  const queryClient = new QueryClient()
  vi.mocked(getSession).mockReturnValue(new Promise(() => undefined))
  const saver = new DraftSaver(fromBase, queryClient)

  saver.edit(doc('base', 'my words'))
  saver.flush()
  await vi.waitFor(() => expect(getSession).toHaveBeenCalledOnce())

  expect(wordsInKeys()).toEqual([doc('base', 'my words')])
  expect(saver.getSnapshot().conflict).toBeNull()
  saver.stop()
})

test('after 3 losses in a row, the next read waits from 1 s, the wait doubles, and the page says that the words wait to save', async () => {
  vi.useFakeTimers()
  vi.spyOn(Math, 'random').mockReturnValue(0)
  // Five losses, then a win: with no wait, all six saves go at once, and the test fails and ends.
  const save = vi.mocked(saveRawDraft)
  for (let loss = 0; loss < 5; loss += 1) save.mockResolvedValueOnce(lostWithNoNumber())
  save.mockResolvedValue(wonAt(8))
  const saver = new DraftSaver(fromBase, clientAnswering(doc('base', 'newer words'), 7))

  saver.edit(doc('base', 'my words'))
  saver.flush()
  await vi.advanceTimersByTimeAsync(50)
  expect(saveRawDraft).toHaveBeenCalledTimes(3)
  expect(shownStatusOf(saver.getSnapshot()).kind).toBe('waitingForAnotherWriter')
  await vi.advanceTimersByTimeAsync(900)
  expect(saveRawDraft).toHaveBeenCalledTimes(3)
  await vi.advanceTimersByTimeAsync(100)
  expect(saveRawDraft).toHaveBeenCalledTimes(4)
  await vi.advanceTimersByTimeAsync(1900)
  expect(saveRawDraft).toHaveBeenCalledTimes(4)
  await vi.advanceTimersByTimeAsync(150)
  expect(saveRawDraft).toHaveBeenCalledTimes(5)

  const stamps = vi.mocked(saveRawDraft).mock.calls.map(([call]) => call.body.savedAt)
  expect(new Set(stamps).size).toBe(stamps.length)
  expect(wordsInKeys()).toEqual([doc('base', 'newer words', 'my words')])
  saver.stop()
  vi.useRealTimers()
})

test('a won save ends the waits, so a next loss reads at once', async () => {
  vi.useFakeTimers()
  vi.spyOn(Math, 'random').mockReturnValue(0)
  const save = vi.mocked(saveRawDraft)
  save.mockResolvedValueOnce(lostWithNoNumber()).mockResolvedValueOnce(lostWithNoNumber()).mockResolvedValueOnce(lostWithNoNumber())
  save.mockResolvedValueOnce(wonAt(8)).mockResolvedValueOnce(lostWithNoNumber()).mockResolvedValue(wonAt(9))
  const saver = new DraftSaver(fromBase, clientAnswering(doc('base', 'newer words'), 7))
  saver.subscribe(() => undefined)

  saver.edit(doc('base', 'my words'))
  saver.flush()
  await vi.advanceTimersByTimeAsync(1600)
  expect(save).toHaveBeenCalledTimes(4)
  expect(shownStatusOf(saver.getSnapshot()).kind).toBe('saved')

  saver.edit(doc('base', 'newer words', 'my words', 'and more'))
  saver.flush()
  await vi.advanceTimersByTimeAsync(50)
  expect(save).toHaveBeenCalledTimes(6)
  saver.stop()
  vi.useRealTimers()
})

test('a loss with no page merges the words and saves them, and a notice says that they joined the entry', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostAt(5))
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(6))
  const saver = new DraftSaver(fromBase, clientAnswering(doc('base', 'a chunk'), 5))
  saver.edit(doc('base', 'words of a stale tab'))
  saver.flush()

  await vi.waitFor(() => expect(saver.notice()).toMatchObject({ kind: 'joined', sessionId: 'session-1' }))
  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body.text).toBe(doc('base', 'a chunk', 'words of a stale tab'))
  saver.stop()
})

test('add my words after a Kept save left the Draft puts only the change of the person into the newest words', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(keptAt(2))
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(8))
  const queryClient = new QueryClient()
  vi.mocked(getSession).mockResolvedValueOnce(entryWithWords(doc('base', 'OTHERDEVICE'), 7)).mockResolvedValue(entryWithWords(doc('base', 'OTHERDEVICE', 'CHUNK'), 8))
  const saver = new DraftSaver(fromBase, queryClient)
  saver.subscribe(() => undefined)
  saver.edit(doc('base word1'))
  saver.flush()
  await vi.waitFor(() => expect(saver.getSnapshot().conflict).toBe('wordsMovedToHistory'))

  const merged = await saver.keepWords(doc('base word1'))

  expect(plainWordsOf(merged ?? '')).toBe('base word1\nOTHERDEVICE\nCHUNK')
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledTimes(2))
  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body).toMatchObject({ text: merged, baseRevision: 8 })
  saver.stop()
})

test('add my words changes nothing when the read fails, so the words stay on the page and the notice stays', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(keptAt(2))
  const queryClient = new QueryClient()
  const read = vi.mocked(getSession).mockResolvedValueOnce(entryWithWords('a chunk', 5))
  read.mockRejectedValue(new Error('Network Error'))
  const saver = new DraftSaver(target, queryClient)
  saver.subscribe(() => undefined)
  saver.edit('my words')
  saver.flush()
  await vi.waitFor(() => expect(saver.getSnapshot().conflict).toBe('wordsMovedToHistory'))

  await expect(saver.keepWords('my words')).resolves.toBeNull()

  expect(saver.getSnapshot()).toMatchObject({ conflict: 'wordsMovedToHistory', baseRevision: 1 })
  expect(saveRawDraft).toHaveBeenCalledOnce()
  saver.stop()
})

test('a replay of the create leaves the base, so a chunk in the row stays in the Draft', async () => {
  vi.mocked(addSession).mockResolvedValue({ ...entryWithWords('a chunk', 4), id: 'session-1' })
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = new DraftSaver({ ...target, sessionId: null, baseRevision: 0 }, new QueryClient())

  saver.edit('words of a tab with no row yet')
  saver.flush()

  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledOnce())
  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body.baseRevision).toBe(0)
  saver.stop()
})

test('a Kept number is not a base: the read decides the base, and the page says Saved only when the Draft holds the words', async () => {
  vi.mocked(saveRawDraft).mockResolvedValue(keptAt(2))
  const saver = new DraftSaver(target, clientAnswering('my words', 7))

  saver.edit('my words')
  saver.flush()
  await vi.waitFor(() => expect(saver.getSnapshot().status.kind).toBe('saved'))

  expect(saver.getSnapshot()).toMatchObject({ baseRevision: 7, conflict: null })
  saver.stop()
})

test('a Kept save whose words left the Draft tells the truth, and the base stays', async () => {
  vi.mocked(saveRawDraft).mockResolvedValue(keptAt(2))
  const saver = new DraftSaver(target, clientAnswering('newer words of another tab', 7))

  saver.edit('my words')
  saver.flush()
  await vi.waitFor(() => expect(saver.getSnapshot().conflict).toBe('wordsMovedToHistory'))

  expect(saver.getSnapshot().baseRevision).toBe(1)
  expect(shownStatusOf(saver.getSnapshot()).kind).toBe('savedInHistory')
  saver.stop()
})

test('a Lost save has no number in its reply, and the next save goes only after the read', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostWithNoNumber())
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const queryClient = new QueryClient()
  let answer: (session: SessionDto) => void = () => undefined
  vi.mocked(getSession).mockImplementation(() => new Promise((resolve) => { answer = resolve as typeof answer }))
  const saver = new DraftSaver(target, queryClient)
  saver.subscribe(() => undefined)

  saver.edit('my words')
  saver.flush()
  await vi.waitFor(() => expect(getSession).toHaveBeenCalledOnce())
  saver.edit('my words and more')
  saver.flush()
  await new Promise((resolve) => setTimeout(resolve, 20))
  expect(saveRawDraft).toHaveBeenCalledOnce()

  answer(entryWithWords('newer words', 7))
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledTimes(2))
  saver.stop()
})

test('a failed read after a loss sends no save and raises no notice, and the read goes again', async () => {
  vi.useFakeTimers()
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostWithNoNumber())
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(8))
  const queryClient = new QueryClient()
  // A read goes one more time after 1 s, as the query of a Session does, so a failed read is two failures.
  const read = vi.mocked(getSession).mockRejectedValueOnce(new Error('Network Error')).mockRejectedValueOnce(new Error('Network Error'))
  read.mockResolvedValue(entryWithWords(doc('base', 'newer words'), 7))
  const saver = new DraftSaver(fromBase, queryClient)

  saver.edit(doc('base', 'my words'))
  saver.flush()
  await vi.advanceTimersByTimeAsync(1010)
  expect(saveRawDraft).toHaveBeenCalledOnce()
  expect(saver.getSnapshot().conflict).toBeNull()
  expect(saver.getSnapshot().status.kind).toBe('waiting')

  await vi.advanceTimersByTimeAsync(3000)
  expect(read).toHaveBeenCalledTimes(3)
  expect(saveRawDraft).toHaveBeenCalledTimes(2)
  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body).toMatchObject({ text: doc('base', 'newer words', 'my words'), baseRevision: 7 })
  saver.stop()
  vi.useRealTimers()
})

test('a refused read after a loss is no refusal of the words, so the read goes again', async () => {
  vi.useFakeTimers()
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostWithNoNumber())
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(8))
  const queryClient = new QueryClient()
  const read = vi.mocked(getSession).mockRejectedValueOnce(new ProblemDetailsError({ type: 'about:blank', title: 'Not now.', status: 422 }))
  read.mockResolvedValue(entryWithWords(doc('base', 'newer words'), 7))
  const saver = new DraftSaver(fromBase, queryClient)

  saver.edit(doc('base', 'my words'))
  saver.flush()
  await vi.advanceTimersByTimeAsync(10)
  expect(saver.getSnapshot().status.kind).toBe('waiting')

  await vi.advanceTimersByTimeAsync(3000)
  expect(saveRawDraft).toHaveBeenCalledTimes(2)
  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body.baseRevision).toBe(7)
  saver.stop()
  vi.useRealTimers()
})

test('words that the Draft holds raise no notice and send no save, and the page takes the Draft', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostWithNoNumber())
  const saver = new DraftSaver(fromBase, clientAnswering(doc('a chunk', 'base', 'my words'), 7))
  const shown = vi.fn()
  saver.subscribeToNewWords(shown)
  saver.subscribe(() => undefined)

  saver.edit(doc('base', 'my words'))
  saver.flush()
  await vi.waitFor(() => expect(saver.getSnapshot().status.kind).toBe('saved'))

  expect(saver.getSnapshot()).toMatchObject({ conflict: null, baseRevision: 7 })
  expect(shown).toHaveBeenCalledWith(doc('a chunk', 'base', 'my words'), 'draftHoldsMore')
  expect(saveRawDraft).toHaveBeenCalledOnce()
  saver.stop()
})

test('words that the Draft holds with no page raise no notice of History', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostWithNoNumber()).mockResolvedValue(wonAt(8))
  const saver = new DraftSaver(fromBase, clientAnswering(doc('a chunk', 'base', 'my words'), 7))

  saver.edit(doc('base', 'my words'))
  saver.flush()
  await vi.waitFor(() => expect(saver.getSnapshot().status.kind).toBe('saved'))

  expect(saver.notice()).toBeNull()
  saver.stop()
})

test('a person who types during the read keeps each word: the merge takes the newest typing', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostWithNoNumber())
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const queryClient = new QueryClient()
  let answer: (session: SessionDto) => void = () => undefined
  vi.mocked(getSession).mockImplementation(() => new Promise((resolve) => { answer = resolve as typeof answer }))
  const saver = new DraftSaver(fromBase, queryClient)
  const shown = vi.fn()
  saver.subscribeToNewWords(shown)

  saver.edit(doc('base', 'my words'))
  saver.flush()
  await vi.waitFor(() => expect(getSession).toHaveBeenCalledOnce())
  saver.edit(doc('base', 'my words and a key'))
  answer(entryWithWords(doc('base', 'a chunk'), 7))
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledTimes(2))

  const merged = doc('base', 'a chunk', 'my words and a key')
  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body).toMatchObject({ text: merged, baseRevision: 7 })
  expect(shown).toHaveBeenCalledWith(merged, 'mergedIntoNewest')
  saver.stop()
})

test('a Kept state keeps its notice after a reload, and the words open on the page', async () => {
  vi.mocked(saveRawDraft).mockResolvedValue(keptAt(2))
  const before = new DraftSaver(target, clientAnswering('a chunk', 7))
  before.edit('my words')
  before.flush()
  await vi.waitFor(() => expect(before.getSnapshot().conflict).toBe('wordsMovedToHistory'))
  const [kept] = readOutbox(owner)
  expect(kept?.entry).toMatchObject({ change: null, wordsInHistory: 'my words', baseRevision: 1 })
  before.stop()
  // The tab closes, and the next tab takes its key.
  closeEntryLocks()
  removeEachKey()
  storedByAnotherTab(kept?.entry ?? entryWith('no key'))

  const after = new DraftSaver({ ...target, baseRevision: 1 }, new QueryClient())

  expect(after.getSnapshot().conflict).toBe('wordsMovedToHistory')
  expect(after.wordsToOpen()).toBe('my words')
  expect(after.notice()).toMatchObject({ kind: 'inHistory', words: 'my words' })
  after.dismissConflict()
  expect(readOutbox(owner)).toEqual([])
  after.stop()
})

test('a notice of History offers no discard and no word of a sign-out, because the Server holds the words', async () => {
  vi.mocked(saveRawDraft).mockResolvedValue(keptAt(2))
  const saver = new DraftSaver(target, clientAnswering('a chunk', 7))
  saver.edit('my words')
  saver.flush()
  await vi.waitFor(() => expect(saver.getSnapshot().conflict).toBe('wordsMovedToHistory'))

  expect(unsentWordsOnThisDevice(owner, []).map(({ words }) => words)).not.toContain('my words')
  saver.stop()
  removeNoticesOfWordsInHistory(owner)
  expect(readOutbox(owner)).toEqual([])
})

test('words of a tab that closed offline return with a notice when they reach the Draft with no page', async () => {
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(2))
  storedByAnotherTab(entryWith('words of a closed tab'))

  const saver = new DraftSaver(target, new QueryClient())

  await vi.waitFor(() => expect(saver.notice()).toMatchObject({ kind: 'joined', sessionId: 'session-1' }))
  saver.stop()
})

test('words of a tab that closed raise no notice when an open page shows them', async () => {
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(2))
  storedByAnotherTab(entryWith('words of a closed tab'))

  const saver = new DraftSaver(target, new QueryClient())
  const leavePage = saver.subscribe(() => undefined)

  await vi.waitFor(() => expect(saver.getSnapshot().status.kind).toBe('saved'))
  expect(saver.notice()).toBeNull()
  leavePage()
  expect(saver.notice()).toBeNull()
  saver.stop()
})

test('held words whose save loses go into the newest Draft by a merge, and the notice says that they joined the entry', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostWithNoNumber())
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(8))
  storedByAnotherTab(entryWith('', { change: null, held: 'words of a hold' }))

  const saver = new DraftSaver(target, clientAnswering('other words of another hold', 7))

  await vi.waitFor(() => expect(saver.notice()).toMatchObject({ kind: 'joined' }))
  expect(plainWordsOf(vi.mocked(saveRawDraft).mock.lastCall?.[0].body.text ?? '')).toContain('words of a hold')
  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body.baseRevision).toBe(7)
  saver.stop()
})

test('a block that the entry already holds does not show twice when a hold joins it', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  saver.holdInOutbox(doc('held words'))

  expect(plainWordsOf(saver.joinHoldInto(doc('words of the entry', 'held words')))).toBe('words of the entry\nheld words')
  saver.stop()
})

test('a read after a save stops an older read that still runs, so it does not take the older answer', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostWithNoNumber()).mockResolvedValue(wonAt(8))
  const queryClient = new QueryClient()
  const order: string[] = []
  vi.spyOn(queryClient, 'cancelQueries').mockImplementation(() => {
    order.push('cancel')
    return Promise.resolve()
  })
  vi.mocked(getSession).mockImplementation(() => {
    order.push('read')
    return Promise.resolve(entryWithWords('newer words', 7))
  })
  const saver = new DraftSaver(target, queryClient)

  saver.edit('my words')
  saver.flush()
  await vi.waitFor(() => expect(order).toContain('read'))

  expect(order.slice(0, 2)).toEqual(['cancel', 'read'])
  saver.stop()
})

test('a read after a save takes the answer of the server, also when another read stops it, and not the older words in the cache', async () => {
  vi.mocked(saveRawDraft).mockResolvedValue(keptAt(2))
  const queryClient = new QueryClient()
  queryClient.setQueryData(SessionKeys.detail('session-1'), entryWithWords('', 0))
  let answer: (session: SessionDto) => void = () => undefined
  vi.mocked(getSession).mockImplementation(() => new Promise((resolve) => { answer = resolve as typeof answer }))
  const saver = new DraftSaver(target, queryClient)

  saver.edit('my words')
  saver.flush()
  await vi.waitFor(() => expect(getSession).toHaveBeenCalledOnce())
  // A poll or the read of another saver of this tab stops each read of the Session in the cache.
  await queryClient.cancelQueries()
  answer(entryWithWords('my words', 7))

  await vi.waitFor(() => expect(saver.getSnapshot().status.kind).toBe('saved'))
  expect(saver.getSnapshot()).toMatchObject({ baseRevision: 7, conflict: null })
  saver.stop()
})

test('a Kept save whose Draft holds more takes the Draft, also when the person typed and then deleted the typing, so no word of another device goes out', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(keptAt(2)).mockResolvedValue(wonAt(8))
  let answer: (session: SessionDto) => void = () => undefined
  vi.mocked(getSession).mockImplementation(() => new Promise((resolve) => { answer = resolve as typeof answer }))
  const saver = new DraftSaver(target, new QueryClient())

  saver.edit('my words')
  saver.flush()
  await vi.waitFor(() => expect(getSession).toHaveBeenCalledOnce())
  saver.edit('my words and more')
  saver.edit('my words')
  answer(entryWithWords('my words, words of another device', 7))

  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledTimes(2))
  const body = vi.mocked(saveRawDraft).mock.lastCall?.[0].body
  expect(plainWordsOf(body?.text ?? '')).toContain('words of another device')
  expect(body?.baseRevision).toBe(7)
  saver.stop()
})

test.each([
  [1, 0, 0],
  [2, 1, 0],
  [3, 0, 1000],
  [3, 1, 1500],
  [4, 0, 2000],
  [7, 0.5, 20_000],
  [8, 0, 30_000],
  [40, 1, 45_000],
])('after %i losses in a row with a random part of %f, the wait is %i ms', (lostInARow, jitter, ms) => {
  expect(waitAfterLosses(lostInARow, jitter)).toBe(ms)
})
