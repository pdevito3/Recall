import { queryOptions, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import { acceptLifeDetailProposal } from '@/api/generated/life-details/clients/accept-life-detail-proposal'
import { addLifeDetail } from '@/api/generated/life-details/clients/add-life-detail'
import { deleteLifeDetail } from '@/api/generated/life-details/clients/delete-life-detail'
import { getLifeDetail } from '@/api/generated/life-details/clients/get-life-detail'
import { getLifeDetails } from '@/api/generated/life-details/clients/get-life-details'
import { proposeLifeDetailUpdate } from '@/api/generated/life-details/clients/propose-life-detail-update'
import { rejectLifeDetailProposal } from '@/api/generated/life-details/clients/reject-life-detail-proposal'
import { updateLifeDetail } from '@/api/generated/life-details/clients/update-life-detail'
import type { LifeDetailForCreationDto } from '@/api/generated/models/types/life-detail-for-creation-dto'
import type { LifeDetailForUpdateDto } from '@/api/generated/models/types/life-detail-for-update-dto'
import { retryUnlessRefused } from '@/lib/problem-details'

import { LifeDetailKeys } from './life-detail.keys'

/** Each Life detail and each open proposal of the User, oldest first. The page shows a failed load itself. */
export function useLifeDetails() {
  return useQuery({
    queryKey: LifeDetailKeys.overview(),
    queryFn: ({ signal }) => getLifeDetails({ signal, options: { suppressErrorToast: true } }),
    retry: retryUnlessRefused,
  })
}

export function lifeDetailOptions(id: string) {
  return queryOptions({
    queryKey: LifeDetailKeys.detail(id),
    queryFn: ({ signal }) => getLifeDetail({ path: { id }, signal }),
    retry: retryUnlessRefused,
  })
}

export function useAddLifeDetail() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: LifeDetailForCreationDto) => addLifeDetail({ body, options: { suppressErrorToast: true } }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: LifeDetailKeys.overview() }),
  })
}

export function useUpdateLifeDetail() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: LifeDetailForUpdateDto }) =>
      updateLifeDetail({ path: { id }, body, options: { suppressErrorToast: true } }),
    onMutate: ({ id }) => queryClient.cancelQueries({ queryKey: LifeDetailKeys.detail(id) }),
    onSuccess: (detail) => {
      queryClient.setQueryData(LifeDetailKeys.detail(detail.id), detail)
      return queryClient.invalidateQueries({ queryKey: LifeDetailKeys.overview() })
    },
  })
}

/** A refused delete also refetches: after a 409 the list shows the words of the edit, and after a 404 it drops the row. */
export function useDeleteLifeDetail() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, version }: { id: string; version: number }) => deleteLifeDetail({ path: { id }, query: { ifVersion: version } }),
    onSettled: () => queryClient.invalidateQueries({ queryKey: LifeDetailKeys.overview() }),
  })
}

/** LD-5: the model provider reads the words and proposes changes. The proposals show once the list has them. */
export function useProposeLifeDetailUpdate() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (words: string) => proposeLifeDetailUpdate({ body: { words }, options: { suppressErrorToast: true } }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: LifeDetailKeys.overview() }),
  })
}

/** LD-11 and LD-13: `text` replaces the proposed words of an Add or a Change. A Remove sends none. */
export function useAcceptLifeDetailProposal() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, text }: { id: string; text: string | null }) =>
      acceptLifeDetailProposal({ path: { id }, body: { text }, options: { suppressErrorToast: true } }),
    onSettled: () => queryClient.invalidateQueries({ queryKey: LifeDetailKeys.overview() }),
  })
}

export function useRejectLifeDetailProposal() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => rejectLifeDetailProposal({ path: { id } }),
    onSettled: () => queryClient.invalidateQueries({ queryKey: LifeDetailKeys.overview() }),
  })
}
