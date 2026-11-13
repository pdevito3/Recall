import { fileStoreApi } from '@tests/support/api/file-store-api'
import { sessionsApi } from '@tests/support/api/sessions-api'
import { summariesApi, transcriptionEngineApi } from '@tests/support/api/summaries-api'
import { usersApi } from '@tests/support/api/users-api'
import { expect, test } from '@tests/support/fixtures'
import { useDefaultFontSize } from '@tests/support/screen'
import { homePage } from '../home/home.tasks'
import { appShellPage, sheetChunk } from './app-shell.tasks'

for (const viewport of [
  { width: 1280, height: 800 },
  { width: 1366, height: 768 },
  { width: 1024, height: 768 },
  { width: 390, height: 844 },
]) {
  test.describe(`a short page at ${viewport.width}x${viewport.height}`, () => {
    test.use({ viewport })

    test('does not scroll', async ({ page }) => {
      const shell = appShellPage(page)

      await shell.openAbout()

      expect(await shell.pageScrollRange()).toBe(0)
    })
  })

  test.describe(`the home page with no entries at ${viewport.width}x${viewport.height}`, () => {
    test.use({ viewport })

    test('shows the whole mic card and the whole composer on open', async ({ page, api }) => {
      api.mock(sessionsApi.timelineIs([]))
      const home = homePage(page)

      await home.openWithNoEntries()

      await expect(home.at.micCard).toBeInViewport({ ratio: 1 })
      await expect(home.at.composerSection).toBeInViewport({ ratio: 1 })
    })
  })

  test.describe(`the home page while the entries load at ${viewport.width}x${viewport.height}`, () => {
    test.use({ viewport })

    test('does not scroll', async ({ page, api }) => {
      api.mock({ ...sessionsApi.timelineIs([]), neverAnswers: true })

      await homePage(page).openWhileTheEntriesLoad()

      expect(await appShellPage(page).pageScrollRange()).toBe(0)
    })
  })
}

for (const width of [1280, 390]) {
  test.describe(`the frame of each page at ${width} px`, () => {
    test.use({ viewport: { width, height: 800 } })

    test('the heading of Summaries and of Transcription starts where the heading of About starts', async ({ page, api }) => {
      api.mock(summariesApi.dayOpens('2026-01-15'), transcriptionEngineApi.isLocal())
      const shell = appShellPage(page)

      await shell.openAbout()
      const aboutX = (await shell.at.aboutHeading.boundingBox())?.x
      await page.goto('/summaries?period=Day&date=2026-01-15')
      await expect(shell.at.summariesHeading).toBeVisible()
      const summariesX = (await shell.at.summariesHeading.boundingBox())?.x
      const summariesSideScroll = await shell.pageSideScrollRange()
      await page.goto('/transcription-engine')
      await expect(shell.at.transcriptionHeading).toBeVisible()

      expect(summariesX).toBe(aboutX)
      expect(summariesSideScroll).toBe(0)
      expect((await shell.at.transcriptionHeading.boundingBox())?.x).toBe(aboutX)
      expect(await shell.pageSideScrollRange()).toBe(0)
    })
  })
}

test.describe('the landmarks of a page', () => {
  test('the home page has one main landmark', async ({ page }) => {
    await homePage(page).open()

    expect(await appShellPage(page).at.mainLandmarks.count()).toBe(1)
  })

  test('the about page has one main landmark and a level 1 heading', async ({ page }) => {
    const shell = appShellPage(page)

    await shell.openAbout()

    expect(await shell.at.mainLandmarks.count()).toBe(1)
    await expect(shell.at.aboutHeading).toBeVisible()
  })
})

test.describe('the layout header', () => {
  test.use({ viewport: { width: 1280, height: 720 } })

  test('centers the separator on the sidebar trigger', async ({ page }) => {
    const shell = appShellPage(page)

    await shell.openAbout()

    expect(await shell.verticalCenter(shell.at.headerSeparator)).toBeCloseTo(await shell.verticalCenter(shell.at.sidebarTrigger), 0)
  })
})

test.describe('the file store notice', () => {
  test('stays away while the file store takes writes', async ({ page }) => {
    const shell = appShellPage(page)

    await shell.openAbout()

    await expect(shell.at.fileStoreNotice).toBeHidden()
  })

  test('tells the person what happened and what to do when the file store refuses a write', async ({ page, api }) => {
    const shell = appShellPage(page)
    api.mock(fileStoreApi.refusesWrites())

    await shell.openAbout()

    await expect(shell.at.fileStoreNotice).toContainText('Check that the computer that runs Recall has free disk space')
  })
})

