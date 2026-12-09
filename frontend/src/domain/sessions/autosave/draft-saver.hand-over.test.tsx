import { QueryClient } from '@tanstack/react-query'
import { afterEach, expect, test, vi } from 'vitest'

import { addSession } from '@/api/generated/sessions/clients/add-session'
import { getRawRevision } from '@/api/generated/sessions/clients/get-raw-revision'
import { getSession } from '@/api/generated/sessions/clients/get-session'
import { saveRawDraft } from '@/api/generated/sessions/clients/save-raw-draft'
import { ProblemDetailsError } from '@/lib/problem-details'
import { aSaver, clientAnswering, doc, entryWith, fromBase, lostAt, markOfAnotherTab, owner, removeEachKey, storedByAnotherTab, target, wonAt, wordsInKeys } from '@/test/draft-saver'

import { DraftSaver } from './draft-saver'
import { shownStatusOf } from './draft-state'
import { closeEntryLocks } from './entry-lock'
import { readOutbox } from './outbox'
import { thisTab } from './tab-keys'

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

test('a discarded word does not go out from a tab that wakes, and the page says that the words are only there', async () => {
  vi.useFakeTimers()
  vi.mocked(saveRawDraft).mockRejectedValueOnce(new Error('Network Error'))
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(2))
  const saver = new DraftSaver(target, clientAnswering('the Draft', 1))
  saver.subscribe(() => undefined)
  saver.edit('a word that another tab discards')
  saver.flush()
  await vi.advanceTimersByTimeAsync(10)

  removeEachKey()
  await vi.advanceTimersByTimeAsync(3000)

  expect(saveRawDraft).toHaveBeenCalledOnce()
  expect(saver.getSnapshot().conflict).toBe('discardedInAnotherTab')
  expect(shownStatusOf(saver.getSnapshot()).kind).toBe('idle')
  expect(readOutbox(owner)).toEqual([])
  saver.stop()
  vi.useRealTimers()
})

test('with no page, a discarded word goes with no notice', async () => {
  vi.useFakeTimers()
  vi.mocked(saveRawDraft).mockRejectedValueOnce(new Error('Network Error'))
  const saver = new DraftSaver(target, clientAnswering('the Draft', 1))
  saver.edit('a word that another tab discards')
  saver.flush()
  await vi.advanceTimersByTimeAsync(10)

  removeEachKey()
  await vi.advanceTimersByTimeAsync(3000)

  expect(saveRawDraft).toHaveBeenCalledOnce()
  expect(saver.notice()).toBeNull()
  saver.stop()
  vi.useRealTimers()
})

test('a tab that wakes does not save later words of a key that is gone', async () => {
  vi.useFakeTimers()
  vi.mocked(saveRawDraft).mockRejectedValueOnce(new Error('Network Error'))
  const saver = new DraftSaver(target, clientAnswering('the Draft', 1))
  saver.subscribe(() => undefined)
  saver.edit('first words')
  saver.flush()
  await vi.advanceTimersByTimeAsync(10)
  saver.edit('first words and more')

  removeEachKey()
  await vi.advanceTimersByTimeAsync(10_000)

  expect(saveRawDraft).toHaveBeenCalledOnce()
  expect(readOutbox(owner)).toEqual([])
  expect(saver.getSnapshot().conflict).toBe('discardedInAnotherTab')
  saver.stop()
  vi.useRealTimers()
})

test('a tab that wakes on an entry that is gone says that the words may be only on the page, and no new entry is promised', async () => {
  vi.useFakeTimers()
  vi.mocked(saveRawDraft).mockRejectedValueOnce(new Error('Network Error'))
  const queryClient = new QueryClient()
  vi.mocked(getSession).mockRejectedValue(new ProblemDetailsError({ type: 'about:blank', title: 'Gone', status: 404 }))
  const saver = new DraftSaver(target, queryClient)
  saver.subscribe(() => undefined)
  saver.edit('my words')
  saver.flush()
  await vi.advanceTimersByTimeAsync(10)

  removeEachKey()
  await vi.advanceTimersByTimeAsync(10_000)

  expect(saver.getSnapshot()).toMatchObject({ movedFromDeletedEntry: false, conflict: 'discardedInAnotherTab' })
  expect(addSession).not.toHaveBeenCalled()
  saver.stop()
  vi.useRealTimers()
})

