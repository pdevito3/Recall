import { useQuery } from '@tanstack/react-query'

import { getTranscriptionStatus } from '@/api/generated/recordings/clients/get-transcription-status'

import { CaptureKeys } from './capture.keys'

const faultCheckMs = 60_000

/**
 * Whether the jobs that make text stopped (REC-14). The page asks when the journal opens, at most once a minute, and when
 * the person comes back to the tab. It asks again each minute only while the jobs stopped, so the notice goes when they
 * run again. A Recording that waits for its text says why on its own card, which asks while the Recording works.
 */
export const useTranscriptionStatus = () =>
  useQuery({
    queryKey: CaptureKeys.status(),
    queryFn: ({ signal }) => getTranscriptionStatus({ signal, options: { suppressErrorToast: true } }),
    staleTime: faultCheckMs,
    refetchInterval: (query) => (query.state.data?.jobsStopped ? faultCheckMs : false),
    refetchOnWindowFocus: true,
    retry: false,
  })
