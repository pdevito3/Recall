import { aSetting, settingsApi, settingsPaths } from '@tests/support/api/settings-api'
import { usersApi } from '@tests/support/api/users-api'
import { aProblem } from '@tests/support/builders/problem-details-builder'
import { expect, test } from '@tests/support/fixtures'
import { useDefaultFontSize } from '@tests/support/screen'
import { settingsPage } from './settings.tasks'

test.describe('the settings of a person', () => {
  test('sees the name that the Server reads from the access token', async ({ page, api }) => {
    api.mock(usersApi.currentIs({ identifier: '1', name: 'Robert Smith' }))
    const settings = settingsPage(page)

    await settings.open()

    await expect(settings.at.signedInAs('Robert Smith')).toBeVisible()
  })

  test('a long name stays in the page on a phone', async ({ page, api }) => {
    await page.setViewportSize({ width: 390, height: 844 })
    const name = 'n'.repeat(200)
    api.mock(usersApi.currentIs({ identifier: '1', name }))
    const settings = settingsPage(page)

    await settings.open()

    await expect(settings.at.signedInAs(name)).toBeVisible()
    expect(await settings.sideScrollRange()).toBe(0)
  })

  test('sees the identifier when the token has no name', async ({ page, api }) => {
    api.mock(usersApi.currentIs({ identifier: 'user-1', name: null }))
    const settings = settingsPage(page)

    await settings.open()

    await expect(settings.at.signedInAs('user-1')).toBeVisible()
  })

  test('sees an error when the Server fails to load the user', async ({ page, api }) => {
    api.mock(usersApi.currentFails(aProblem().saying('The Server is down.')))
    const settings = settingsPage(page)

    await settings.open()

    await expect(settings.at.userFailed).toBeVisible()
  })

  test('sends a change with the other values and a time', async ({ page, api }) => {
    api.mock(settingsApi.are(aSetting({ timeZone: 'America/Chicago' })), settingsApi.saves(aSetting({ timeZone: 'America/Chicago', locationCaptureEnabled: true })))
    const settings = settingsPage(page)
    await settings.open()

    await settings.turnOnLocation()

    const body = api.last('put', settingsPaths.mine)?.body as { timeZoneMode: string; timeZone: string; locationCaptureEnabled: boolean; version: number; savedAt?: string }
    expect(body.timeZoneMode).toBe('Fixed')
    expect(body.timeZone).toBe('America/Chicago')
    expect(body.locationCaptureEnabled).toBe(true)
    expect(body.version).toBe(aSetting().version)
    expect(body.savedAt).toBeUndefined()
    await expect(settings.at.saved).toBeVisible()
  })

  test('a turn on of location from a page of before a restore of the Server asks first', { tag: '@SES-17' }, async ({ page, api }) => {
    const restored = aSetting({ timeZone: 'Europe/Tallinn', syncEpoch: 'after-restore' })
    api.mock(settingsApi.are(restored), { ...settingsApi.are(aSetting({ syncEpoch: 'before-restore' })), once: true }, settingsApi.refusesACopyOfBeforeARestore())
    const settings = settingsPage(page)
    await settings.open()

    await settings.turnOnLocation()

    await expect(settings.at.alertSaying('Save my location with each new entry is now off. You chose on.')).toBeVisible()
    await expect(settings.at.location).not.toBeChecked()
    expect(api.all('put', settingsPaths.mine).map(({ body }) => (body as { syncEpoch?: string }).syncEpoch)).toEqual(['before-restore'])
  })

  test('turns off the removal of filler words, and sends the other values as they are', { tag: '@SES-50' }, async ({ page, api }) => {
    api.mock(settingsApi.are(aSetting()), settingsApi.saves(aSetting({ removeFillerWords: false })))
    const settings = settingsPage(page)
    await settings.open()
    await expect(settings.at.fillerWords).toBeChecked()

    await settings.turnOffFillerWordRemoval()

    const body = api.last('put', settingsPaths.mine)?.body as { removeFillerWords: boolean; requirePeopleProposalApproval: boolean; locationCaptureEnabled: boolean }
    expect(body.removeFillerWords).toBe(false)
    expect(body.requirePeopleProposalApproval).toBe(aSetting().requirePeopleProposalApproval)
    expect(body.locationCaptureEnabled).toBe(aSetting().locationCaptureEnabled)
    await expect(settings.at.fillerWords).not.toBeChecked()
    await expect(settings.at.saved).toBeVisible()
  })

  test('turns off the number format, and sends the other values as they are', { tag: '@SES-52' }, async ({ page, api }) => {
    api.mock(settingsApi.are(aSetting()), settingsApi.saves(aSetting({ writeNumbersAsDigits: false })))
    const settings = settingsPage(page)
    await settings.open()
    await expect(settings.at.numbersAsDigits).toBeChecked()

    await settings.turnOffNumbersAsDigits()

    const body = api.last('put', settingsPaths.mine)?.body as { writeNumbersAsDigits: boolean; removeFillerWords: boolean; requirePeopleProposalApproval: boolean; locationCaptureEnabled: boolean }
    expect(body.writeNumbersAsDigits).toBe(false)
    expect(body.removeFillerWords).toBe(aSetting().removeFillerWords)
    expect(body.requirePeopleProposalApproval).toBe(aSetting().requirePeopleProposalApproval)
    expect(body.locationCaptureEnabled).toBe(aSetting().locationCaptureEnabled)
    await expect(settings.at.numbersAsDigits).not.toBeChecked()
    await expect(settings.at.saved).toBeVisible()
  })

  test('on a phone, the entry toggles keep an even gap between their labels, and each takes a 44 px tap', async ({ page, api }) => {
    await page.setViewportSize({ width: 390, height: 844 })
    api.mock(settingsApi.are(aSetting()))
    const settings = settingsPage(page)
    await settings.open()

    const rows = await settings.entryToggleLayout()

    expect(rows.some((row) => row.lines === 1)).toBe(true)
    expect(rows.some((row) => row.lines === 2)).toBe(true)
    const gaps = rows.slice(1).map((row, i) => row.textTop - rows[i].textBottom)
    for (const gap of gaps) expect(gap).toBeCloseTo(gaps[0], 0)
    for (const row of rows) expect(row.tapHeight).toBeGreaterThanOrEqual(44)
  })

  for (const [saved, shown] of [['UTC', /^UTC \(/], ['Asia/Kolkata', /^Asia \/ Kolkata \(/]] as const) {
    test(`shows the saved zone ${saved}, which the list of the browser can leave out`, async ({ page, api }) => {
      api.mock(settingsApi.are(aSetting({ timeZone: saved })))
      const settings = settingsPage(page)

      await settings.open()

      await expect(settings.at.zone).toHaveValue(shown)
    })
  }

  test('shows Automatic with the zone of this browser while the setting follows the device', async ({ page, api }) => {
    const zone = test.info().project.use.timezoneId!
    api.mock(settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: zone })))
    const settings = settingsPage(page)

    await settings.open()

    await expect(settings.at.zone).toHaveValue(`Automatic (${zone.replaceAll('/', ' / ')})`)
  })

  test('picks a fixed zone from a search of the list', async ({ page, api }) => {
    const zone = test.info().project.use.timezoneId!
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: zone })),
      settingsApi.saves(aSetting({ timeZoneMode: 'Fixed', timeZone: 'Asia/Tokyo', version: 2 })),
    )
    const settings = settingsPage(page)
    await settings.open()

    await settings.at.zone.fill('tokyo')
    await expect(settings.at.zoneOptions).toHaveText([/^Asia \/ Tokyo \(/])
    await settings.pickZone('tokyo', /^Asia \/ Tokyo \(/)

    expect(api.last('put', settingsPaths.mine)?.body).toMatchObject({ timeZoneMode: 'Fixed', timeZone: 'Asia/Tokyo' })
    await expect(settings.at.zone).toHaveValue(/^Asia \/ Tokyo \(/)
  })

  test('picks Automatic, the first option, to follow the device again', async ({ page, api }) => {
    const zone = test.info().project.use.timezoneId!
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'Fixed', timeZone: 'Asia/Tokyo' })),
      settingsApi.saves(aSetting({ timeZoneMode: 'FollowDevice', timeZone: zone, version: 2 })),
    )
    const settings = settingsPage(page)
    await settings.open()

    const names = await settings.zoneNamesInOrder()
    expect(names[0]).toBe(`Automatic (${zone.replaceAll('/', ' / ')})`)
    await settings.pickZone('auto', /^Automatic/)

    expect(api.last('put', settingsPaths.mine)?.body).toMatchObject({ timeZoneMode: 'FollowDevice', timeZone: null })
  })

  test('finds a zone by its name with a space, and says so when no zone matches', async ({ page, api }) => {
    api.mock(settingsApi.are(aSetting({ timeZoneMode: 'Fixed', timeZone: 'Asia/Tokyo' })))
    const settings = settingsPage(page)
    await settings.open()

    await settings.at.zone.fill('new york')
    await expect(settings.at.zoneOptions).toHaveText([/^America \/ New_York \(/])

    await settings.at.zone.fill('asia/tokyo')
    await expect(settings.at.zoneOptions).toHaveText([/^Asia \/ Tokyo \(/])

    await settings.at.zone.fill('nowhere at all')
    await expect(settings.at.noZoneMatches).toBeVisible()
  })

  test('shows the full name of the zone in use on a phone with large text', async ({ page, api }) => {
    await page.setViewportSize({ width: 390, height: 844 })
    await useDefaultFontSize(page, 24)
    const zone = test.info().project.use.timezoneId!
    api.mock(settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: zone })))
    const settings = settingsPage(page)

    await settings.open()

    await expect(settings.at.zoneInUse).toContainText(zone.replaceAll('/', ' / '))
    expect(await settings.isInsideTheWindow(settings.at.zoneInUse)).toBe(true)
    expect(await settings.sideScrollRange()).toBe(0)
  })

  test('a browser that cannot name its zone still shows the page, follows the device, and saves a picked zone', async ({ page, api }) => {
    await settingsPage(page).nameTheZoneOfTheSystem(null)
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'America/Chicago' })),
      settingsApi.saves(aSetting({ timeZoneMode: 'Fixed', timeZone: 'Asia/Tokyo', version: 2 })),
    )
    const settings = settingsPage(page)
    await settings.open()

    await expect(settings.at.zone).toHaveValue('Automatic')
    await settings.pickZone('tokyo', /^Asia \/ Tokyo \(/)

    expect(api.last('put', settingsPaths.mine)?.body).toMatchObject({ timeZoneMode: 'Fixed', timeZone: 'Asia/Tokyo' })
    expect(api.all('put', settingsPaths.deviceTimeZone)).toHaveLength(0)
  })

  test('a pick of Automatic after a fixed zone reports the zone of the browser again', async ({ page, api }) => {
    const zone = test.info().project.use.timezoneId!
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'Antarctica/Troll' })),
      settingsApi.takesTheDeviceZone(aSetting({ timeZoneMode: 'FollowDevice', timeZone: zone, version: 2 })),
      settingsApi.saves(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'Asia/Tokyo', version: 4 })),
      { ...settingsApi.saves(aSetting({ timeZoneMode: 'Fixed', timeZone: 'Asia/Tokyo', version: 3 })), once: true },
    )
    const settings = settingsPage(page)
    await settings.open()
    await expect.poll(() => api.all('put', settingsPaths.deviceTimeZone)).toHaveLength(1)

    await settings.pickZone('tokyo', /^Asia \/ Tokyo \(/)
    await settings.pickZone('auto', /^Automatic/)

    await expect.poll(() => api.all('put', settingsPaths.deviceTimeZone)).toHaveLength(2)
    expect(api.last('put', settingsPaths.deviceTimeZone)?.body).toEqual({ timeZone: zone })
  })

  test('a page other than the journal reports the zone of the browser while the setting follows the device', async ({ page, api }) => {
    const zone = test.info().project.use.timezoneId!
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'Antarctica/Troll' })),
      settingsApi.takesTheDeviceZone(aSetting({ timeZoneMode: 'FollowDevice', timeZone: zone, version: 2 })),
    )
    const settings = settingsPage(page)

    await settings.open()

    await expect.poll(() => api.all('put', settingsPaths.deviceTimeZone)).toHaveLength(1)
    expect(api.last('put', settingsPaths.deviceTimeZone)?.body).toEqual({ timeZone: zone })
  })

  test('a page that stays open on a trip reports the new zone when the person comes back, and the zone of home after the trip', async ({ page, api }) => {
    const settings = settingsPage(page)
    const system = await settings.nameTheZoneOfTheSystem('America/Chicago')
    const chicagoRow = { ...settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'America/Chicago' })), once: true }
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'Asia/Tokyo', version: 2 })),
      chicagoRow,
      chicagoRow,
      settingsApi.takesTheDeviceZone(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'America/Chicago', version: 3 })),
      { ...settingsApi.takesTheDeviceZone(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'Asia/Tokyo', version: 2 })), once: true },
    )
    await settings.open()

    await system.travelTo('Asia/Tokyo')

    await expect(settings.at.zone).toHaveValue('Automatic (Asia / Tokyo)')
    await expect.poll(() => api.all('get', settingsPaths.mine).length).toBeGreaterThan(1)
    expect(api.all('put', settingsPaths.deviceTimeZone).map(({ body }) => body)).toEqual([{ timeZone: 'Asia/Tokyo' }])

    await system.travelTo('America/Chicago')

    await expect.poll(() => api.all('put', settingsPaths.deviceTimeZone)).toHaveLength(2)
    expect(api.last('put', settingsPaths.deviceTimeZone)?.body).toEqual({ timeZone: 'America/Chicago' })
  })

  test('a slow report of the zone does not take the place of a newer pick', async ({ page, api }) => {
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'Antarctica/Troll' })),
      { ...settingsApi.takesTheDeviceZone(aSetting({ timeZoneMode: 'FollowDevice', timeZone: test.info().project.use.timezoneId!, version: 2 })), delayMs: 3000 },
      settingsApi.saves(aSetting({ timeZoneMode: 'Fixed', timeZone: 'Asia/Tokyo', version: 3 })),
    )
    const settings = settingsPage(page)
    const report = settings.aReportReply()
    await settings.open()

    await settings.pickZone('tokyo', /^Asia \/ Tokyo \(/)
    expect(report.arrived()).toBe(false)
    await report.reply

    await expect(settings.at.zone).toHaveValue(/^Asia \/ Tokyo \(/)
  })

  test('a report of the zone after a restore of the Server takes the reply, also with a lower version', { tag: '@SES-17' }, async ({ page, api }) => {
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'Antarctica/Troll', version: 5, syncEpoch: 'before-restore' })),
      settingsApi.takesTheDeviceZone(aSetting({ timeZoneMode: 'Fixed', timeZone: 'Asia/Tokyo', version: 2, syncEpoch: 'after-restore' })),
    )
    const settings = settingsPage(page)

    await settings.open()

    await expect(settings.at.zone).toHaveValue(/^Asia \/ Tokyo \(/)
  })

  test('a return to the page takes the row back from another device that reported later', async ({ page, api }) => {
    const settings = settingsPage(page)
    const system = await settings.nameTheZoneOfTheSystem('America/Chicago')
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'Asia/Tokyo', version: 2 })),
      { ...settingsApi.are(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'America/Chicago' })), once: true },
      settingsApi.takesTheDeviceZone(aSetting({ timeZoneMode: 'FollowDevice', timeZone: 'America/Chicago', version: 3 })),
    )
    await settings.open()
    await expect(settings.at.zone).toHaveValue('Automatic (America / Chicago)')

    await system.travelTo('America/Chicago')

    await expect.poll(() => api.all('put', settingsPaths.deviceTimeZone)).toHaveLength(1)
    expect(api.last('put', settingsPaths.deviceTimeZone)?.body).toEqual({ timeZone: 'America/Chicago' })
  })

  test('a Fixed System V zone shows the name of its place', async ({ page, api }) => {
    api.mock(settingsApi.are(aSetting({ timeZoneMode: 'Fixed', timeZone: 'EST5EDT' })))
    const settings = settingsPage(page)

    await settings.open()

    await expect(settings.at.zone).toHaveValue('EST5EDT (Eastern Time)')
    await expect(settings.at.zoneInUse).toHaveText('New entries use the day in EST5EDT (Eastern Time).')
  })

  test('finds and picks a System V zone, which the list of the browser leaves out', async ({ page, api }) => {
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'Fixed', timeZone: 'America/Chicago' })),
      settingsApi.saves(aSetting({ timeZoneMode: 'Fixed', timeZone: 'EST5EDT', version: 2 })),
    )
    const settings = settingsPage(page)
    await settings.open()

    for (const [search, shown] of [['cst6', 'CST6CDT (Central Time)'], ['mst7', 'MST7MDT (Mountain Time)'], ['pst8', 'PST8PDT (Pacific Time)']]) {
      await settings.at.zone.fill(search)
      await expect(settings.at.zoneOptions).toHaveText([shown])
    }
    await settings.at.zone.fill('eastern time')
    await expect(settings.at.zoneOption(/^EST5EDT \(Eastern Time\)$/)).toBeVisible()
    await settings.pickZone('est5', /^EST5EDT \(Eastern Time\)$/)

    expect(api.last('put', settingsPaths.mine)?.body).toMatchObject({ timeZoneMode: 'Fixed', timeZone: 'EST5EDT' })
    await expect(settings.at.zone).toHaveValue('EST5EDT (Eastern Time)')
  })

  test('a Fixed zone that this browser does not know shows as the picked zone, and the line names it', async ({ page, api }) => {
    const settings = settingsPage(page)
    await settings.browserLacksTheZone('America/Chicago')
    api.mock(settingsApi.are(aSetting({ timeZoneMode: 'Fixed', timeZone: 'America/Chicago' })))

    await settings.open()

    await expect(settings.at.zone).toHaveValue('America / Chicago')
    await expect(settings.at.zoneInUse).toHaveText('New entries use the day in America / Chicago.')
  })

  test('a Fixed zone that this browser does not know stays picked when the person picks it in the list', async ({ page, api }) => {
    const settings = settingsPage(page)
    await settings.browserLacksTheZone('America/Chicago')
    api.mock(
      settingsApi.are(aSetting({ timeZoneMode: 'Fixed', timeZone: 'America/Chicago' })),
      settingsApi.saves(aSetting({ timeZoneMode: 'Fixed', timeZone: 'America/Chicago', version: 2 })),
    )
    await settings.open()

    await settings.pickZone('chicago', /^America \/ Chicago$/)

    expect(api.last('put', settingsPaths.mine)?.body).toMatchObject({ timeZoneMode: 'Fixed', timeZone: 'America/Chicago' })
    await expect(settings.at.zone).toHaveValue('America / Chicago')
    await expect(settings.at.zoneInUse).toHaveText('New entries use the day in America / Chicago.')
  })

  test('says so when the Server does not know the saved zone', async ({ page, api }) => {
    api.mock(settingsApi.are(aSetting({ timeZone: 'Mars/Olympus', timeZoneIsKnown: false })))
    const settings = settingsPage(page)

    await settings.open()

    await expect(settings.at.unknownZone).toBeVisible()
  })
})