test('with no entry yet, both answers of a wake end the notice: mine saves the words, and newest empties the page', async () => {
  vi.useFakeTimers()
  vi.mocked(addSession).mockRejectedValueOnce(new Error('Network Error'))
  const newTarget = { ...target, sessionId: null, baseRevision: 0 }
  const queryClient = new QueryClient()
  const one = new DraftSaver(newTarget, queryClient)
  one.subscribe(() => undefined)
  one.edit('my words')
  one.flush()
  await vi.advanceTimersByTimeAsync(10)
  removeEachKey()
  await vi.advanceTimersByTimeAsync(10_000)
  expect(one.getSnapshot().conflict).toBe('discardedInAnotherTab')

  await expect(one.takeNewestWords()).resolves.toBe('')
  expect(one.getSnapshot().conflict).toBeNull()
  one.stop()

  vi.mocked(addSession).mockRejectedValueOnce(new Error('Network Error'))
  const two = new DraftSaver({ ...newTarget, clientSessionId: 'another-entry' }, queryClient)
  two.subscribe(() => undefined)
  two.edit('my words')
  two.flush()
  await vi.advanceTimersByTimeAsync(10)
  removeEachKey()
  await vi.advanceTimersByTimeAsync(10_000)
  vi.mocked(addSession).mockReturnValue(new Promise(() => undefined))
  const calls = vi.mocked(addSession).mock.calls.length

  await expect(two.keepWords('my words')).resolves.toBe('my words')
  await vi.advanceTimersByTimeAsync(10)

  expect(two.getSnapshot().conflict).toBeNull()
  expect(vi.mocked(addSession).mock.calls.length).toBeGreaterThan(calls)
  two.stop()
  vi.useRealTimers()
})

test('a tab that wakes after another tab saved its key raises no notice', async () => {
  vi.useFakeTimers()
  vi.mocked(saveRawDraft).mockRejectedValueOnce(new Error('Network Error'))
  const saver = new DraftSaver(target, clientAnswering('words that went', 5))
  saver.subscribe(() => undefined)
  saver.edit('words that went')
  saver.flush()
  await vi.advanceTimersByTimeAsync(10)

  removeEachKey()
  await vi.advanceTimersByTimeAsync(3000)

  expect(saver.getSnapshot()).toMatchObject({ conflict: null, baseRevision: 5 })
  saver.stop()
  vi.useRealTimers()
})

test('a key typed after the wake goes out as new text, which the page shows', async () => {
  vi.useFakeTimers()
  vi.mocked(saveRawDraft).mockRejectedValueOnce(new Error('Network Error'))
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(2))
  const saver = new DraftSaver(target, clientAnswering('the Draft', 1))
  saver.edit('a word')
  saver.flush()
  await vi.advanceTimersByTimeAsync(10)

  removeEachKey()
  saver.edit('a word and a key')
  await vi.advanceTimersByTimeAsync(4000)

  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body.text).toBe('a word and a key')
  saver.stop()
  vi.useRealTimers()
})

test('a tab that takes an entry after a crash sends the change in flight first with its own stamp, and then the newest change, from the base of that tab', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(wonAt(2)).mockResolvedValue(wonAt(3))
  const sent = { value: doc('base', 'sent words'), savedAt: '2026-11-06T15:31:00.000Z' }
  storedByAnotherTab(entryWith('', { baseText: doc('base'), sent, change: { value: doc('base', 'sent words and more'), savedAt: '2026-11-06T15:32:00.000Z' } }))

  const saver = new DraftSaver(target, new QueryClient())
  saver.subscribe(() => undefined)
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledTimes(2))

  const [first, second] = vi.mocked(saveRawDraft).mock.calls.map(([call]) => call.body)
  expect(first).toMatchObject({ text: sent.value, savedAt: sent.savedAt, baseRevision: 1 })
  expect(second).toMatchObject({ text: doc('base', 'sent words and more'), baseRevision: 2 })
  expect(saver.getSnapshot().editing).toBe('here')
  saver.stop()
})

