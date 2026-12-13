import type { UserSettingDto } from '@/api/generated/models/types/user-setting-dto'
import { aProblem } from '../builders/problem-details-builder'
import type { MockRoute } from './mock-route'

const restoredMessage = 'Recall was restored from a backup after these settings loaded. Reload them, then make your change again.'

export const settingsPaths = { mine: '/api/v1/me/settings', deviceTimeZone: '/api/v1/me/settings/device-time-zone' }

export const aSetting = (patch: Partial<UserSettingDto> = {}): UserSettingDto => ({
  timeZoneMode: 'Fixed',
  timeZone: 'UTC',
  timeZoneIsKnown: true,
  locationCaptureEnabled: false,
  requirePeopleProposalApproval: false,
  requireImportReview: true,
  removeFillerWords: true,
  writeNumbersAsDigits: true,
  version: 1,
  ...patch,
})

export const settingsApi = {
  are(setting: UserSettingDto): MockRoute {
    return { method: 'get', path: settingsPaths.mine, status: 200, body: setting }
  },

  saves(setting: UserSettingDto): MockRoute {
    return { method: 'put', path: settingsPaths.mine, status: 200, body: setting }
  },

  /** The Server was restored after the page read the row, so the start of the copy is gone (SES-17). */
  refusesACopyOfBeforeARestore(): MockRoute {
    return { method: 'put', path: settingsPaths.mine, status: 409, body: { ...aProblem().staleVersion().build(), detail: restoredMessage, errors: { syncEpoch: [restoredMessage] } } }
  },

  takesTheDeviceZone(setting: UserSettingDto): MockRoute {
    return { method: 'put', path: settingsPaths.deviceTimeZone, status: 200, body: setting }
  },
}
