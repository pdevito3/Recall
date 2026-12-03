import { fileStoreApi } from '@tests/support/api/file-store-api'
import { membershipPaths } from '@tests/support/api/membership-api'
import { recordingsApi } from '@tests/support/api/recordings-api'
import { actorSubject } from '@tests/support/auth/actors'
import { expect, test } from '@tests/support/fixtures'
import { statusChecksPage } from './status-checks.tasks'

const fileStoreStatus = '/api/v1/file-store/status'
const jobsStatus = '/api/v1/recordings/status'
const minutes = (count: number) => count * 60_000

test.describe('an open tab with no fault', () => {
  test('does not ask the Server for the state of the file store and the jobs again and again', async ({ page, api }) => {
    const tab = statusChecksPage(page)
    await tab.openTheJournalWithAClock()

    await tab.leaveTheTabOpenFor(minutes(5))

    expect(api.all('get', fileStoreStatus)).toHaveLength(1)
    expect(api.all('get', jobsStatus)).toHaveLength(1)
  })

  test('asks for the membership of the person once while the person goes from page to page', async ({ page, api }) => {
    const tab = statusChecksPage(page)
    await tab.openTheJournalWithAClock()

    await tab.goTo('People')
    await tab.goTo('Settings')
    await tab.goToTheJournal()

    expect(api.all('get', membershipPaths.userOf(actorSubject))).toHaveLength(1)
    expect(api.all('get', fileStoreStatus)).toHaveLength(1)
    expect(api.all('get', jobsStatus)).toHaveLength(1)
  })
})

test.describe('an open tab with a fault', () => {
  test('takes the file store notice away when the store takes writes again', async ({ page, api }) => {
    api.mock(fileStoreApi.refusesWrites())
    const tab = statusChecksPage(page)
    await tab.openTheJournalWithAClock()
    await expect(tab.at.fileStoreNotice).toBeVisible()

    api.mock(fileStoreApi.takesWrites())
    await tab.leaveTheTabOpenFor(minutes(1))

    await expect(tab.at.fileStoreNotice).toHaveCount(0)
  })

  test('takes the notice of the stopped jobs away when the jobs run again', async ({ page, api }) => {
    api.mock(recordingsApi.jobsStopped('The background work stopped. The Owner must restart the server.'))
    const tab = statusChecksPage(page)
    await tab.openTheJournalWithAClock()
    await expect(tab.at.backgroundWorkNotice).toBeVisible()

    api.mock(recordingsApi.jobsRun())
    await tab.leaveTheTabOpenFor(minutes(1))

    await expect(tab.at.backgroundWorkNotice).toHaveCount(0)
  })
})
