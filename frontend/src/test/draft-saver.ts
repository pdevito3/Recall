import { QueryClient } from '@tanstack/react-query'
import { vi, type MockInstance } from 'vitest'

import type { SessionDto } from '@/api/generated/models/types/session-dto'
import { getSession } from '@/api/generated/sessions/clients/get-session'
import { DraftSaver } from '@/domain/sessions/autosave/draft-saver'
import type { DraftTarget } from '@/domain/sessions/autosave/draft-state'
import { readOutbox, type OutboxEntry, type StoredEntry } from '@/domain/sessions/autosave/outbox'

export const owner = 'person-a'
export const target: DraftTarget = {
  owner,
  channel: 'raw',
  clientSessionId: 'client-session',
  startedAt: '2026-11-06T15:30:00.000Z',
  sessionId: 'session-1',
  baseRevision: 1,
  baseText: '',
}

export const aSaver = () => new DraftSaver(target, new QueryClient())
/** A page gives the text of the Draft at the base, so a merge after a loss knows the change of the person. */
export const fromBase: DraftTarget = { ...target, baseText: JSON.stringify({ type: 'doc', content: [{ type: 'paragraph', content: [{ type: 'text', text: 'base' }] }] }) }

const key = 'client-session.raw'
export const entryWith = (words: string, more: Partial<OutboxEntry> = {}): OutboxEntry => ({
  key,
  channel: 'raw',
  clientSessionId: target.clientSessionId,
  startedAt: target.startedAt,
  sessionId: target.sessionId,
  baseRevision: 1,
  baseText: '',
  change: { value: words, savedAt: '2026-11-06T15:31:00.000Z' },
  ...more,
})
export const storedByAnotherTab = (entry: OutboxEntry): StoredEntry => {
  const storageKey = `recall.unsent.${owner}.another-tab.1`
  localStorage.setItem(storageKey, JSON.stringify(entry))
  return { storageKey, writer: 'another-tab', entry }
}
export const wordsInKeys = () => readOutbox(owner).map(({ entry }) => entry.change?.value ?? entry.held)
export const wonAt = (revision: number) => ({ outcome: 'Won', draftRevision: revision, latestRevision: revision, savedAt: '2026-11-06T15:31:00+00:00', cleanupStatus: 'Clean', version: revision }) as never
export const lostAt = (revision: number) => ({ outcome: 'Lost', draftRevision: revision, latestRevision: revision + 1, savedAt: '2026-11-06T15:31:00+00:00', cleanupStatus: 'Clean', version: revision }) as never
export const entryWithWords = (rawText: string, revision = 1) => ({ id: 'session-1', rawText, rawDraftRevision: revision, rawLatestRevision: revision }) as SessionDto
export const clientAnswering = (rawText: string, revision = 1) => {
  const queryClient = new QueryClient()
  vi.mocked(getSession).mockResolvedValue(entryWithWords(rawText, revision))
  return queryClient
}
export const fullStorage = () =>
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
    throw new DOMException('full', 'QuotaExceededError')
  })

/** A browser quota: nothing new fits, and a key that a page just removed fits again. */
export function fullQuota(): MockInstance<Storage['setItem']> {
  const removed = new Set<string>()
  const remove = Storage.prototype.removeItem
  const write = Storage.prototype.setItem
  vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(function (this: Storage, name) {
    removed.add(this.getItem(name) ?? '')
    remove.call(this, name)
  })
  return vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (this: Storage, name, value) {
    if (!removed.has(value)) throw new DOMException('full', 'QuotaExceededError')
    write.call(this, name, value)
  })
}

export const keptAt = (revision: number) => ({ outcome: 'Kept', draftRevision: revision, latestRevision: revision + 3, savedAt: '2026-11-06T15:31:00+00:00', cleanupStatus: 'Clean', version: revision }) as never
export const lostWithNoNumber = () => ({ outcome: 'Lost', draftRevision: null, latestRevision: 9, savedAt: '2026-11-06T15:31:00+00:00', cleanupStatus: 'Clean', version: 9 }) as never
export const doc = (...lines: string[]) => JSON.stringify({ type: 'doc', content: lines.map((text) => ({ type: 'paragraph', content: [{ type: 'text', text }] })) })

export const removeEachKey = () => {
  for (const { storageKey } of readOutbox(owner)) localStorage.removeItem(storageKey)
}

export const markOfAnotherTab = () => localStorage.setItem(`recall.editor.recall.edit.${owner}.${target.clientSessionId}`, 'another-tab')
