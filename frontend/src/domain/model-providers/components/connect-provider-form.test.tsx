import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { expect, test } from 'vitest'
import { commands, page } from 'vitest/browser'
import { render } from 'vitest-browser-react'

import '@/lib/api-client'

import { ConnectProviderForm } from './connect-provider-form'

async function renderForm() {
  await commands.answerRequests([
    { method: 'POST', path: '/api/v1/model-providers', status: 201, body: { id: 'mp_1' } },
    { method: 'GET', path: '/api/v1/model-providers', body: { items: [], keyRing: 'Same' } },
  ])
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ConnectProviderForm />
    </QueryClientProvider>,
  )
}

async function choose(service: string) {
  await page.getByRole('button', { name: /Service/ }).click()
  await page.getByRole('option', { name: service, exact: true }).click()
}

test('AWS Bedrock asks for a region, and the region fills the base URL that goes out with the kind', async () => {
  // Arrange
  const screen = await renderForm()

  // Act
  await choose('AWS Bedrock')
  await screen.getByLabelText('Region').fill('eu-west-1')
  await screen.getByLabelText('API key', { exact: true }).fill('bedrock-api-key-1234')
  await screen.getByRole('button', { name: 'Connect' }).click()

  // Assert
  await expect.poll(() => commands.takeSentRequests()).toEqual([
    {
      method: 'POST',
      path: '/api/v1/model-providers',
      body: { kind: 'Bedrock', name: 'AWS Bedrock', baseUrl: 'https://bedrock-runtime.eu-west-1.amazonaws.com', apiKey: 'bedrock-api-key-1234' },
    },
  ])
})

test('a preset fills the address and the kind, and a name that a person typed stays', async () => {
  // Arrange
  const screen = await renderForm()
  await screen.getByLabelText('Name').fill('Home box')

  // Act
  await choose('Ollama')

  // Assert
  await expect.element(screen.getByLabelText('Base URL')).toHaveValue('http://localhost:11434/v1')
  await expect.element(screen.getByLabelText('Name')).toHaveValue('Home box')
  await expect.element(screen.getByLabelText('Region')).not.toBeInTheDocument()
  await expect.element(screen.getByText('Ollama takes no key, so leave this blank.')).toBeVisible()
  await screen.getByRole('button', { name: 'Connect' }).click()
  await expect.poll(() => commands.takeSentRequests()).toEqual([
    { method: 'POST', path: '/api/v1/model-providers', body: { kind: 'OpenAiCompatible', name: 'Home box', baseUrl: 'http://localhost:11434/v1', apiKey: '' } },
  ])
})
