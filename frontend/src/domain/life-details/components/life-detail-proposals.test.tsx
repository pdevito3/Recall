import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { createMemoryHistory, createRouter, RouterProvider } from '@tanstack/react-router'
import { afterEach, expect, test } from 'vitest'
import { commands, userEvent } from 'vitest/browser'
import { render } from 'vitest-browser-react'

import type { LifeDetailDto } from '@/api/generated/models/types/life-detail-dto'
import type { LifeDetailProposalDto } from '@/api/generated/models/types/life-detail-proposal-dto'
import { toastQueue } from '@/components/notification'
import { Toaster } from '@/components/toaster'
import { routeTree } from '@/routeTree.gen'
import type { Answer } from '@/test/answer'
import { signedInMember } from '@/test/session'

const nurse: LifeDetailDto = { id: 'lif_1', text: 'I work as a nurse at Mercy Hospital.', version: 3 }

const change: LifeDetailProposalDto = {
  id: 'ldp_1',
  kind: 'Change',
  targetId: nurse.id,
  targetText: nurse.text,
  text: 'I work at St. Luke.',
  sourceSessionId: 'ses_7',
  sourceJournalingDay: '2026-03-03',
}
const dog: LifeDetailProposalDto = {
  id: 'ldp_2',
  kind: 'Add',
  targetId: null,
  targetText: null,
  text: 'I have a dog.',
  sourceSessionId: null,
  sourceJournalingDay: null,
}

const overviewOf = (details: LifeDetailDto[], proposals: LifeDetailProposalDto[]): Answer => ({
  method: 'GET',
  path: '/api/v1/life-details',
  body: { details, proposals },
})

const refusal = (field: string, message: string) => ({
  type: 'https://tools.ietf.org/html/rfc4918#section-11.2',
  title: 'One or more validation errors occurred.',
  status: 422,
  errors: { [field]: [message] },
})

const noModelProvider =
  'No model provider is active, so Recall cannot read your update. Ask an Admin to connect a model provider, pick a model, and make it active.'

afterEach(() => toastQueue.clear())

async function renderLifeDetails(proposals: LifeDetailProposalDto[] = []) {
  await commands.answerRequests([...signedInMember, overviewOf([nurse], proposals)])
  const history = createMemoryHistory({ initialEntries: ['/life-details'] })
  const router = createRouter({ routeTree, history })
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const screen = await render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
      <Toaster />
    </QueryClientProvider>,
  )
  return { screen, router }
}

test('@LD-6 with no model provider, an update shows the reason under the field and keeps the words', async () => {
  // Arrange
  const { screen } = await renderLifeDetails()
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse], []),
    { method: 'POST', path: '/api/v1/life-details/updates', status: 422, body: refusal('words', noModelProvider) },
  ])
  const field = screen.getByRole('textbox', { name: 'Tell Recall what changed' })
  await userEvent.fill(field, 'I started a new job at St. Luke.')

  // Act
  await userEvent.click(screen.getByRole('button', { name: 'Propose changes' }))

  // Assert
  await expect.element(screen.getByText(noModelProvider)).toBeVisible()
  await expect.element(field).toHaveValue('I started a new job at St. Luke.')
  await expect.element(field).toHaveAttribute('aria-invalid', 'true')
  await expect.element(field).toHaveFocus()
  await expect.element(screen.getByRole('alertdialog')).not.toBeInTheDocument()
})

test('@LD-6 a fault of the Server keeps the words and shows its message above the button', async () => {
  // Arrange
  const { screen } = await renderLifeDetails()
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse], []),
    {
      method: 'POST',
      path: '/api/v1/life-details/updates',
      status: 500,
      body: { title: 'An error occurred while processing your request.', status: 500, detail: 'The update did not go through. Try again.' },
    },
  ])
  const field = screen.getByRole('textbox', { name: 'Tell Recall what changed' })
  await userEvent.fill(field, 'I started a new job at St. Luke.')

  // Act
  await userEvent.click(screen.getByRole('button', { name: 'Propose changes' }))

  // Assert
  await expect.element(screen.getByRole('alert').getByText('The update did not go through. Try again.')).toBeVisible()
  await expect.element(field).toHaveValue('I started a new job at St. Luke.')
})

