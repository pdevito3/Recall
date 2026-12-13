import type { QueryClient } from '@tanstack/react-query'

import type { SessionDto } from '@/api/generated/models/types/session-dto'
import { setSessionMetadata } from '@/api/generated/sessions/clients/set-session-metadata'

import { sessionQueryOptions } from './get-session'
import { SessionKeys } from './session.keys'
import { patchTimelineRow } from './timeline-cache'
import { tagValuesOf, type SessionTagValues } from '../tags'
import { RowSaver } from '../autosave/row-saver'
import { isARowThatIsGone } from '../autosave/serial-saver'
import { forgetTagSaver, noteTagSaver } from '../autosave/tag-savers'

const savers = new Map<string, RowSaver<SessionTagValues, SessionDto>>()

export function metadataSaverFor(id: string, queryClient: QueryClient) {
  const existing = savers.get(id)
  if (existing) return existing
  const saver = new RowSaver<SessionTagValues, SessionDto>({
    copyOf: () => queryClient.getQueryData<SessionDto>(SessionKeys.detail(id)),
    read: () => queryClient.fetchQuery({ ...sessionQueryOptions(id), staleTime: 0 }),
    fieldsOf: tagValuesOf,
    versionOf: (session) => session.metadataVersion,
    epochOf: () => null,
    put: (values, metadataVersion, signal) =>
      setSessionMetadata({ path: { id }, body: { ...values, metadataVersion }, signal, options: { suppressErrorToast: true } }),
    refusalMessage: (error) => (isARowThatIsGone(error) ? 'This entry was deleted in another tab or device.' : error.displayMessage),
    onReply: (session) => {
      // A read that started before this save holds the old row, and it must not answer over this reply.
      void queryClient.cancelQueries({ queryKey: SessionKeys.detail(id), exact: true })
      queryClient.setQueryData(SessionKeys.detail(id), session)
      patchTimelineRow(queryClient, id, {
        activity: session.activity,
        moods: session.moods,
        topics: session.topics,
        version: session.version,
        metadataVersion: session.metadataVersion,
      })
    },
  })
  savers.set(id, saver)
  noteTagSaver(saver)
  return saver
}

export function discardMetadataSaver(id: string) {
  const saver = savers.get(id)
  if (saver) forgetTagSaver(saver)
  saver?.dispose()
  savers.delete(id)
}
