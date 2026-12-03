import type { Page } from '@playwright/test'

export const statusChecks = (page: Page) => ({
  pageHeading: page.getByRole('main').getByRole('heading', { level: 1 }),
  composer: page.getByRole('textbox', { name: 'New entry' }),
  fileStoreNotice: page.getByRole('alert', { name: 'File store' }),
  backgroundWorkNotice: page.getByRole('alert', { name: 'Background work' }),
  navigationLink: (name: string) => page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name, exact: true }),
})