test('@LD-5 an update with nothing new clears the field and says that Recall proposes no change', async () => {
  // Arrange
  const { screen } = await renderLifeDetails()
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse], []),
    { method: 'POST', path: '/api/v1/life-details/updates', body: { proposals: [] } },
  ])
  const field = screen.getByRole('textbox', { name: 'Tell Recall what changed' })
  await userEvent.fill(field, '  I still work at Mercy Hospital. ')
  await commands.takeSentRequests()

  // Act
  await userEvent.click(screen.getByRole('button', { name: 'Propose changes' }))

  // Assert
  await expect.element(screen.getByText('Recall found nothing new in your update, so it proposes no change.')).toBeVisible()
  await expect.element(field).toHaveValue('')
  const sent = (await commands.takeSentRequests()).filter((request) => request.method === 'POST')
  expect(sent).toEqual([{ method: 'POST', path: '/api/v1/life-details/updates', body: { words: 'I still work at Mercy Hospital.' } }])
})

test('@LD-5 an empty update asks for the words and sends nothing', async () => {
  // Arrange
  const { screen } = await renderLifeDetails()
  await commands.takeSentRequests()

  // Act
  await userEvent.click(screen.getByRole('button', { name: 'Propose changes' }))

  // Assert
  await expect.element(screen.getByText('Please say or type what changed.')).toBeVisible()
  expect(await commands.takeSentRequests()).toEqual([])
})

test('@LD-19 each proposal shows its kind, its words, and its source: the entry with its day, or an update', async () => {
  // Act
  const { screen } = await renderLifeDetails([change, dog])

  // Assert
  const proposals = screen.getByRole('list', { name: 'Proposed changes' })
  const first = proposals.getByRole('listitem').nth(0)
  await expect.element(first.getByText('Change a life detail')).toBeVisible()
  await expect.element(first.getByText(`Now: ${nurse.text}`)).toBeVisible()
  await expect.element(first.getByText('New: I work at St. Luke.')).toBeVisible()
  await expect.element(first.getByRole('link', { name: 'From your entry of March 3, 2026' })).toHaveAttribute('href', '/sessions/ses_7')
  const second = proposals.getByRole('listitem').nth(1)
  await expect.element(second.getByText('Add a life detail')).toBeVisible()
  await expect.element(second.getByText('I have a dog.')).toBeVisible()
  await expect.element(second.getByText('From an update')).toBeVisible()
})

test('@LD-13 the accept of an add opens the words for an edit, and sends the edited words', async () => {
  // Arrange
  const { screen } = await renderLifeDetails([dog])
  await userEvent.click(screen.getByRole('button', { name: 'Accept the new life detail “I have a dog.”' }))
  const dialog = screen.getByRole('dialog')
  const words = dialog.getByRole('textbox', { name: 'Life detail' })
  await expect.element(words).toHaveValue('I have a dog.')
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse, { id: 'lif_2', text: 'I have a dog named Max.', version: 1 }], []),
    { method: 'POST', path: '/api/v1/life-detail-proposals/ldp_2/accept', status: 204 },
  ])
  await userEvent.fill(words, ' I have a dog named Max. ')
  await commands.takeSentRequests()

  // Act
  await userEvent.click(dialog.getByRole('button', { name: 'Accept' }))

  // Assert
  await expect.element(screen.getByText('Life detail added')).toBeVisible()
  await expect.element(screen.getByRole('list', { name: 'Your life details' }).getByText('I have a dog named Max.')).toBeVisible()
  await expect.element(screen.getByRole('list', { name: 'Proposed changes' })).not.toBeInTheDocument()
  await expect.element(screen.getByRole('heading', { level: 1, name: 'Life details' })).toHaveFocus()
  const sent = (await commands.takeSentRequests()).filter((request) => request.method === 'POST')
  expect(sent).toEqual([{ method: 'POST', path: '/api/v1/life-detail-proposals/ldp_2/accept', body: { text: 'I have a dog named Max.' } }])
})

