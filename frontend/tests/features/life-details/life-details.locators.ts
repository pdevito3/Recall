import type { Page } from '@playwright/test'

export const lifeDetails = (page: Page) => {
  const dialog = page.getByRole('dialog')
  const list = page.getByRole('list', { name: 'Your life details' })
  const proposals = page.getByRole('list', { name: 'Proposed changes' })
  return {
    nav: page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Life details', exact: true }),
    journalHeading: page.getByRole('main').getByRole('heading', { level: 1 }),
    heading: page.getByRole('heading', { level: 1, name: 'Life details' }),
    providerNote: page.getByText(/so each one goes to the model provider that an Admin connected\.$/),
    list,
    details: list.getByRole('listitem'),
    detail: (text: string) => list.getByText(text, { exact: true }),
    empty: page.getByText('You have no life details yet. Add one, such as where you work or who you live with.', { exact: true }),
    add: page.getByRole('button', { name: 'Add life detail', exact: true }),
    edit: (text: string) => page.getByRole('button', { name: `Edit ${text}`, exact: true }),
    remove: (text: string) => page.getByRole('button', { name: `Delete ${text}`, exact: true }),
    dialog,
    textField: dialog.getByRole('textbox', { name: 'Life detail' }),
    save: dialog.getByRole('button', { name: 'Save life detail', exact: true }),
    confirmDelete: dialog.getByRole('button', { name: 'Delete life detail', exact: true }),
    fieldMessage: (message: string) => dialog.getByText(message, { exact: true }),
    staleAlert: dialog.getByText('This life detail changed after you opened it.', { exact: true }),
    update: page.getByRole('textbox', { name: 'Tell Recall what changed' }),
    propose: page.getByRole('button', { name: 'Propose changes', exact: true }),
    reading: page.getByRole('status').getByText('Recall is reading your update. This can take a few seconds.', { exact: true }),
    updateMessage: (message: string) => page.getByText(message, { exact: true }),
    outcome: (message: string) => page.getByRole('status').getByText(message, { exact: true }),
    proposals: proposals.getByRole('listitem'),
    proposal: (text: string) => proposals.getByRole('listitem').filter({ hasText: text }),
    accept: (name: string) => page.getByRole('button', { name: `Accept ${name}`, exact: true }),
    reject: (name: string) => page.getByRole('button', { name: `Reject ${name}`, exact: true }),
    acceptedText: dialog.getByRole('textbox', { name: 'Life detail' }),
    confirmAccept: dialog.getByRole('button', { name: 'Accept', exact: true }),
    confirmRemove: dialog.getByRole('button', { name: 'Remove life detail', exact: true }),
    sourceLink: (name: string) => proposals.getByRole('link', { name, exact: true }),
    toast: (text: string) => page.getByRole('alertdialog').filter({ hasText: text }),
    toasts: page.getByRole('alertdialog'),
  }
}
