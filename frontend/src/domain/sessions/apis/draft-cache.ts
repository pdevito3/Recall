import type { QueryClient } from '@tanstack/react-query'

import type { DraftSaveResultDto } from '@/api/generated/models/types/draft-save-result-dto'
import type { SessionDto } from '@/api/generated/models/types/session-dto'
import { getSession } from '@/api/generated/sessions/clients/get-session'
import { retryUnlessRefused } from '@/lib/problem-details'

import { SessionKeys, type DraftChannel } from './session.keys'
import { patchTimelineRow } from './timeline-cache'
import { mentionedPersonIds, plainPreviewOf } from '../editor/content'
import { isARowThatIsGone, isFinalRefusal } from '../autosave/serial-saver'

/** A refused read is no refusal of the words, so the save goes again. A read of an entry that is gone moves the words. */
export const asReadFailure = (error: unknown): never => {
  throw isFinalRefusal(error) && !isARowThatIsGone(error) ? new Error('The read failed.') : error
}

const readRetryMs = 1_000

/** A read with one retry, as the query of a Session has. */
async function readSession(id: string, signal?: AbortSignal): Promise<SessionDto> {
  const read = () => getSession({ path: { id }, signal, options: { suppressErrorToast: true } })
  try {
    return await read()
  } catch (error) {
    if (signal?.aborted || !(error instanceof Error) || !retryUnlessRefused(0, error)) throw error
    await new Promise((resolve) => setTimeout(resolve, readRetryMs))
    return read()
  }
}

/**
 * A read of the server that no other read answers. In the query cache, a second read or a stop cancels the first read,
 * and the first read then gives the older data of the cache. An older base makes the next save `Lost`, and its merge shows words twice.
 */
export async function readSessionNow(queryClient: QueryClient, id: string, signal?: AbortSignal): Promise<SessionDto> {
  // A poll that started before the save can still run, and its older answer must not replace this read in the cache.
  await queryClient.cancelQueries({ queryKey: SessionKeys.detail(id), exact: true })
  const session = await readSession(id, signal)
  queryClient.setQueryData(SessionKeys.detail(id), session)
  return session
}

export function keepSessionCurrent(queryClient: QueryClient, channel: DraftChannel, id: string, reply: DraftSaveResultDto, words: string): void {
  const isRaw = channel === 'raw'
  const key = SessionKeys.detail(id)
  const isLoaded = queryClient.getQueryData(key) !== undefined
  const cancelling = queryClient.cancelQueries({ queryKey: key, exact: true })
  void (async () => {
    await cancelling
    if (!isLoaded) void queryClient.invalidateQueries({ queryKey: key, exact: true })
  })()
  queryClient.setQueryData<SessionDto>(key, (session) => {
    if (!session) return session
    const draftRevision = reply.draftRevision ?? session.rawDraftRevision
    const draft = isRaw
      ? { rawLatestRevision: reply.latestRevision, rawDraftRevision: draftRevision, rawText: words, rawSavedAt: reply.savedAt, personIds: mentionedPersonIds(words, session.cleanedText) }
      : { cleanedLatestRevision: reply.latestRevision, cleanedDraftRevision: draftRevision, cleanedText: words, cleanedSavedAt: reply.savedAt, personIds: mentionedPersonIds(session.rawText, words) }
    return { ...session, ...draft, cleanupStatus: reply.cleanupStatus, version: reply.version }
  })
  if (isRaw) patchRow(queryClient, id, words, reply)
}

const previewLength = 200

export function patchRow(queryClient: QueryClient, id: string, words: string, current: Pick<SessionDto, 'cleanupStatus' | 'version'>): void {
  const cleaned = queryClient.getQueryData<SessionDto>(SessionKeys.detail(id))?.cleanedText ?? null
  patchTimelineRow(queryClient, id, {
    preview: plainPreviewOf(words, previewLength),
    personIds: mentionedPersonIds(words, cleaned),
    cleanupStatus: current.cleanupStatus,
    version: current.version,
  })
}