test('a tab that takes an entry after a crash merges a loss from the base of that tab', async () => {
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostAt(5)).mockResolvedValue(wonAt(6))
  storedByAnotherTab(entryWith('', { baseText: doc('base'), change: { value: doc('base', 'words of a closed tab'), savedAt: '2026-11-06T15:31:00.000Z' } }))

  const saver = new DraftSaver(target, clientAnswering(doc('base', 'a chunk'), 5))
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledTimes(2))

  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body).toMatchObject({ text: doc('base', 'a chunk', 'words of a closed tab'), baseRevision: 5 })
  saver.stop()
})

test('a key of an older version with no base text reads Revision baseRevision before its first save, and a loss merges from that text', async () => {
  vi.mocked(getRawRevision).mockResolvedValue({ number: 1, savedAt: '2026-11-06T15:30:30+00:00', text: doc('base') })
  vi.mocked(saveRawDraft).mockResolvedValueOnce(lostAt(5)).mockResolvedValue(wonAt(6))
  localStorage.setItem(`recall.unsent.${owner}.another-tab.1`, JSON.stringify({ ...entryWith(doc('words of an older version')), baseText: undefined }))

  const saver = new DraftSaver(target, clientAnswering(doc('base', 'a chunk'), 5))
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledTimes(2))

  expect(getRawRevision).toHaveBeenCalledWith(expect.objectContaining({ path: { id: 'session-1', number: 1 } }))
  expect(vi.mocked(getRawRevision).mock.invocationCallOrder[0]).toBeLessThan(vi.mocked(saveRawDraft).mock.invocationCallOrder[0])
  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body).toMatchObject({ text: doc('words of an older version', 'a chunk'), baseRevision: 5 })
  saver.stop()
})

test('a key with no base text whose Revision read fails keeps its words in the key and sends nothing', async () => {
  vi.mocked(getRawRevision).mockRejectedValue(new TypeError('Failed to fetch'))
  localStorage.setItem(`recall.unsent.${owner}.another-tab.1`, JSON.stringify({ ...entryWith('words of an older version'), baseText: undefined }))

  const saver = new DraftSaver(target, new QueryClient())
  await vi.waitFor(() => expect(getRawRevision).toHaveBeenCalled())

  expect(saveRawDraft).not.toHaveBeenCalled()
  expect(wordsInKeys()).toEqual(['words of an older version'])
  expect(saver.getSnapshot().status.kind).not.toBe('saved')
  saver.stop()
})

test('a tab that took an entry before its read answered reads the Draft before its first save', async () => {
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(6))
  const read = clientAnswering(doc('base', 'a chunk'), 5)
  storedByAnotherTab(entryWith('', { baseText: doc('base'), readsFirst: true, change: { value: doc('base', 'my words'), savedAt: '2026-11-06T15:31:00.000Z' } }))

  const saver = new DraftSaver(target, read)
  saver.flush()
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledOnce())

  expect(getSession).toHaveBeenCalled()
  expect(vi.mocked(saveRawDraft).mock.lastCall?.[0].body).toMatchObject({ text: doc('base', 'a chunk', 'my words'), baseRevision: 5 })
  saver.stop()
})