test('@LD-13 an edit of the words past the limit says the limit and sends no accept', async () => {
  // Arrange
  const { screen } = await renderLifeDetails([change])
  await userEvent.click(screen.getByRole('button', { name: `Accept the change to “${nurse.text}”` }))
  const dialog = screen.getByRole('dialog')
  await userEvent.fill(dialog.getByRole('textbox', { name: 'Life detail' }), 'x'.repeat(501))
  await commands.takeSentRequests()

  // Act
  await userEvent.click(dialog.getByRole('button', { name: 'Accept' }))

  // Assert
  await expect.element(dialog.getByText('Use 500 characters or fewer.')).toBeVisible()
  expect(await commands.takeSentRequests()).toEqual([])
})

test('@LD-11 a refused accept keeps the dialog open with the reason on the words', async () => {
  // Arrange
  const message = 'You can keep up to 100 life details. Delete one, then add this one.'
  const { screen } = await renderLifeDetails([dog])
  await userEvent.click(screen.getByRole('button', { name: 'Accept the new life detail “I have a dog.”' }))
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse], [dog]),
    { method: 'POST', path: '/api/v1/life-detail-proposals/ldp_2/accept', status: 422, body: refusal('text', message) },
  ])
  const dialog = screen.getByRole('dialog')

  // Act
  await userEvent.click(dialog.getByRole('button', { name: 'Accept' }))

  // Assert
  await expect.element(dialog.getByText(message)).toBeVisible()
  await expect.element(dialog.getByRole('textbox', { name: 'Life detail' })).toHaveValue('I have a dog.')
  await expect.element(screen.getByText('Life detail added')).not.toBeInTheDocument()
})

test('@LD-11 an accept of a proposal that is no longer open says so, and the list drops it', async () => {
  // Arrange
  const { screen } = await renderLifeDetails([dog])
  await userEvent.click(screen.getByRole('button', { name: 'Accept the new life detail “I have a dog.”' }))
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse], []),
    {
      method: 'POST',
      path: '/api/v1/life-detail-proposals/ldp_2/accept',
      status: 404,
      body: { title: 'The specified resource was not found.', status: 404, detail: 'The life detail proposal was not found.' },
    },
  ])

  // Act
  await userEvent.click(screen.getByRole('dialog').getByRole('button', { name: 'Accept' }))

  // Assert
  await expect.element(screen.getByText('This proposal is no longer open. The list shows the proposals that are open now.')).toBeVisible()
  await expect.element(screen.getByRole('list', { name: 'Proposed changes' })).not.toBeInTheDocument()
  await expect.element(screen.getByRole('heading', { level: 1, name: 'Life details' })).toHaveFocus()
})

test('@LD-5 the result line of an update is a live region before its words come, and it says the result', async () => {
  // Arrange
  const { screen } = await renderLifeDetails()
  const update = screen.getByRole('region', { name: 'Tell Recall what changed' })
  const result = update.getByRole('status')
  await expect.element(result).toBeInTheDocument()
  const regionBefore = result.element()
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse], []),
    { method: 'POST', path: '/api/v1/life-details/updates', body: { proposals: [] } },
  ])
  await userEvent.fill(update.getByRole('textbox', { name: 'Tell Recall what changed' }), 'I still work at Mercy Hospital.')

  // Act
  await userEvent.click(update.getByRole('button', { name: 'Propose changes' }))

  // Assert
  await expect.element(result).toHaveTextContent('Recall found nothing new in your update, so it proposes no change.')
  expect(result.element()).toBe(regionBefore)
})

