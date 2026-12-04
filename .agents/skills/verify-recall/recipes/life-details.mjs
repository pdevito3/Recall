import { spawn } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { createServer } from 'node:net'
import { fileURLToPath } from 'node:url'

const fakeBinary = fileURLToPath(new URL('../../../../tests/Recall.FakeModelProvider/bin/Debug/net10.0/Recall.FakeModelProvider.dll', import.meta.url))

const freePort = () =>
  new Promise((resolve, reject) => {
    const probe = createServer()
    probe.once('error', reject)
    probe.listen(0, '127.0.0.1', () => {
      const { port } = probe.address()
      probe.close(() => resolve(port))
    })
  })

async function startFake(key) {
  const port = await freePort()
  const url = `http://127.0.0.1:${port}`
  const child = spawn('dotnet', [fakeBinary, url], { env: { ...process.env, FAKE_PROVIDER_KEY: key }, stdio: 'ignore' })
  for (let tries = 0; tries < 100; tries++) {
    const answered = await fetch(`${url}/control`).then((r) => r.ok, () => false)
    if (answered) {
      const control = (behavior) => fetch(`${url}/control`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(behavior) })
      return { url, control, stop: () => child.kill('SIGTERM') }
    }
    // oxlint-disable-next-line verify-recipes/recipe-rules -- the fake provider is a child process with no ready event, so the loop asks it again after a short pause
    await new Promise((resolve) => setTimeout(resolve, 100))
  }
  child.kill('SIGTERM')
  throw new Error('The fake did not start. Build the solution first.')
}

// The words of the entry. The answer of the fake keeps them as Cleaned and proposes two changes.
const entryWords = 'Big news today: I left Mercy Hospital and started as a nurse at Acme Clinic. I take the bus to work now.'

const cleanupReply = JSON.stringify({
  cleanedMarkdown: entryWords,
  synopsis: 'A new job at Acme Clinic.',
  topicSuggestions: ['work'],
  peopleProposal: [],
  moodSuggestions: ['Excited'],
  lifeDetailChanges: [
    { change: 'change', detail: 1, text: 'I work as a nurse at Acme Clinic.' },
    { change: 'add', text: 'I take the bus to work.' },
  ],
})