test.describe('the landmarks of the layout', () => {
  test('the router devtools add no contentinfo landmark', { tag: '@dev-server' }, async ({ page }) => {
    const shell = appShellPage(page)

    await shell.openAbout()

    await expect(shell.at.routerDevtoolsButton).toBeVisible()
    expect(await shell.at.contentInfoLandmarks.count()).toBe(0)
  })

  test('the sidebar links are in a main navigation landmark', async ({ page }) => {
    const shell = appShellPage(page)

    await shell.openAbout()

    await expect(shell.at.journalNavigationLink).toBeVisible()
    await expect(shell.at.aboutNavigationLink).toBeVisible()
  })
})

test.describe('the current item of the sidebar', () => {
  test('on the about page, About is the page and Journal is not current', async ({ page }) => {
    const shell = appShellPage(page)

    await shell.openAbout()

    await expect(shell.at.aboutNavigationLink).toHaveAttribute('aria-current', 'page')
    await expect(shell.at.journalNavigationLink).not.toHaveAttribute('aria-current')
    await expect(shell.at.currentNavigationItems).toHaveCount(1)
  })

  test('on a path that only starts with the URL of an item, no item is current', async ({ page }) => {
    const shell = appShellPage(page)

    await shell.openAboutLookalike()

    await expect(shell.at.aboutNavigationLink).toBeVisible()
    await expect(shell.at.currentNavigationItems).toHaveCount(0)
  })
})

test.describe('wide content next to the open sidebar', () => {
  test.use({ viewport: { width: 1024, height: 720 } })

  test('scrolls in its own box, and the page does not scroll sideways', async ({ page }) => {
    const shell = appShellPage(page)
    await shell.openAbout()

    await shell.addWideContent(1600)

    expect(await shell.sideScrollRange(shell.at.wideContent)).toBeGreaterThan(0)
    expect(await shell.pageSideScrollRange()).toBe(0)
  })
})

test.describe('an unknown address', () => {
  test('shows a page not found message in the app layout', { tag: '@dev-server' }, async ({ page }) => {
    const shell = appShellPage(page)

    await shell.openMissingPage()

    await expect(shell.at.notFoundHeading).toBeVisible()
    await expect(shell.at.currentPage).toHaveText('Not Found')
    expect(shell.warnings.filter((warning) => warning.includes('notFound'))).toEqual([])
  })

  test('links to the home page', async ({ page }) => {
    const shell = appShellPage(page)
    await shell.openMissingPage()

    await shell.goHome()

    await expect(homePage(page).at.heading).toBeVisible()
    await expect(shell.at.currentPage).toHaveText('Journal')
  })
})

test.describe('the focus after a navigation', () => {
  test('a link in the page moves the focus to the level 1 heading of the new page', async ({ page }) => {
    const shell = appShellPage(page)
    await shell.openMissingPage()

    await shell.pressHomeLink()

    await expect(homePage(page).at.heading).toBeFocused()
  })

  test('a sidebar link keeps the focus on the link and announces the new page', async ({ page }) => {
    const shell = appShellPage(page)
    await homePage(page).open()

    await shell.pressAboutNavigationLink()

    await expect(shell.at.aboutNavigationLink).toBeFocused()
    await expect(shell.at.pageAnnouncement).toHaveText('About')
    await expect(shell.at.pageAnnouncement).toHaveAttribute('role', 'status')
  })

  test('a click on the content after the focus moves to the heading leaves the focus on the body', async ({ page }) => {
    const shell = appShellPage(page)
    await shell.openMissingPage()
    await shell.pressHomeLink()
    await expect(homePage(page).at.heading).toBeFocused()

    await shell.clickBlankContent()

    expect(await shell.focusedElement()).toBe('body')
  })
})

test.describe('the focus after a navigation on a phone', () => {
  test.use({ viewport: { width: 390, height: 844 } })

  test('a link of the mobile sidebar gives the focus back to the sidebar trigger and announces the new page', async ({ page }) => {
    const shell = appShellPage(page)
    await homePage(page).open()
    await shell.openMobileSidebar()

    await shell.openAboutFromMobileSidebar()

    await expect(shell.at.sidebarTrigger).toBeFocused()
    await expect(shell.at.pageAnnouncement).toHaveText('About')
  })
})

test.describe('the mobile sidebar with a 24 px default font', () => {
  test.use({ viewport: { width: 390, height: 844 } })

  test('fits in a 390 px window', async ({ page }) => {
    const shell = appShellPage(page)
    await useDefaultFontSize(page, 24)
    await shell.openAbout()

    await shell.openMobileSidebar()

    const sheet = await shell.at.mobileSidebar.boundingBox()
    expect(sheet!.x + sheet!.width).toBeLessThanOrEqual(390)
  })
})