test('a tab that loses the entry hands over its words, its base, and its key, and then writes and sends nothing', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = new DraftSaver(fromBase, new QueryClient())
  saver.edit(doc('base', 'my words'))
  const [{ storageKey } = { storageKey: '' }] = readOutbox(owner)

  const handed = saver.handOver()
  saver.edit(doc('base', 'my words after the loss'))
  saver.flush()

  expect(handed).toMatchObject({ storageKey, entry: { baseText: fromBase.baseText, change: { value: doc('base', 'my words') } } })
  expect(wordsInKeys()).toEqual([doc('base', 'my words')])
  expect(saveRawDraft).not.toHaveBeenCalled()
  expect(saver.getSnapshot().editing).toBe('elsewhere')
  saver.stop()
})

test('a tab sees the mark of another tab before it writes, so it goes read-only and keeps no new word', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  const shown = vi.fn()
  saver.subscribe(shown)
  saver.edit('my words')

  markOfAnotherTab()
  saver.edit('my words and a key of a stale tab')

  expect(wordsInKeys()).toEqual(['my words'])
  expect(saver.getSnapshot().editing).toBe('elsewhere')
  expect(shown).toHaveBeenCalled()
  saver.stop()
})

test('a page that waits for the entry shows the words that the tab that edits holds in its key', () => {
  markOfAnotherTab()
  storedByAnotherTab(entryWith('words of the tab that edits'))

  const saver = aSaver()

  expect(saver.getSnapshot()).toMatchObject({ editing: 'elsewhere', wordsOfTheEditor: 'words of the tab that edits' })
  saver.edit('a key in a read-only page')
  expect(wordsInKeys()).toEqual(['words of the tab that edits'])
  saver.stop()
})

test('a page that handed its key over shows the words in that key, as the words of the tab that edits now', () => {
  markOfAnotherTab()
  // A taker with no room keeps the handed key, so the key still has the name of this tab.
  localStorage.setItem(`recall.unsent.${owner}.${thisTab}.99`, JSON.stringify(entryWith('words the other tab took')))

  const saver = aSaver()

  expect(saver.getSnapshot()).toMatchObject({ editing: 'elsewhere', wordsOfTheEditor: 'words the other tab took' })
  saver.stop()
})

test('words that came in a hand-over go on from their own key, and a late copy of the same state goes once', async () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  const entry = entryWith('handed words', { stateId: 'another-tab.3' })
  const handed = { from: 'another-tab', drafts: [{ storageKey: null, entry }] }

  saver.takeOver(handed)
  saver.takeLateHandOver(handed)
  saver.flush()
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledOnce())

  expect(saver.unsettledText()).toBe('handed words')
  expect(wordsInKeys()).toEqual(['handed words'])
  await new Promise((resolve) => setTimeout(resolve, 20))
  expect(saveRawDraft).toHaveBeenCalledOnce()
  saver.stop()
})

test('a take that brings the same state twice, as a tab that forwards words that the giver also kept, saves it once', async () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  const entry = entryWith('handed words', { stateId: 'another-tab.3' })

  saver.takeOver({ from: 'another-tab', drafts: [{ storageKey: null, entry }, { storageKey: null, entry }] })
  saver.flush()
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledOnce())

  expect(wordsInKeys()).toEqual(['handed words'])
  await new Promise((resolve) => setTimeout(resolve, 20))
  expect(saveRawDraft).toHaveBeenCalledOnce()
  saver.stop()
})

test('a late hand-over of words that this tab does not hold goes with its own base beside the page', async () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  saver.edit('words of this tab')
  const late = entryWith('words of a frozen tab', { stateId: 'another-tab.7', baseText: doc('base'), baseRevision: 3 })

  saver.takeLateHandOver({ from: 'another-tab', drafts: [{ storageKey: null, entry: late }] })
  saver.flush()
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledTimes(2))

  const bodies = vi.mocked(saveRawDraft).mock.calls.map(([call]) => call.body)
  expect(bodies).toEqual(expect.arrayContaining([expect.objectContaining({ text: 'words of a frozen tab', baseRevision: 3 }), expect.objectContaining({ text: 'words of this tab' })]))
  expect([...wordsInKeys()].sort()).toEqual(['words of a frozen tab', 'words of this tab'])
  saver.stop()
})
