import { useQuery } from '@tanstack/react-query'

import { getFileStoreStatus } from '@/api/generated/file-store/clients/get-file-store-status'
import { retryUnlessRefused } from '@/lib/problem-details'

import { FileStoreKeys } from './file-store.keys'

const faultCheckMs = 60_000

/**
 * Whether the Server can write to its file store. The page asks at each load and when the person comes back to the tab.
 * It asks again each minute only while the store cannot take a write, so the notice goes when writes work again. A
 * failed upload of audio asks at once (`upload-queue.ts`), so a new fault shows while audio waits.
 */
export function useFileStoreStatus() {
  return useQuery({
    queryKey: FileStoreKeys.status(),
    queryFn: ({ signal }) => getFileStoreStatus({ signal, options: { suppressErrorToast: true } }),
    staleTime: 30_000,
    refetchInterval: (query) => (query.state.data?.canWrite === false ? faultCheckMs : false),
    refetchOnWindowFocus: true,
    retry: retryUnlessRefused,
  })
}
