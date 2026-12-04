import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { createMemoryHistory, createRouter, RouterProvider } from '@tanstack/react-router'
import { afterEach, expect, test } from 'vitest'
import { commands, userEvent } from 'vitest/browser'
import { render } from 'vitest-browser-react'

import type { LifeDetailDto } from '@/api/generated/models/types/life-detail-dto'
import { toastQueue } from '@/components/notification'
import { Toaster } from '@/components/toaster'
import { routeTree } from '@/routeTree.gen'
import type { Answer } from '@/test/answer'
import { signedInMember } from '@/test/session'

const nurse: LifeDetailDto = { id: 'lif_1', text: 'I work as a nurse at Mercy Hospital.', version: 3 }
const flat: LifeDetailDto = { id: 'lif_2', text: 'I live in a flat on Elm Street.', version: 1 }

const overviewOf = (details: LifeDetailDto[]): Answer => ({ method: 'GET', path: '/api/v1/life-details', body: { details, proposals: [] } })

const staleVersion = {
  type: 'urn:recall:problem:stale-version',
  title: 'The record changed after you loaded it.',
  status: 409,
  detail: 'This record changed after you loaded it. Reload it, then make your change again.',
  errors: { version: ['This record changed after you loaded it. Reload it, then make your change again.'] },
}

afterEach(() => toastQueue.clear())

async function renderLifeDetails(details = [nurse, flat]) {
  await commands.answerRequests([...signedInMember, overviewOf(details)])
  const router = createRouter({ routeTree, history: createMemoryHistory({ initialEntries: ['/life-details'] }) })
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
      <Toaster />
    </QueryClientProvider>,
  )
}

test('@LD-17 the page says that each life detail goes to the model provider that an Admin connected', async () => {
  // Act
  const screen = await renderLifeDetails()

  // Assert
  await expect
    .element(screen.getByText(/Cleanup and Summaries read them to understand your entries, so each one goes to the model provider that an Admin connected\.$/))
    .toBeVisible()
})

test('@LD-21 the update field tells the person that a Cleanup of an entry can propose a change, except a Cleanup on the iPhone', async () => {
  // Act
  const screen = await renderLifeDetails()

  // Assert
  const hint = 'You can also say it in an entry, then run Cleanup on that entry. A Cleanup that runs on your iPhone does not propose changes.'
  await expect.element(screen.getByText(hint, { exact: false })).toBeVisible()
  await expect.element(screen.getByRole('textbox', { name: 'Tell Recall what changed' })).toHaveAccessibleDescription(expect.stringContaining(hint))
})

test('@LD-4 the list shows each life detail, oldest first, as the Server gives them', async () => {
  // Act
  const screen = await renderLifeDetails()

  // Assert
  const list = screen.getByRole('list', { name: 'Your life details' })
  await expect.element(list.getByRole('listitem').nth(0)).toHaveTextContent(`${nurse.text}EditDelete`)
  await expect.element(list.getByRole('listitem').nth(1)).toHaveTextContent(`${flat.text}EditDelete`)
})

test('@LD-4 an add of more characters than the limit says the limit and sends nothing', async () => {
  // Arrange
  const screen = await renderLifeDetails()
  await userEvent.click(screen.getByRole('button', { name: 'Add life detail' }))
  await userEvent.fill(screen.getByRole('textbox', { name: 'Life detail' }), '😀'.repeat(501))
  await commands.takeSentRequests()

  // Act
  await userEvent.click(screen.getByRole('button', { name: 'Save life detail' }))

  // Assert
  await expect.element(screen.getByText('Use 500 characters or fewer.')).toBeVisible()
  await expect.element(screen.getByRole('textbox', { name: 'Life detail' })).toHaveFocus()
  expect(await commands.takeSentRequests()).toEqual([])
})

test('@LD-4 an add of 500 emoji sends them, because the Server counts characters', async () => {
  // Arrange
  const text = '😀'.repeat(500)
  const screen = await renderLifeDetails()
  await userEvent.click(screen.getByRole('button', { name: 'Add life detail' }))
  await commands.answerRequests([...signedInMember, overviewOf([nurse, flat]), { method: 'POST', path: '/api/v1/life-details', status: 201, body: { id: 'lif_3', text, version: 1 } }])
  await userEvent.fill(screen.getByRole('textbox', { name: 'Life detail' }), text)
  await commands.takeSentRequests()

  // Act
  await userEvent.click(screen.getByRole('button', { name: 'Save life detail' }))

  // Assert
  await expect.element(screen.getByText('Life detail added')).toBeVisible()
  const sent = (await commands.takeSentRequests()).filter((request) => request.method === 'POST')
  expect(sent).toEqual([{ method: 'POST', path: '/api/v1/life-details', body: { text } }])
})

test('@LD-4 a stale edit keeps the words, and Load the latest takes the words of the other save', async () => {
  // Arrange
  const screen = await renderLifeDetails()
  await userEvent.click(screen.getByRole('button', { name: `Edit ${nurse.text}` }))
  await commands.answerRequests([
    ...signedInMember,
    overviewOf([nurse, flat]),
    { method: 'PUT', path: '/api/v1/life-details/lif_1', status: 409, body: staleVersion },
    { method: 'GET', path: '/api/v1/life-details/lif_1', body: { ...nurse, text: 'I work as a nurse at St. Luke.', version: 4 } },
  ])
  await userEvent.fill(screen.getByRole('textbox', { name: 'Life detail' }), 'I work as a doctor at Mercy Hospital.')
  await userEvent.click(screen.getByRole('button', { name: 'Save life detail' }))
  const dialog = screen.getByRole('dialog')
  await expect.element(dialog.getByText('This life detail changed after you opened it.')).toBeVisible()
  await expect.element(dialog.getByRole('textbox', { name: 'Life detail' })).toHaveValue('I work as a doctor at Mercy Hospital.')

  // Act
  await userEvent.click(dialog.getByRole('button', { name: 'Load the latest' }))

  // Assert
  await expect.element(dialog.getByRole('textbox', { name: 'Life detail' })).toHaveValue('I work as a nurse at St. Luke.')
  await expect.element(dialog.getByText(/changed Life detail/)).toBeVisible()
  await expect.element(screen.getByText('Life detail saved')).not.toBeInTheDocument()
})

test('@LD-4 the Edit and Delete buttons of a long life detail name it by its start, not by all of its words', async () => {
  // Arrange
  const long: LifeDetailDto = { id: 'lif_3', text: `I work as a nurse at Mercy Hospital on the night shift, ${'and more '.repeat(50)}`.trim(), version: 1 }

  // Act
  const screen = await renderLifeDetails([long])

  // Assert
  const row = screen.getByRole('list', { name: 'Your life details' }).getByRole('listitem')
  await expect.element(row.getByRole('button', { name: 'Edit I work as a nurse at Mercy Hospital on…', exact: true })).toBeVisible()
  await expect.element(row.getByRole('button', { name: 'Delete I work as a nurse at Mercy Hospital on…', exact: true })).toBeVisible()
})
