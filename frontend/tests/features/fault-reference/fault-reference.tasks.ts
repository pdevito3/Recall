import { expect, type Locator, type Page } from '@playwright/test'
import { sessionsPaths } from '@tests/support/api/sessions-api'
import { faultReference } from './fault-reference.locators'

// A page open loads about 350 modules from the Vite dev server. On a busy machine that took up to 20 s.
const firstPaintMs = 30_000

export function faultReferencePage(page: Page) {
  const at = faultReference(page)

  return {
    at,

    async openEntryThatFails(id: string) {
      await page.goto(`/sessions/${id}`)
      await expect(at.loadFailure).toBeVisible({ timeout: firstPaintMs })
    },

    async openEntry(id: string) {
      await page.goto(`/sessions/${id}`)
      await expect(at.heading).toBeVisible({ timeout: firstPaintMs })
    },

    async deleteEntry(id: string) {
      const answered = page.waitForResponse((r) => r.request().method() === 'DELETE' && new URL(r.url()).pathname === sessionsPaths.one(id))
      await at.deleteButton.click()
      await at.confirmDelete.click()
      await answered
    },

    async copyReferenceIn(place: Locator) {
      await at.copyIn(place).click()
      await expect(at.copiedToast).toBeVisible()
    },

    clipboardText: () => page.evaluate(() => navigator.clipboard.readText()),
  }
}