test.describe('the mobile sidebar on a 390 px phone', () => {
  test.use({ viewport: { width: 390, height: 844 } })

  test('each link and button, the theme buttons too, is a touch target of 44 px', async ({ page }) => {
    const shell = appShellPage(page)
    await shell.openAbout()

    await shell.openMobileSidebar()

    const controls = await shell.at.mobileSidebarControls.all()
    expect(controls.length).toBeGreaterThanOrEqual(8)
    for (const control of controls) {
      const box = await control.boundingBox()
      const name = (await control.getAttribute('aria-label')) ?? (await control.textContent()) ?? ''
      expect(Math.min(box!.width, box!.height), name).toBeGreaterThanOrEqual(44)
    }
  })
})

test.describe('the mobile sidebar on a 320 px phone with a 24 px default font', () => {
  test.use({ viewport: { width: 320, height: 640 } })

  test('shows the whole app name', async ({ page }) => {
    const shell = appShellPage(page)
    await useDefaultFontSize(page, 24)
    await shell.openAbout()

    await shell.openMobileSidebar()

    const name = shell.at.mobileSidebarAppName
    await expect(name).toBeVisible()
    const lineBoxOverflowOfTheFontPx = 1
    expect(
      await name.evaluate(
        (el, slack) => el.scrollWidth <= el.clientWidth && el.scrollHeight <= el.clientHeight + slack,
        lineBoxOverflowOfTheFontPx,
      ),
    ).toBe(true)
  })
})

for (const viewport of [
  { width: 1280, height: 800 },
  { width: 390, height: 844 },
]) {
  test.describe(`the content of each page at ${viewport.width} px`, () => {
    test.use({ viewport })

    test('starts at one left edge', async ({ page, api }) => {
      api.mock(usersApi.listReturns([]))
      const shell = appShellPage(page)

      const edges = []
      for (const address of ['/', '/people', '/settings', '/users', '/about']) {
        edges.push(await shell.leftEdgeOfThePageHeadingAt(address))
      }

      expect(new Set(edges).size).toBe(1)
    })
  })
}

for (const scheme of ['light', 'dark'] as const) {
  test.describe(`the canvas past the page at 1280 px in the ${scheme} theme`, () => {
    test.use({ viewport: { width: 1280, height: 800 }, colorScheme: scheme })

    test('is the color of the frame around the content, so an overscroll bounce shows no band', async ({ page }) => {
      const shell = appShellPage(page)

      await shell.openAbout()

      expect(await shell.at.canvasColor()).toBe(await shell.backgroundColor(shell.at.frame))
    })
  })

  test.describe(`the canvas past the page at 390 px in the ${scheme} theme`, () => {
    test.use({ viewport: { width: 390, height: 844 }, colorScheme: scheme })

    test('is the color of the content, which fills the screen', async ({ page }) => {
      const shell = appShellPage(page)

      await shell.openAbout()

      expect(await shell.at.canvasColor()).toBe(await shell.backgroundColor(shell.at.content))
    })
  })
}

test.describe('the accessibility tree of the layout', () => {
  test('names one sidebar toggle', async ({ page }) => {
    const shell = appShellPage(page)

    await shell.openAbout()

    expect(await shell.at.sidebarToggles.count()).toBe(1)
  })

  test('keeps the rail of the sidebar, a mouse shortcut, out of the tree', async ({ page }) => {
    const shell = appShellPage(page)

    await shell.openAbout()

    await expect(shell.at.sidebarRail).toHaveAttribute('aria-hidden', 'true')
  })
})

test('a window that becomes narrow with no network still opens the sidebar', async ({ page }) => {
  const shell = appShellPage(page)

  await shell.openAboutAndWaitForSheetChunk()
  await page.context().setOffline(true)
  await page.setViewportSize({ width: 390, height: 844 })
  await shell.openMobileSidebar()

  await expect(shell.at.journalNavigationLink).toBeVisible()
})

test('a page that the person did not open yet still opens with no network', async ({ page }) => {
  const shell = appShellPage(page)

  await shell.openAboutAndWaitForTheCodeOfThePeopleAndSettingsPages()
  await page.context().setOffline(true)

  await shell.at.peopleNavigationLink.click()
  await expect(shell.at.pageHeading).toHaveText('People')
  await shell.at.settingsNavigationLink.click()
  await expect(shell.at.pageHeading).toHaveText('Settings')
  await expect(shell.at.pageErrorHeading).toHaveCount(0)
})

test.describe('a part of the app that cannot load', () => {
  test.use({ viewport: { width: 390, height: 844 } })

  test('offers to load the page again, and that works after the network returns', async ({ page }) => {
    const shell = appShellPage(page)
    await page.route(sheetChunk, (route) => route.abort())

    await page.goto('/about')
    await expect(shell.at.pageErrorHeading).toBeVisible()

    await page.unroute(sheetChunk)
    await shell.at.loadPageAgainButton.click()

    await expect(shell.at.aboutText).toBeVisible()
  })
})
