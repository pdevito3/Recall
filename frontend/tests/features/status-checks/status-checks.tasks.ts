import { expect, type Page } from '@playwright/test'
import { statusChecks } from './status-checks.locators'

// On a busy machine, a page open can take more than the 5 s of an assertion.
const firstPaintMs = 30_000

export function statusChecksPage(page: Page) {
  const at = statusChecks(page)

  return {
    at,

    /** Opens the journal with a clock that the test moves, so an idle tab can sit for minutes in no time. */
    async openTheJournalWithAClock() {
      await page.clock.install()
      await page.goto('/')
      await expect(at.composer).toBeVisible({ timeout: firstPaintMs })
    },

    async leaveTheTabOpenFor(ms: number) {
      await page.clock.runFor(ms)
    },

    async goTo(link: 'People' | 'Settings') {
      await at.navigationLink(link).click()
      await expect(at.pageHeading).toHaveText(link)
    },

    async goToTheJournal() {
      await at.navigationLink('Journal').click()
      await expect(at.composer).toBeVisible()
    },
  }
}
