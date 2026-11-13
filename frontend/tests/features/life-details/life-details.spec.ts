import { aLifeDetail, aProposal, lifeDetailsApi, lifeDetailsPaths, noModelProviderMessage } from '@tests/support/api/life-details-api'
import { expect, test } from '@tests/support/fixtures'
import { lifeDetailsPage } from './life-details.tasks'

const nurse = aLifeDetail('lif_1', 'I work as a nurse at Mercy Hospital.', 3)
const flat = aLifeDetail('lif_2', 'I live in a flat on Elm Street.', 1)
const fromAnEntry = { sessionId: 'ses_7', day: '2026-03-03' }
const rowOf = (text: string) => `${text}EditDelete`

test.describe('the life details page', () => {
  test('the sidebar opens the page, which says that the facts go to the model provider', { tag: ['@LD-19', '@LD-17'] }, async ({ page, api }) => {
    api.mock(lifeDetailsApi.are([nurse]))
    const lifeDetails = lifeDetailsPage(page)

    await lifeDetails.openFromTheSidebar()

    await expect(lifeDetails.at.providerNote).toBeVisible()
    await expect(lifeDetails.at.details).toHaveText([rowOf(nurse.text)])
  })

  test('says that the list is empty', { tag: '@LD-4' }, async ({ page }) => {
    const lifeDetails = lifeDetailsPage(page)

    await lifeDetails.open()

    await expect(lifeDetails.at.empty).toBeVisible()
  })

  test('adds a life detail with no model call', { tag: '@LD-4' }, async ({ page, api }) => {
    api.mock(lifeDetailsApi.are([nurse]), { ...lifeDetailsApi.are([]), once: true }, lifeDetailsApi.adds(nurse))
    const lifeDetails = lifeDetailsPage(page)
    await lifeDetails.open()

    await lifeDetails.add(`  ${nurse.text} `)

    await expect(lifeDetails.at.toast('Life detail added')).toBeVisible()
    await expect(lifeDetails.at.details).toHaveText([rowOf(nurse.text)])
    expect(api.last('post', lifeDetailsPaths.list)?.body).toEqual({ text: nurse.text })
    expect(api.all('post', lifeDetailsPaths.updates)).toEqual([])
  })

  test('a refused add shows the reason on the field, and no toast', { tag: '@LD-4' }, async ({ page, api }) => {
    const message = 'You can keep up to 100 life details. Delete one, then add this one.'
    api.mock(lifeDetailsApi.addRefuses(message))
    const lifeDetails = lifeDetailsPage(page)
    await lifeDetails.open()

    await lifeDetails.add('I have a dog named Max.')

    await expect(lifeDetails.at.fieldMessage(message)).toBeVisible()
    await expect(lifeDetails.at.textField).toHaveValue('I have a dog named Max.')
    expect(await lifeDetails.at.toasts.count()).toBe(0)
  })

  test('edits a life detail with the version that the page read', { tag: '@LD-4' }, async ({ page, api }) => {
    const edited = { ...nurse, text: 'I work as a nurse at St. Luke.', version: 4 }
    api.mock(lifeDetailsApi.are([edited]), { ...lifeDetailsApi.are([nurse]), once: true }, lifeDetailsApi.updates(edited))
    const lifeDetails = lifeDetailsPage(page)
    await lifeDetails.open()

    await lifeDetails.edit(nurse.id, nurse.text, edited.text)

    await expect(lifeDetails.at.toast('Life detail saved')).toBeVisible()
    await expect(lifeDetails.at.details).toHaveText([rowOf(edited.text)])
    expect(api.last('put', lifeDetailsPaths.one(nurse.id))?.body).toEqual({ text: edited.text, version: 3 })
  })

  test('deletes a life detail after a confirm, and the focus goes to the heading', { tag: '@LD-4' }, async ({ page, api }) => {
    api.mock(lifeDetailsApi.are([flat]), { ...lifeDetailsApi.are([nurse, flat]), once: true }, lifeDetailsApi.deletes(nurse.id))
    const lifeDetails = lifeDetailsPage(page)
    await lifeDetails.open()

    await lifeDetails.remove(nurse.id, nurse.text)

    await expect(lifeDetails.at.toast('Life detail deleted')).toBeVisible()
    await expect(lifeDetails.at.details).toHaveText([rowOf(flat.text)])
    await expect(lifeDetails.at.heading).toBeFocused()
    expect(api.last('delete', lifeDetailsPaths.one(nurse.id))?.query.get('ifVersion')).toBe('3')
  })

  test('an update says that Recall reads it, then clears the field and shows the proposals', { tag: '@LD-5' }, async ({ page, api }) => {
    let answer!: () => void
    const held = new Promise<void>((resolve) => {
      answer = resolve
    })
    const proposal = aProposal.change('ldp_1', nurse, 'I work as a nurse at St. Luke.')
    api.mock(lifeDetailsApi.are([nurse], [proposal]), { ...lifeDetailsApi.are([nurse]), once: true }, { ...lifeDetailsApi.proposes([proposal]), heldUntil: held })
    const lifeDetails = lifeDetailsPage(page)
    await lifeDetails.open()

    await lifeDetails.sendUpdate('I moved to St. Luke last week.')

    await expect(lifeDetails.at.reading).toBeVisible()
    await expect(lifeDetails.at.update).toHaveAttribute('readonly', '')
    await expect(lifeDetails.at.proposals).toHaveCount(0)
    answer()
    await expect(lifeDetails.at.outcome('Recall proposes 1 change. Accept or reject it below.')).toBeVisible()
    await expect(lifeDetails.at.update).toHaveValue('')
    await expect(lifeDetails.at.proposal('New: I work as a nurse at St. Luke.')).toBeVisible()
    await expect(lifeDetails.at.details).toHaveText([rowOf(nurse.text)])
    expect(api.last('post', lifeDetailsPaths.updates)?.body).toEqual({ words: 'I moved to St. Luke last week.' })
  })

  test('Propose changes ends at the right edge of the field, as Done of the journal does', { tag: '@LD-5' }, async ({ page }) => {
    const lifeDetails = lifeDetailsPage(page)

    await lifeDetails.open()

    const field = (await lifeDetails.at.update.boundingBox())!
    const button = (await lifeDetails.at.propose.boundingBox())!
    expect(button.x + button.width).toBeCloseTo(field.x + field.width, 0)
  })

  test('with no model provider, an update tells the person to ask an Admin and keeps the words', { tag: '@LD-6' }, async ({ page, api }) => {
    api.mock(lifeDetailsApi.updateIsRefused(noModelProviderMessage))
    const lifeDetails = lifeDetailsPage(page)
    await lifeDetails.open()

    await lifeDetails.proposeUpdate('I started a new job at Mercy Hospital.')

    await expect(lifeDetails.at.updateMessage(noModelProviderMessage)).toBeVisible()
    await expect(lifeDetails.at.update).toHaveValue('I started a new job at Mercy Hospital.')
    await expect(lifeDetails.at.update).toBeFocused()
    expect(await lifeDetails.at.toasts.count()).toBe(0)
  })

  test('an accept of a change sends the words that the person edited, and the list shows them', { tag: ['@LD-11', '@LD-13'] }, async ({ page, api }) => {
    const proposal = aProposal.change('ldp_1', nurse, 'I work at St. Luke.', fromAnEntry)
    const accepted = { ...nurse, text: 'I work as a nurse at St. Luke.', version: 4 }
    api.mock(lifeDetailsApi.are([accepted]), { ...lifeDetailsApi.are([nurse], [proposal]), once: true }, lifeDetailsApi.accepts(proposal.id))
    const lifeDetails = lifeDetailsPage(page)
    await lifeDetails.open()

    await lifeDetails.accept(proposal.id, `the change to “${nurse.text}”`, accepted.text)

    await expect(lifeDetails.at.toast('Life detail changed')).toBeVisible()
    await expect(lifeDetails.at.proposals).toHaveCount(0)
    await expect(lifeDetails.at.details).toHaveText([rowOf(accepted.text)])
    await expect(lifeDetails.at.heading).toBeFocused()
    expect(api.last('post', lifeDetailsPaths.accept(proposal.id))?.body).toEqual({ text: accepted.text })
  })

  test('an accept of a removal asks first, and sends no words', { tag: '@LD-11' }, async ({ page, api }) => {
    const proposal = aProposal.remove('ldp_2', flat)
    api.mock(lifeDetailsApi.are([nurse]), { ...lifeDetailsApi.are([nurse, flat], [proposal]), once: true }, lifeDetailsApi.accepts(proposal.id))
    const lifeDetails = lifeDetailsPage(page)
    await lifeDetails.open()

    await lifeDetails.acceptRemoval(proposal.id, `the removal of “${flat.text}”`)

    await expect(lifeDetails.at.toast('Life detail removed')).toBeVisible()
    await expect(lifeDetails.at.details).toHaveText([rowOf(nurse.text)])
    expect(api.last('post', lifeDetailsPaths.accept(proposal.id))?.body).toEqual({ text: null })
  })

  test('a reject deletes the proposal, and the life details stay', { tag: '@LD-11' }, async ({ page, api }) => {
    const proposal = aProposal.add('ldp_3', 'I have a dog named Max.')
    api.mock(lifeDetailsApi.are([nurse]), { ...lifeDetailsApi.are([nurse], [proposal]), once: true }, lifeDetailsApi.rejects(proposal.id))
    const lifeDetails = lifeDetailsPage(page)
    await lifeDetails.open()

    await lifeDetails.reject(proposal.id, `the new life detail “${proposal.text}”`)

    await expect(lifeDetails.at.toast('Proposal rejected')).toBeVisible()
    await expect(lifeDetails.at.proposals).toHaveCount(0)
    await expect(lifeDetails.at.details).toHaveText([rowOf(nurse.text)])
    expect(api.all('post', lifeDetailsPaths.accept(proposal.id))).toEqual([])
  })

  test('a proposal of Cleanup links to its entry with its day, and a proposal of an update says so', { tag: ['@LD-19', '@zone'] }, async ({ page, api }) => {
    api.mock(
      lifeDetailsApi.are(
        [nurse, flat],
        [aProposal.change('ldp_1', nurse, 'I work at St. Luke.', fromAnEntry), aProposal.remove('ldp_2', flat), aProposal.add('ldp_3', 'I have a dog named Max.')],
      ),
    )
    const lifeDetails = lifeDetailsPage(page)

    await lifeDetails.open()

    await expect(lifeDetails.at.proposals).toHaveText([
      `Change a life detailNow: ${nurse.text}New: I work at St. Luke.From your entry of March 3, 2026AcceptReject`,
      `Remove a life detail${flat.text}From an updateAcceptReject`,
      'Add a life detailI have a dog named Max.From an updateAcceptReject',
    ])
    await expect(lifeDetails.at.sourceLink('From your entry of March 3, 2026')).toHaveAttribute('href', '/sessions/ses_7')
  })

  test('a long fact with no spaces stays in the page on a phone', { tag: '@LD-19' }, async ({ page, api }) => {
    await page.setViewportSize({ width: 390, height: 844 })
    const long = aLifeDetail('lif_3', 'W'.repeat(500))
    api.mock(lifeDetailsApi.are([long], [aProposal.change('ldp_1', long, 'M'.repeat(500), fromAnEntry)]))
    const lifeDetails = lifeDetailsPage(page)

    await lifeDetails.open()

    const start = `${'W'.repeat(40)}…`
    for (const button of [lifeDetails.at.edit(start), lifeDetails.at.reject(`the change to “${start}”`)]) {
      const box = (await button.boundingBox())!
      expect(box.x).toBeGreaterThanOrEqual(0)
      expect(box.x + box.width).toBeLessThanOrEqual(390)
    }
    expect(await lifeDetails.sideScrollRange()).toBe(0)
  })
})
