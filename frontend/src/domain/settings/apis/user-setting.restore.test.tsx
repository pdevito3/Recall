import { QueryClient } from '@tanstack/react-query'
import { expect, test, vi } from 'vitest'
import { commands } from 'vitest/browser'

import type { UserSettingDto } from '@/api/generated/models/types/user-setting-dto'
// The app loads it in main.tsx. It makes a refusal of the Server a ProblemDetailsError, which the saver reads.
import '@/lib/api-client'

import { STALE_VERSION_PROBLEM_TYPE } from '@/lib/problem-details'

import { SettingKeys } from './setting.keys'
import { settingSaver } from './user-setting'

// Its own file, because the settings saver is one for the page and keeps the query client of its first caller.

const restoredMessage = 'Recall was restored from a backup after these settings loaded. Reload them, then make your change again.'

const aRow = (patch: Partial<UserSettingDto>): UserSettingDto => ({ timeZoneMode: 'Fixed', timeZone: 'UTC', timeZoneIsKnown: true, locationCaptureEnabled: false, requirePeopleProposalApproval: true, requireImportReview: true, removeFillerWords: true, writeNumbersAsDigits: true, version: 2, ...patch })

test('after a restore of the Server, a turn on of location from a tab of before the restore asks first and is not sent again', async () => {
  const copy = aRow({ syncEpoch: 'before-restore' })
  const restored = aRow({ timeZone: 'Europe/Tallinn', syncEpoch: 'after-restore' })
  await commands.answerRequests([
    { method: 'GET', path: '/api/v1/me/settings', body: restored },
    { method: 'PUT', path: '/api/v1/me/settings', status: 409, body: { type: STALE_VERSION_PROBLEM_TYPE, title: 'The record changed after you loaded it.', status: 409, detail: restoredMessage, errors: { syncEpoch: [restoredMessage] } } },
  ])
  const queryClient = new QueryClient()
  queryClient.setQueryData(SettingKeys.mine(), copy)
  const saver = settingSaver(queryClient)

  saver.edit({ locationCaptureEnabled: true })

  await vi.waitFor(() => expect(saver.asks()).toEqual([{ field: 'locationCaptureEnabled', yours: true, now: false }]))
  await vi.waitFor(() => expect(queryClient.getQueryData<UserSettingDto>(SettingKeys.mine())?.syncEpoch).toBe('after-restore'))
  const puts = (await commands.takeSentRequests()).filter(({ method }) => method === 'PUT')
  expect(puts.map(({ body }) => body)).toEqual([expect.objectContaining({ locationCaptureEnabled: true, version: 2, syncEpoch: 'before-restore' })])
  expect(saver.getStatus().kind).not.toBe('refused')
  saver.dispose()
})
