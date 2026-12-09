import type { SessionForCreationDto } from '@/api/generated/models/types/session-for-creation-dto'

import type { DraftChannel } from '../apis/session.keys'
import { holdsEachWordOf } from '../editor/content'
import type { EditingPlace, HandedEntry } from './entry-lock'
import type { OutboxEntry } from './outbox'
import { emptyQueue, queueWithRefusal, queueWithUnanswered, type SaveQueue, type SaveStatus } from './save-queue'

export type DraftConflict = 'wordsMovedToHistory' | 'discardedInAnotherTab' | null

export type ShownSaveStatus = SaveStatus | { kind: 'savedInHistory'; at: string } | { kind: 'waitingForAnotherWriter' }

export interface DraftSnapshot {
  status: SaveStatus
  conflict: DraftConflict
  sessionId: string | null
  baseRevision: number
  movedFromDeletedEntry: boolean
  isOnlyInMemory: boolean
  waitsForAnotherWriter: boolean
  /** Where the entry is edited. A page edits only `here`, and it shows the words with no edit otherwise. */
  editing: EditingPlace
  /** The newest unsent words of the tab that edits, from its key. Null when that tab holds none. */
  wordsOfTheEditor: string | null
}

export function shownStatusOf({ status, conflict, waitsForAnotherWriter }: DraftSnapshot): ShownSaveStatus {
  if (waitsForAnotherWriter && status.kind !== 'refused') return { kind: 'waitingForAnotherWriter' }
  if (status.kind !== 'saved' || conflict === null) return status
  return conflict === 'wordsMovedToHistory' ? { kind: 'savedInHistory', at: status.at } : { kind: 'idle' }
}

export type WhyNewWords = 'heldWordsJoined' | 'draftHoldsMore' | 'mergedIntoNewest'

const lossesBeforeAWait = 3
const firstWaitMs = 1_000
const longestWaitMs = 30_000

/** Step 6 of the steps after `Lost` in `docs/ios-api-changes.md`, as the iOS client does it: a writer slower than another writer loses each save, so after 3 `Lost` in a row the next read waits, 1 s first, twice as long after each later `Lost` up to 30 s, plus a random part of up to half the wait. `jitter` is in 0 to 1. */
export function waitAfterLosses(lostInARow: number, jitter: number): number {
  const doublings = lostInARow - lossesBeforeAWait
  if (doublings < 0) return 0
  const wait = Math.min(firstWaitMs * 2 ** Math.min(doublings, 8), longestWaitMs)
  return wait + (wait / 2) * Math.min(Math.max(jitter, 0), 1)
}

/** A save after a loss needs a new `savedAt`. The same `savedAt` with the same words is a replay, and it gets `Lost` again. */
export const stampAfter = (...stamps: string[]) => new Date(Math.max(Date.now(), ...stamps.map((savedAt) => Date.parse(savedAt) + 1).filter(Number.isFinite))).toISOString()

/** Where the words of a save are, by the text of the Draft. A word of these words that is not in the Draft needs the person. */
export type WordsFate = 'areTheDraft' | 'areInTheDraft' | 'onlyInHistory'

export function fateOfWords(words: string, draft: string): WordsFate {
  if (words === draft) return 'areTheDraft'
  return holdsEachWordOf(draft, words) ? 'areInTheDraft' : 'onlyInHistory'
}

export interface DraftTarget {
  owner: string
  channel: DraftChannel
  clientSessionId: string
  startedAt: string
  timeZone?: SessionForCreationDto['timeZone']
  sessionId: string | null
  baseRevision: number
  /** The text of the Draft at `baseRevision`, so that a merge takes only the change of the person. Null for a key of an older version, as `OutboxEntry` says. */
  baseText: string | null
  /** Asked at the create, because the person can turn capture off after the first word. */
  location?: () => Promise<{ latitude: number; longitude: number } | null>
}

/** The queue of a key: the change in flight goes again first with its own `savedAt`, so a save that won answers `Kept`, and then the newest change goes. */
export function queueOf({ change, sent, refusal }: OutboxEntry): SaveQueue<string> {
  if (change && refusal) return queueWithRefusal(change, refusal)
  if (change) return sent ? queueWithUnanswered(sent, change) : queueWithUnanswered(change)
  return emptyQueue()
}

/** What a tab that takes a key sends: the words, their base, and the entry. A change of `sent` alone sends no other words. */
export const wordsOfAState = ({ sessionId, baseRevision, baseText, change, held, wordsInHistory, refusal, readsFirst }: OutboxEntry) =>
  JSON.stringify([sessionId, baseRevision, baseText, change?.value ?? null, held ?? null, wordsInHistory ?? null, refusal ?? null, readsFirst ?? false])

export const draftKey = ({ clientSessionId, channel }: Pick<DraftTarget, 'clientSessionId' | 'channel'>) =>
  `${clientSessionId}.${channel}`

export const newestFirst = (one: HandedEntry, other: HandedEntry) =>
  (other.entry.change?.savedAt ?? other.entry.startedAt).localeCompare(one.entry.change?.savedAt ?? one.entry.startedAt)

export const statesOf = (drafts: HandedEntry[]) => drafts.flatMap(({ entry }) => entry.stateId ?? [])