test('@LD-5 the result of an update goes when its proposals are gone', async () => {
  // Arrange
  const { screen } = await renderLifeDetails()
  await expect.element(screen.getByRole('list', { name: 'Your life details' })).toBeVisible()
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse], [dog]),
    { method: 'POST', path: '/api/v1/life-details/updates', body: { proposals: [dog] } },
  ])
  await userEvent.fill(screen.getByRole('textbox', { name: 'Tell Recall what changed' }), 'We got a dog.')
  await userEvent.click(screen.getByRole('button', { name: 'Propose changes' }))
  const outcome = 'Recall proposes 1 change. Accept or reject it below.'
  await expect.element(screen.getByText(outcome)).toBeVisible()
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse], []),
    { method: 'DELETE', path: '/api/v1/life-detail-proposals/ldp_2', status: 204 },
  ])

  // Act
  await userEvent.click(screen.getByRole('button', { name: 'Reject the new life detail “I have a dog.”' }))

  // Assert
  await expect.element(screen.getByText('Proposal rejected')).toBeVisible()
  await expect.element(screen.getByText(outcome)).not.toBeInTheDocument()
})

test('@LD-11 a reject of a proposal that is no longer open says so in one toast, and the list drops it', async () => {
  // Arrange
  const notFound = 'The life detail proposal was not found.'
  const { screen } = await renderLifeDetails([dog])
  const reject = screen.getByRole('button', { name: 'Reject the new life detail “I have a dog.”' })
  await expect.element(reject).toBeVisible()
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse], []),
    {
      method: 'DELETE',
      path: '/api/v1/life-detail-proposals/ldp_2',
      status: 404,
      body: { title: 'The specified resource was not found.', status: 404, detail: notFound },
    },
  ])

  // Act
  await userEvent.click(reject)

  // Assert
  await expect.element(screen.getByText('This proposal is no longer open. The list shows the proposals that are open now.')).toBeVisible()
  await expect.element(screen.getByRole('list', { name: 'Proposed changes' })).not.toBeInTheDocument()
  expect(document.body.textContent).not.toContain(notFound)
  expect(screen.getByRole('alertdialog').elements()).toHaveLength(1)
})

test('@LD-19 the buttons of a proposal of a long life detail name it by its start, not by all of its words', async () => {
  // Arrange
  const long: LifeDetailDto = { id: 'lif_3', text: `I work as a nurse at Mercy Hospital on the night shift, ${'and more '.repeat(50)}`.trim(), version: 1 }

  // Act
  const { screen } = await renderLifeDetails([{ ...change, targetId: long.id, targetText: long.text }])

  // Assert
  const row = screen.getByRole('list', { name: 'Proposed changes' }).getByRole('listitem')
  const name = 'the change to “I work as a nurse at Mercy Hospital on…”'
  await expect.element(row.getByRole('button', { name: `Accept ${name}`, exact: true })).toBeVisible()
  await expect.element(row.getByRole('button', { name: `Reject ${name}`, exact: true })).toBeVisible()
})

test('@LD-19 a life detail in a right-to-left script keeps its own direction after the Now: and New: words', async () => {
  // Arrange
  const now = 'אני עובדת כאחות בבית החולים.'
  const next = 'אני עובדת בסנט לוק.'

  // Act
  const { screen } = await renderLifeDetails([{ ...change, targetText: now, text: next }])

  // Assert
  const row = screen.getByRole('list', { name: 'Proposed changes' }).getByRole('listitem')
  for (const words of [now, next]) {
    const fact = row.getByText(words, { exact: true })
    await expect.element(fact).toBeVisible()
    expect(getComputedStyle(fact.element()).direction).toBe('rtl')
  }
  expect(getComputedStyle(row.getByText(`Now: ${now}`).element()).direction).toBe('ltr')
})

test('@LD-19 each proposal has a heading with its kind', async () => {
  // Act
  const { screen } = await renderLifeDetails([change, dog])

  // Assert
  const proposals = screen.getByRole('list', { name: 'Proposed changes' })
  await expect.element(proposals.getByRole('heading', { level: 3, name: 'Change a life detail' })).toBeVisible()
  await expect.element(proposals.getByRole('heading', { level: 3, name: 'Add a life detail' })).toBeVisible()
})
