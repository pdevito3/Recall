import type { DraftSaveDto } from '@/api/generated/models/types/draft-save-dto'
import type { SessionForCreationDto } from '@/api/generated/models/types/session-for-creation-dto'
import { addSession } from '@/api/generated/sessions/clients/add-session'
import { getCleanedRevision } from '@/api/generated/sessions/clients/get-cleaned-revision'
import { getRawRevision } from '@/api/generated/sessions/clients/get-raw-revision'
import { saveCleanedDraft } from '@/api/generated/sessions/clients/save-cleaned-draft'
import { saveRawDraft } from '@/api/generated/sessions/clients/save-raw-draft'

import type { DraftChannel } from './session.keys'

// The draft saver shows each refusal itself, so no request of the saver shows a toast.
const options = { suppressErrorToast: true }

export const addSessionForDraft = (body: SessionForCreationDto, signal: AbortSignal) => addSession({ body, signal, options })

export const readDraftRevision = (channel: DraftChannel, id: string, number: number, signal?: AbortSignal) =>
  (channel === 'raw' ? getRawRevision : getCleanedRevision)({ path: { id, number }, signal, options })

export const saveDraft = (channel: DraftChannel, id: string, body: DraftSaveDto, signal: AbortSignal) =>
  channel === 'raw' ? saveRawDraft({ path: { id }, body, signal, options }) : saveCleanedDraft({ path: { id }, body, signal, options })
