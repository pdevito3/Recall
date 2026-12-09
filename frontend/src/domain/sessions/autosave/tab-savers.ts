import { joinWords } from '../editor/content'
import type { DraftSaver } from './draft-saver'
import { draftKey } from './draft-state'
import type { HandedEntry } from './entry-lock'
import { readOutbox, removeFromOutbox } from './outbox'
import { isKeyStored, thisTab, type OtherTabReport } from './tab-keys'

export type DraftNotice =
  | { kind: 'moved'; saver: DraftSaver; sessionId: string | null }
  | { kind: 'joined'; saver: DraftSaver; sessionId: string | null }
  | { kind: 'inHistory'; saver: DraftSaver; sessionId: string | null; words: string }
  | { kind: 'refused'; saver: DraftSaver; reason: string; words: string }
  | { kind: 'waiting'; saver: DraftSaver; words: string }
  | { kind: 'onlyInMemory'; saver: DraftSaver; reason: string | null; canDiscard: boolean; words: string }

export const savers = new Map<string, DraftSaver>()

/** Savers that finish the words of a tab that left beside the saver of this tab. Each goes with its own base, as that tab would have. */
export const helpers = new Set<DraftSaver>()

export const everySaver = () => [...new Set([...savers.values(), ...helpers])]

export const isKeyOfASaverHere = (storageKey: string | null) => storageKey !== null && everySaver().some((saver) => saver.writesKey(storageKey))
/** A handed key that is gone, or that a saver of this tab writes now, is not the key of these words. */
export const withKeyToTake = (handed: HandedEntry): HandedEntry => ({ ...handed, storageKey: handed.storageKey !== null && isKeyStored(handed.storageKey) && !isKeyOfASaverHere(handed.storageKey) ? handed.storageKey : null })

export function discardDraftSavers(clientSessionId: string) {
  for (const channel of ['raw', 'cleaned'] as const) {
    savers.get(draftKey({ clientSessionId, channel }))?.discard()
  }
}

export function noteDeleteOfDrafts(clientSessionId: string, isRunning: boolean) {
  for (const channel of ['raw', 'cleaned'] as const) {
    savers.get(draftKey({ clientSessionId, channel }))?.noteDelete(isRunning)
  }
}

export function refreshWordsOfEditors() {
  for (const saver of savers.values()) saver.refreshWordsOfTheEditor()
}

let shownNotices: DraftNotice[] = []
const noticeListeners = new Set<() => void>()

const isSameNotice = (one: DraftNotice, other: DraftNotice) =>
  Object.keys(one).length === Object.keys(other).length && Object.entries(one).every(([key, value]) => Object.is(value, other[key as keyof DraftNotice]))

export function refreshDraftNotices() {
  const notices = everySaver().flatMap((saver) => saver.notice() ?? [])
  if (notices.length === shownNotices.length && notices.every((notice, index) => isSameNotice(notice, shownNotices[index]))) return
  shownNotices = notices
  for (const listener of noticeListeners) listener()
}

export const draftNotices = () => shownNotices

export function subscribeToDraftNotices(listener: () => void) {
  noticeListeners.add(listener)
  return () => {
    noticeListeners.delete(listener)
  }
}

export const isAnyWordOnlyInMemory = () => everySaver().some((saver) => saver.isHoldingWordsOnlyInMemory())

export async function settleDraftSavers() {
  const settled = await Promise.all(everySaver().map((saver) => saver.settle()))
  return settled.every(Boolean)
}

/** A key that only keeps a notice about words in History holds words that the Server has, so no key stays for the next person of this device. */
export function removeNoticesOfWordsInHistory(owner: string | null) {
  if (owner === null) return
  for (const { storageKey, entry } of readOutbox(owner)) {
    if (entry.change === null && !entry.held) removeFromOutbox(storageKey)
  }
}

export const wordsOfThisTabOnlyInMemory = () =>
  everySaver().flatMap((saver) => (saver.isHoldingWordsOnlyInMemory() ? (saver.unsentWords() ?? []) : []))

export interface UnsentWords {
  words: string
  isRefused: boolean
  isOnlyInMemory: boolean
  discard: () => void
}

/** All the words that a sign-out leaves on this device or loses. A discard removes only the text of this list. Words typed after the list stay in their key, and they return with a notice. */
export function unsentWordsOnThisDevice(owner: string | null, otherTabs: OtherTabReport[]): UnsentWords[] {
  const ofThisTab = everySaver().flatMap((saver) => {
    const words = saver.unsentWords()
    return words === null ? [] : { words, isRefused: saver.getSnapshot().status.kind === 'refused', isOnlyInMemory: saver.isHoldingWordsOnlyInMemory(), discard: () => saver.unsentWords() === words && saver.discard() }
  })
  // A key that a saver of this tab took from another tab is in the list of this tab, with the words of that saver.
  const inKeysOfOtherTabs = (owner === null ? [] : readOutbox(owner)).filter(({ writer, storageKey }) => writer !== thisTab && !isKeyOfASaverHere(storageKey)).flatMap(({ storageKey, entry }) => {
    const unsent = [entry.change?.value ?? null, entry.held ?? null].filter((text) => text !== null)
    return unsent.length === 0 ? [] : { words: unsent.reduce(joinWords), isRefused: Boolean(entry.refusal), isOnlyInMemory: false, discard: () => removeFromOutbox(storageKey) }
  })
  const inMemoryOfOtherTabs = otherTabs.flatMap(({ wordsOnlyInMemory }) => wordsOnlyInMemory.map((words) => ({ words, isRefused: false, isOnlyInMemory: true, discard: () => undefined })))
  return [...ofThisTab, ...inKeysOfOtherTabs, ...inMemoryOfOtherTabs]
}

/** A list goes stale: a tab whose write finds no room removes its key, and its words are then only in its memory. So an answer holds only while each word that a sign-out loses now is a word that the answered list named as lost. */
export const losesOnlyNamedWords = (answered: UnsentWords[], now: UnsentWords[]) =>
  now.every(({ words, isOnlyInMemory }) => !isOnlyInMemory || answered.some((named) => named.isOnlyInMemory && named.words === words))
