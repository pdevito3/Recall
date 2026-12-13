import { useQueryClient, type QueryClient } from '@tanstack/react-query'
import { useEffect } from 'react'

import type { UserSettingDto } from '@/api/generated/models/types/user-setting-dto'
import { reportDeviceTimeZone } from '@/api/generated/user-settings/clients/report-device-time-zone'
import { deviceTimeZone, type TimeZone } from '@/lib/zoned-time'

import { SettingKeys } from './setting.keys'
import { followsTheDevice, userSettingOptions, useUserSetting } from './user-setting'

let reportedZone: TimeZone | null = null

const reportAgainNextTime = () => {
  reportedZone = null
}

// A restore of the Server moves the versions back, so a version compares only within one start of the Server (SES-17).
const newerSettingOf = (cached: UserSettingDto | undefined, reply: UserSettingDto) =>
  cached && cached.syncEpoch === reply.syncEpoch && cached.version > reply.version ? cached : reply

function reportTheZone(queryClient: QueryClient) {
  const setting = queryClient.getQueryData<UserSettingDto>(SettingKeys.mine())
  if (!setting) return
  if (!followsTheDevice(setting)) {
    reportAgainNextTime()
    return
  }
  const zone = deviceTimeZone()
  if (zone === null || zone === setting.timeZone || zone === reportedZone) return
  reportedZone = zone
  const reporting = reportDeviceTimeZone({ body: { timeZone: zone }, options: { suppressErrorToast: true } })
  void (async () => {
    try {
      const reply = await reporting
      queryClient.setQueryData<UserSettingDto>(SettingKeys.mine(), (cached) => newerSettingOf(cached, reply))
    } catch {
      if (reportedZone === zone) reportAgainNextTime()
    }
  })()
}

export function useReportDeviceTimeZone() {
  const queryClient = useQueryClient()
  const setting = useUserSetting().data
  useEffect(() => reportTheZone(queryClient), [setting, queryClient])
  useEffect(() => {
    let returning = false
    const reportAgainOnReturn = () => {
      if (document.visibilityState !== 'visible' || returning) return
      returning = true
      const reading = queryClient.fetchQuery({ ...userSettingOptions, staleTime: 0 })
      void (async () => {
        try {
          try {
            await reading
          } catch {
            return
          }
          reportAgainNextTime()
          reportTheZone(queryClient)
        } finally {
          returning = false
        }
      })()
    }
    document.addEventListener('visibilitychange', reportAgainOnReturn)
    window.addEventListener('focus', reportAgainOnReturn)
    return () => {
      document.removeEventListener('visibilitychange', reportAgainOnReturn)
      window.removeEventListener('focus', reportAgainOnReturn)
    }
  }, [queryClient])
}
