import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useSyncExternalStore } from 'react'

import { authUserQuery } from '@/domain/auth/apis/get-user'

import { draftSaverFor, type DraftSaver } from './draft-saver'
import type { DraftSnapshot, DraftTarget } from './draft-state'

export function useOwner() {
  return useQuery(authUserQuery).data?.sub ?? ''
}

export function useDraftSaver(target: Omit<DraftTarget, 'owner'>): { saver: DraftSaver; snapshot: DraftSnapshot } {
  const owner = useOwner()
  const queryClient = useQueryClient()
  const saver = draftSaverFor({ ...target, owner }, queryClient)
  const snapshot = useSyncExternalStore(saver.subscribe, saver.getSnapshot)
  return { saver, snapshot }
}