export default async ({ page, step, capture, expect, login }) => {
  const key = `fake-key-${randomUUID()}`
  const fake = await startFake(key)
  const main = page.getByRole('main')
  const proposals = page.getByRole('list', { name: 'Proposed changes' })
  const details = page.getByRole('list', { name: 'Your life details' })
  const dialog = page.getByRole('dialog')
  const lifeDetailsRead = () => page.waitForResponse((r) => r.request().method() === 'GET' && new URL(r.url()).pathname === '/api/v1/life-details')

  try {
    await step('log in as the Owner of a new database', async () => {
      await login()
    })

    await step('the Admin connects the fake model provider, picks its model, and makes it active', async () => {
      await page.goto('/model-providers')
      await page.getByLabel('Name').fill('Fake provider')
      await page.getByLabel('Base URL').fill(fake.url)
      await page.getByLabel('API key', { exact: true }).fill(key)
      const added = page.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api/v1/model-providers')
      await page.getByRole('button', { name: 'Connect', exact: true }).click()
      const { id } = await (await added).json()
      const card = page.locator('[data-slot="card"]').filter({ has: page.locator(`[id="new-key-${id}"]`) })
      await card.getByRole('button', { name: 'Test connection' }).click()
      await expect(card.getByRole('status').filter({ hasText: 'Connected.' })).toBeVisible()
      await card.getByRole('button', { name: /Model of / }).click()
      // oxlint-disable-next-line verify-recipes/recipe-rules -- any model of the fake works, and the step checks only that the pick saves
      await page.getByRole('option').first().click()
      await card.getByRole('button', { name: 'Make active' }).click()
      await expect(card.getByText('Active', { exact: true })).toBeVisible()
    })

    await step('LD-18: the empty journal invites the User to tell Recall about their life', async () => {
      const read = lifeDetailsRead()
      await page.goto('/')
      expect((await (await read).json()).details).toEqual([])
      await expect(main.getByRole('link', { name: 'Tell Recall about your life', exact: true })).toBeVisible()
    })
    await capture('empty-journal-invitation')

    await step('LD-18, LD-19, LD-17: the invitation opens the Life details page, which says where the facts go', async () => {
      await main.getByRole('link', { name: 'Tell Recall about your life', exact: true }).click()
      await expect(page.getByRole('heading', { level: 1, name: 'Life details' })).toBeVisible()
      await expect(page).toHaveURL(/\/life-details$/)
      await expect(page.getByText(/so each one goes to the model provider that an Admin connected\.$/)).toBeVisible()
      await expect(page.getByText('You have no life details yet. Add one, such as where you work or who you live with.', { exact: true })).toBeVisible()
    })
    await capture('life-details-empty')

    const work = await step('LD-4: add a Life detail by hand, with no model call', async () => {
      const before = await (await fetch(`${fake.url}/control`)).json()
      await page.getByRole('button', { name: 'Add life detail', exact: true }).click()
      await dialog.getByRole('textbox', { name: 'Life detail' }).fill('I work as a nurse at Mercy Hospital.')
      const added = page.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api/v1/life-details')
      await dialog.getByRole('button', { name: 'Save life detail', exact: true }).click()
      const response = await added
      expect(response.status()).toBe(201)
      const body = await response.json()
      await expect(details.getByText(body.text, { exact: true })).toBeVisible()
      const after = await (await fetch(`${fake.url}/control`)).json()
      expect(after.completionCalls).toBe(before.completionCalls)
      return body
    })
    await capture('life-detail-added')

    await step('LD-6: a failure of the model provider shows its message and keeps the words in the field', async () => {
      await fake.control({ mode: 'Status', status: 500 })
      const update = page.getByRole('textbox', { name: 'Tell Recall what changed' })
      await update.fill('I adopted a dog named Rex.')
      const sent = page.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api/v1/life-details/updates')
      await page.getByRole('button', { name: 'Propose changes', exact: true }).click()
      expect((await sent).status()).toBe(422)
      await expect(update).toHaveValue('I adopted a dog named Rex.')
      await expect(page.getByText(/The model provider (did not answer|refused)/)).toBeVisible()
      await fake.control({})
    })
    await capture('update-failed')

    await step('LD-5: a typed update makes a proposal and changes no Life detail', async () => {
      const sent = page.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api/v1/life-details/updates')
      await page.getByRole('button', { name: 'Propose changes', exact: true }).click()
      const response = await sent
      expect(response.status()).toBe(200)
      const [proposal] = (await response.json()).proposals
      expect(proposal).toMatchObject({ kind: 'Add', text: 'I adopted a dog named Rex.', sourceSessionId: null })
      await expect(proposals.getByRole('listitem').filter({ hasText: 'I adopted a dog named Rex.' })).toContainText('From an update')
      await expect(page.getByRole('textbox', { name: 'Tell Recall what changed' })).toHaveValue('')
      await expect(details.getByRole('listitem')).toHaveCount(1)
    })
    await capture('update-proposed')

    await step('LD-13, LD-11: accept the proposal with edited words, and it becomes a Life detail', async () => {
      await page.getByRole('button', { name: 'Accept the new life detail “I adopted a dog named Rex.”', exact: true }).click()
      const words = dialog.getByRole('textbox', { name: 'Life detail' })
      await expect(words).toHaveValue('I adopted a dog named Rex.')
      await words.fill('I have a dog named Rex.')
      const accepted = page.waitForResponse((r) => r.request().method() === 'POST' && /\/api\/v1\/life-detail-proposals\/[^/]+\/accept$/.test(new URL(r.url()).pathname))
      await dialog.getByRole('button', { name: 'Accept', exact: true }).click()
      const response = await accepted
      expect(response.status()).toBe(204)
      expect(response.request().postDataJSON()).toEqual({ text: 'I have a dog named Rex.' })
      await expect(details.getByText('I have a dog named Rex.', { exact: true })).toBeVisible()
      await expect(proposals).toHaveCount(0)
    })
    await capture('update-accepted')

    const sessionId = await step('write an entry in the journal that says a fact changed', async () => {
      await page.goto('/')
      const composer = page.getByRole('textbox', { name: 'New entry' })
      await composer.click()
      await page.keyboard.type(entryWords)
      await expect(page.getByRole('status').filter({ hasText: /^Saved/ })).toBeVisible()
      await page.getByRole('button', { name: 'Done', exact: true }).click()
      const row = main.getByRole('link').filter({ hasText: 'Acme Clinic' }).first()
      await expect(row).toBeVisible()
      await expect(main.getByRole('link', { name: 'Tell Recall about your life', exact: true })).toHaveCount(0)
      await row.click()
      await expect(page).toHaveURL(/\/sessions\/[^/]+$/)
      return new URL(page.url()).pathname.split('/').pop()
    })
    await capture('entry')

    await step('LD-7, LD-8, LD-15: run Cleanup with the model provider; Raw keeps the words', async () => {
      await fake.control({ reply: cleanupReply })
      const cleanup = page.getByRole('region', { name: 'Cleanup', exact: true })
      await cleanup.getByRole('button', { name: /^Run Cleanup/ }).click()
      await expect(cleanup.getByRole('status').filter({ hasText: 'Cleaned is current.' })).toBeVisible({ timeout: 60_000 })
      await fake.control({})
      await page.getByRole('tab', { name: 'Your words', exact: true }).click()
      await expect(page.getByRole('textbox', { name: 'Your words' })).toContainText(entryWords)
    })
    await capture('cleaned')

    await step('LD-19: the Life details page shows the proposals of the Cleanup with a link to the entry', async () => {
      const read = lifeDetailsRead()
      await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Life details', exact: true }).click()
      const body = await (await read).json()
      // One Cleanup saves its proposals in one millisecond, and IDs of one millisecond can take either order.
      const byKind = body.proposals.map((p) => [p.kind, p.targetId, p.text, p.sourceSessionId]).sort((a, b) => a[0].localeCompare(b[0]))
      expect(byKind).toEqual([
        ['Add', null, 'I take the bus to work.', sessionId],
        ['Change', work.id, 'I work as a nurse at Acme Clinic.', sessionId],
      ])
      const change = proposals.getByRole('listitem').filter({ hasText: 'I work as a nurse at Acme Clinic.' })
      await expect(change).toContainText('I work as a nurse at Mercy Hospital.')
      const source = change.getByRole('link', { name: /^From your entry of / })
      await expect(source).toHaveAttribute('href', `/sessions/${sessionId}`)
      await expect(details.getByText('I work as a nurse at Mercy Hospital.', { exact: true })).toBeVisible()
    })
    await capture('cleanup-proposals')

    await step('LD-11: accept the change of the Cleanup, and the Life detail takes its words', async () => {
      await page.getByRole('button', { name: 'Accept the change to “I work as a nurse at Mercy Hospital.”', exact: true }).click()
      const accepted = page.waitForResponse((r) => r.request().method() === 'POST' && /\/accept$/.test(new URL(r.url()).pathname))
      await dialog.getByRole('button', { name: 'Accept', exact: true }).click()
      expect((await accepted).status()).toBe(204)
      await expect(details.getByText('I work as a nurse at Acme Clinic.', { exact: true })).toBeVisible()
      await expect(details.getByText('I work as a nurse at Mercy Hospital.', { exact: true })).toHaveCount(0)
    })

    await step('LD-11: reject the add of the Cleanup, and no Life detail changes', async () => {
      const rejected = page.waitForResponse((r) => r.request().method() === 'DELETE' && /\/api\/v1\/life-detail-proposals\//.test(new URL(r.url()).pathname))
      await page.getByRole('button', { name: 'Reject the new life detail “I take the bus to work.”', exact: true }).click()
      expect((await rejected).status()).toBe(204)
      await expect(proposals).toHaveCount(0)
      await expect(details.getByRole('listitem')).toHaveCount(2)
    })
    await capture('cleanup-decided')

    await step('at 390 px the page has no side scroll', async () => {
      await page.setViewportSize({ width: 390, height: 844 })
      await expect(page.getByRole('heading', { level: 1, name: 'Life details' })).toBeVisible()
      expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBe(0)
    })
    await capture('life-details-phone')
  } finally {
    fake.stop()
  }
}
