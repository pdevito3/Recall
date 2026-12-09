import { QueryClient } from '@tanstack/react-query'
import { afterEach, expect, test, vi } from 'vitest'

import { addSession } from '@/api/generated/sessions/clients/add-session'
import { getSession } from '@/api/generated/sessions/clients/get-session'
import { saveCleanedDraft } from '@/api/generated/sessions/clients/save-cleaned-draft'
import { saveRawDraft } from '@/api/generated/sessions/clients/save-raw-draft'
import { ProblemDetailsError } from '@/lib/problem-details'
import { aSaver, clientAnswering, entryWith, entryWithWords, fullQuota, fullStorage, keptAt, owner, storedByAnotherTab, target, wonAt, wordsInKeys } from '@/test/draft-saver'

import { plainWordsOf } from '../editor/content'
import { DraftSaver, draftSaverFor } from './draft-saver'
import { closeEntryLocks } from './entry-lock'
import { readOutbox } from './outbox'
import { draftNotices } from './tab-savers'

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

test('a discarded saver writes no words back to storage', () => {
  const saver = aSaver()

  saver.discard()
  saver.edit('words of a discard')

  expect(readOutbox(owner)).toEqual([])
})

test('a stopped saver keeps its words in storage', () => {
  const saver = aSaver()

  saver.stop()
  saver.edit('words at a logout')

  expect(wordsInKeys()).toEqual(['words at a logout'])
})

test('the end of a delete does not undo a stop, so a late 404 makes no new entry', async () => {
  let answer: (error: Error) => void = () => undefined
  vi.mocked(saveRawDraft).mockImplementation(() => new Promise((_, reject) => { answer = reject }))
  const saver = aSaver()
  saver.edit('words of a deleted entry')
  saver.flush()
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledOnce())

  saver.stop()
  saver.noteDelete(false)
  answer(new ProblemDetailsError({ type: 'about:blank', title: 'Gone', status: 404 }))
  await new Promise((resolve) => setTimeout(resolve))

  expect(addSession).not.toHaveBeenCalled()
  expect(saver.getSnapshot().movedFromDeletedEntry).toBe(false)
})

test('each write of a saver gets a new key, and only one key stays', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()

  saver.edit('first')
  const [{ storageKey: firstKey } = { storageKey: '' }] = readOutbox(owner)
  saver.edit('first and more')
  const stored = readOutbox(owner)

  expect(stored.map(({ entry }) => entry.change?.value)).toEqual(['first and more'])
  expect(stored[0]?.storageKey).not.toBe(firstKey)
  saver.stop()
})

test('a discard removes only the words of its saver, also on the same draft', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const shown = aSaver()
  const other = aSaver()
  shown.edit('words that a notice showed')
  other.edit('words that no notice showed')

  shown.discard()

  expect(wordsInKeys()).toEqual(['words that no notice showed'])
  other.stop()
})

test('a saver that takes the text of a tab that left removes the key of that tab in the same write', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const stored = storedByAnotherTab(entryWith('words of a closed tab'))

  const saver = new DraftSaver(target, new QueryClient())

  expect(localStorage.getItem(stored.storageKey)).toBeNull()
  expect(wordsInKeys()).toEqual(['words of a closed tab'])
  saver.stop()
})

test('a taken text on a full storage stays in the key of the tab that left', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  storedByAnotherTab(entryWith('words of a closed tab'))
  const setItem = vi.spyOn(Storage.prototype, 'setItem')
  setItem.mockImplementationOnce(() => {
    throw new DOMException('full', 'QuotaExceededError')
  })

  const saver = new DraftSaver(target, new QueryClient())

  expect(wordsInKeys()).toEqual(['words of a closed tab'])
  saver.stop()
})

test('one write moves held words to the queue, so no moment has them in two places or in none', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  saver.holdInOutbox('held words')
  expect(readOutbox(owner)[0]?.entry).toMatchObject({ change: null, held: 'held words' })

  const joined = saver.joinHoldInto('words on the server')

  expect(saver.wordsInHold()).toBeNull()
  expect(readOutbox(owner)).toHaveLength(1)
  expect(readOutbox(owner)[0]?.entry).toMatchObject({ held: null, change: { value: joined } })
  saver.stop()
})

test('a key on another page during a hold leaves the held words in the same key', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()

  saver.holdInOutbox('held words')
  saver.edit('a key on the entry page')

  expect(readOutbox(owner)).toHaveLength(1)
  expect(readOutbox(owner)[0]?.entry).toMatchObject({ held: 'held words', change: { value: 'a key on the entry page' } })
  saver.stop()
})

test('a join with no page puts the held words after the newest words of the person, and tells an open page', async () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = new DraftSaver(target, clientAnswering('words on the server'))
  const shown = vi.fn()
  saver.subscribeToNewWords(shown)
  saver.holdInOutbox('held words')
  saver.edit('a key on the entry page')

  await saver.joinHoldWithNoPage()

  const joined = readOutbox(owner)[0]?.entry.change?.value ?? ''
  expect(joined).toContain('a key on the entry page')
  expect(joined).toContain('held words')
  expect(shown).toHaveBeenCalledWith(joined, 'heldWordsJoined')
  expect(saver.notice()).toBeNull()
  saver.stop()
})

