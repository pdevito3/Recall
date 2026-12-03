import { sessionsApi, sessionsPaths } from '@tests/support/api/sessions-api'
import { aProblem } from '@tests/support/builders/problem-details-builder'
import { aSession } from '@tests/support/builders/session-builder'
import { expect, test } from '@tests/support/fixtures'
import { faultReferencePage } from './fault-reference.tasks'

const traceId = '4bf92f3577b34da6a3ce929d0e0e4736'

test.describe('a fault of the Server', () => {
  for (const status of [500, 503, 507]) {
    test(`a ${status} shows its reference in the page that did not load`, async ({ page, api }) => {
      api.mock(sessionsApi.oneFails('ses_1', aProblem().withStatus(status).tracedAs(traceId).saying('The database is busy.')))
      const entry = faultReferencePage(page)

      await entry.openEntryThatFails('ses_1')

      await expect(entry.at.referenceIn(entry.at.loadFailure)).toHaveText('Reference 4bf92f35Copy')
    })
  }

  test('a failed delete shows its reference in the error toast', async ({ page, api }) => {
    const session = aSession().build()
    const fault = aProblem().withStatus(507).tracedAs(traceId).saying('The disk of the Server is full.').build()
    api.mock(sessionsApi.oneIs(session), { method: 'delete', path: sessionsPaths.one(session.id), status: 507, body: fault })
    const entry = faultReferencePage(page)
    await entry.openEntry(session.id)

    await entry.deleteEntry(session.id)

    await expect(entry.at.referenceIn(entry.at.toast('The disk of the Server is full.'))).toHaveText('Reference 4bf92f35Copy')
  })

  test('Copy puts the whole trace id on the clipboard, which the logs of the Server hold', async ({ page, context, api }) => {
    await context.grantPermissions(['clipboard-read', 'clipboard-write'])
    api.mock(sessionsApi.oneFails('ses_1', aProblem().tracedAs(traceId).saying('The database is busy.')))
    const entry = faultReferencePage(page)
    await entry.openEntryThatFails('ses_1')

    await entry.copyReferenceIn(entry.at.loadFailure)

    await expect.poll(() => entry.clipboardText()).toBe(traceId)
  })

  test('a refusal shows no reference, because the person can act on its message', async ({ page, api }) => {
    const session = aSession().build()
    const refusal = aProblem().forbidden('You cannot delete this entry.').tracedAs(traceId).build()
    api.mock(sessionsApi.oneIs(session), { method: 'delete', path: sessionsPaths.one(session.id), status: 403, body: refusal })
    const entry = faultReferencePage(page)
    await entry.openEntry(session.id)

    await entry.deleteEntry(session.id)

    await expect(entry.at.toast('You cannot delete this entry.')).toBeVisible()
    expect(await entry.at.referenceIn(entry.at.toast('You cannot delete this entry.')).count()).toBe(0)
  })
})
