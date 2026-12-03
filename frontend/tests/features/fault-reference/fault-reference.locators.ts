import type { Locator, Page } from '@playwright/test'

export const faultReference = (page: Page) => ({
  heading: page.getByRole('heading', { level: 1 }),
  loadFailure: page.getByRole('alert').filter({ hasText: 'This entry did not load.' }),
  deleteButton: page.getByRole('button', { name: 'Delete', exact: true }),
  confirmDelete: page.getByRole('button', { name: 'Delete entry', exact: true }),
  toast: (message: string) => page.getByRole('alertdialog').filter({ hasText: message }),
  referenceIn: (place: Locator) => place.getByRole('group', { name: 'Reference' }),
  copyIn: (place: Locator) => place.getByRole('button', { name: 'Copy the reference' }),
  copiedToast: page.getByRole('alertdialog').filter({ hasText: 'Reference copied' }),
})
