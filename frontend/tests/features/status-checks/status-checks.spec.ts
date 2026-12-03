import { membershipPaths } from '@tests/support/api/membership-api'
import { actorSubject } from '@tests/support/auth/actors'
import { expect, test } from '@tests/support/fixtures'
import { statusChecksPage } from './status-checks.tasks'

const fileStoreStatus = '/api/v1/file-store/status'
const jobsStatus = '/api/v1/recordings/status'

test.describe('an open tab with no fault', () => {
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