test('words that return at a later sign-in and join an entry with no page raise a notice', async () => {
  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(2))
  storedByAnotherTab(entryWith('', { change: null, held: 'words of an earlier sign-in' }))

  const saver = new DraftSaver(target, clientAnswering('words on the server'))

  await vi.waitFor(() => expect(saver.notice()).toMatchObject({ kind: 'joined', sessionId: 'session-1' }))
  expect(plainWordsOf(vi.mocked(saveRawDraft).mock.lastCall?.[0].body.text ?? '')).toContain('words of an earlier sign-in')
  saver.dismissJoinNotice()
  expect(saver.notice()).toBeNull()
  saver.stop()
})

test('a full storage tells the person at once that the words are only in this page, and a later write ends the notice', () => {
  const setItem = fullStorage()
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  saver.subscribe(() => undefined)

  saver.edit('words with no room')

  expect(saver.notice()).toMatchObject({ kind: 'onlyInMemory', words: 'words with no room', reason: null })
  expect(saver.isHoldingWordsOnlyInMemory()).toBe(true)

  setItem.mockRestore()
  saver.edit('words with room')

  expect(saver.notice()).toBeNull()
  saver.stop()
})

test('a Kept save whose words left the Draft, on a full storage, shows the words in History, and no notice with no words', async () => {
  fullStorage()
  vi.mocked(saveRawDraft).mockResolvedValue(keptAt(2))
  const queryClient = new QueryClient()
  vi.mocked(getSession).mockResolvedValue(entryWithWords('newer words', 7))
  const saver = new DraftSaver(target, queryClient)

  saver.edit('my words')
  saver.flush()

  await vi.waitFor(() => expect(saver.notice()).toMatchObject({ kind: 'inHistory', words: 'my words' }))
  saver.stop()
})

test('with no room for two copies, a longer text replaces the older key', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  saver.edit('words')
  const setItem = vi.spyOn(Storage.prototype, 'setItem')
  setItem.mockImplementationOnce(() => {
    throw new DOMException('full', 'QuotaExceededError')
  })

  saver.edit('words and more')

  expect(wordsInKeys()).toEqual(['words and more'])
  expect(saver.isHoldingWordsOnlyInMemory()).toBe(false)
  saver.stop()
})

test('with no room at all, the older key goes, so no tab sends its older words again, and the person sees a notice', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  saver.edit('words')
  const real = Storage.prototype.setItem
  const setItem = vi.spyOn(Storage.prototype, 'setItem')
  setItem.mockImplementationOnce(() => {
    throw new DOMException('full', 'QuotaExceededError')
  })
  setItem.mockImplementationOnce(() => {
    throw new DOMException('full', 'QuotaExceededError')
  })
  setItem.mockImplementationOnce(function (this: Storage, name, value) {
    real.call(this, name, value)
  })

  saver.edit('words and more')

  expect(wordsInKeys()).toEqual([])
  expect(saver.isHoldingWordsOnlyInMemory()).toBe(true)
  expect(saver.notice()).toMatchObject({ kind: 'onlyInMemory', words: 'words and more' })
  saver.stop()
})

test('with no room, a write that changes no words keeps the key, so the words stay in storage', async () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  saver.edit('words')
  const real = Storage.prototype.setItem
  const setItem = vi.spyOn(Storage.prototype, 'setItem')
  const full = () => {
    throw new DOMException('full', 'QuotaExceededError')
  }
  // The new key and the key in place of the older key find no room, and the older key goes back.
  setItem.mockImplementationOnce(full).mockImplementationOnce(full).mockImplementationOnce(function (this: Storage, name, value) {
    real.call(this, name, value)
  })

  // The send changes only the change in flight, and no words.
  saver.flush()
  await vi.waitFor(() => expect(saveRawDraft).toHaveBeenCalledOnce())

  expect(wordsInKeys()).toEqual(['words'])
  expect(saver.isHoldingWordsOnlyInMemory()).toBe(false)
  saver.stop()
})

test('a take of the key of another tab keeps that key when the first write finds no room, so the words stay in storage', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  const entry = entryWith('handed words', { stateId: 'another-tab.3' })
  const { storageKey } = storedByAnotherTab(entry)
  const real = Storage.prototype.setItem
  // Storage is full: a new key finds no room, and only the handed key fits back in its own room.
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (this: Storage, name, value) {
    if (name !== storageKey) throw new DOMException('full', 'QuotaExceededError')
    real.call(this, name, value)
  })

  saver.takeOver({ from: 'another-tab', drafts: [{ storageKey, entry }] })

  expect(wordsInKeys()).toEqual(['handed words'])
  expect(saver.isHoldingWordsOnlyInMemory()).toBe(false)
  saver.stop()
})

