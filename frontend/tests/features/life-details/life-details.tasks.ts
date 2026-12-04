import { expect, type Page } from '@playwright/test'
import { lifeDetailsPaths } from '@tests/support/api/life-details-api'
import { lifeDetails } from './life-details.locators'

const answered = (page: Page, method: string, path: string) =>
  page.waitForResponse((r) => r.request().method() === method && new URL(r.url()).pathname === path)

export function lifeDetailsPage(page: Page) {
  const at = lifeDetails(page)

  return {
    at,

    async open() {
      await page.goto('/life-details')
      await expect(at.heading).toBeVisible()
    },

    async openFromTheSidebar() {
      await page.goto('/')
      await expect(at.journalHeading).toBeVisible()
      await at.nav.click()
      await expect(at.heading).toBeVisible()
    },

    sideScrollRange: () => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth),

    async add(text: string) {
      await at.add.click()
      await at.textField.fill(text)
      const added = answered(page, 'POST', lifeDetailsPaths.list)
      await at.save.click()
      await added
    },

    async edit(id: string, from: string, to: string) {
      await at.edit(from).click()
      await at.textField.fill(to)
      const saved = answered(page, 'PUT', lifeDetailsPaths.one(id))
      await at.save.click()
      await saved
    },

    async remove(id: string, text: string) {
      await at.remove(text).click()
      const deleted = answered(page, 'DELETE', lifeDetailsPaths.one(id))
      await at.confirmDelete.click()
      await deleted
    },

    /** Types the update and sends it. It does not wait for the answer, so a test can see the wait. */
    async sendUpdate(words: string) {
      await at.update.fill(words)
      await at.propose.click()
    },

    async proposeUpdate(words: string) {
      const proposed = answered(page, 'POST', lifeDetailsPaths.updates)
      await this.sendUpdate(words)
      await proposed
    },

    /** Accepts an Add or a Change, with the words of the User in place of the proposed words when the test gives them. */
    async accept(id: string, name: string, words?: string) {
      await at.accept(name).click()
      if (words !== undefined) await at.acceptedText.fill(words)
      const accepted = answered(page, 'POST', lifeDetailsPaths.accept(id))
      await at.confirmAccept.click()
      await accepted
    },

    async acceptRemoval(id: string, name: string) {
      await at.accept(name).click()
      const accepted = answered(page, 'POST', lifeDetailsPaths.accept(id))
      await at.confirmRemove.click()
      await accepted
    },

    async reject(id: string, name: string) {
      const rejected = answered(page, 'DELETE', lifeDetailsPaths.proposal(id))
      await at.reject(name).click()
      await rejected
    },
  }
}