test('a hand-over of words of a channel with no saver here goes with its own channel and base, so no word of it is lost', async () => {
  vi.mocked(saveCleanedDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  const cleaned = entryWith('cleaned words', { key: 'client-session.cleaned', channel: 'cleaned', stateId: 'another-tab.4', baseRevision: 2 })

  expect(saver.takeDraftsOfNoParty([{ storageKey: null, entry: cleaned }])).toEqual(['another-tab.4'])

  await vi.waitFor(() => expect(saveCleanedDraft).toHaveBeenCalledOnce())
  expect(vi.mocked(saveCleanedDraft).mock.calls[0]?.[0].body).toMatchObject({ text: 'cleaned words', baseRevision: 2 })
  expect(saveRawDraft).not.toHaveBeenCalled()
  expect(readOutbox(owner).map(({ entry }) => entry.channel)).toEqual(['cleaned'])
  saver.stop()
})

test('a restore that finds no room leaves the words in the page, with the notice', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  saver.edit('words')
  fullStorage()

  expect(() => saver.edit('words and more')).not.toThrow()

  expect(saver.notice()).toMatchObject({ kind: 'onlyInMemory', words: 'words and more' })
  saver.stop()
})

test('a stopped saver no longer warns of a loss, because the person chose', () => {
  fullStorage()
  const saver = aSaver()
  saver.edit('words with no room')

  saver.stop()

  expect(saver.isHoldingWordsOnlyInMemory()).toBe(false)
})

test('a save that waits with no page open has a notice until it succeeds', async () => {
  vi.useFakeTimers()
  vi.mocked(saveRawDraft).mockRejectedValue(new Error('Network Error'))
  const saver = aSaver()

  saver.edit('words after Done')
  saver.flush()
  await vi.advanceTimersByTimeAsync(10)

  expect(saver.notice()).toMatchObject({ kind: 'waiting', words: 'words after Done' })
  const stop = saver.subscribe(() => undefined)
  expect(saver.notice()).toBeNull()
  stop()
  expect(saver.notice()).toMatchObject({ kind: 'waiting' })

  vi.mocked(saveRawDraft).mockResolvedValue(wonAt(2))
  await vi.advanceTimersByTimeAsync(40_000)

  expect(saver.notice()).toBeNull()
  saver.stop()
  vi.useRealTimers()
})

test('the notice has the newest held words at once, and also the words of the queue', () => {
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = draftSaverFor(target, new QueryClient())
  saver.takeHold()
  const setItem = fullStorage()

  saver.holdInOutbox('first')
  saver.holdInOutbox('first and more')
  expect(draftNotices()[0]).toMatchObject({ kind: 'onlyInMemory', words: 'first and more' })

  saver.edit('a key on another page')
  const [notice] = draftNotices()
  const words = notice?.kind === 'onlyInMemory' ? plainWordsOf(notice.words) : ''
  expect(words).toContain('first and more')
  expect(words).toContain('a key on another page')

  setItem.mockRestore()
  saver.discard()
})

test('an open page offers no discard of its words, because the page would stop saving', () => {
  fullStorage()
  vi.mocked(saveRawDraft).mockReturnValue(new Promise(() => undefined))
  const saver = aSaver()
  saver.edit('words with no room')

  expect(saver.notice()).toMatchObject({ kind: 'onlyInMemory', canDiscard: true })
  const stop = saver.subscribe(() => undefined)
  expect(saver.notice()).toMatchObject({ kind: 'onlyInMemory', canDiscard: false })
  stop()
  saver.stop()
})

test('a move to a new entry on a full storage removes the key of the old entry, and the person sees that the words are only on this page', async () => {
  storedByAnotherTab(entryWith('saved words'))
  fullQuota()
  vi.mocked(saveRawDraft).mockRejectedValueOnce(new ProblemDetailsError({ type: 'about:blank', title: 'Gone', status: 404 }))
  vi.mocked(addSession).mockReturnValue(new Promise(() => undefined))

  const saver = new DraftSaver(target, new QueryClient())
  saver.flush()
  await vi.waitFor(() => expect(saver.getSnapshot().movedFromDeletedEntry).toBe(true))

  expect(wordsInKeys()).toEqual([])
  expect(saver.isHoldingWordsOnlyInMemory()).toBe(true)
  // The move put the saver in the list of this tab, so the next test must not see it.
  saver.discard()
})

test('after a move on a full storage, a next write replaces the old copy, and a discard removes it', async () => {
  storedByAnotherTab(entryWith('saved words'))
  const setItem = fullQuota()
  vi.mocked(saveRawDraft).mockRejectedValueOnce(new ProblemDetailsError({ type: 'about:blank', title: 'Gone', status: 404 }))
  vi.mocked(addSession).mockReturnValue(new Promise(() => undefined))
  const saver = new DraftSaver(target, new QueryClient())
  saver.flush()
  await vi.waitFor(() => expect(saver.getSnapshot().movedFromDeletedEntry).toBe(true))
  setItem.mockRestore()

  saver.edit('saved words and more')
  expect(wordsInKeys()).toEqual(['saved words and more'])

  saver.discard()
  expect(readOutbox(owner)).toEqual([])
})
