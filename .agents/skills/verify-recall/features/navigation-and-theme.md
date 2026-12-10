# Navigation and theme

The sidebar is on every page. It has links to Journal, People, Settings, Users, and About, and a theme toggle with light, dark, and system modes. The header has a button that collapses the sidebar to an icon rail, and a breadcrumb with the name of the current page.

## Sub-features

- `nav-links` goes to `/` and `/about` from the sidebar.
- `nav-breadcrumb` shows the name of the current route, for example `Journal` or `About`.
- `nav-active` marks only the sidebar items of the current route as active.
- `nav-collapse` collapses the sidebar to icons and expands it again.
- `theme-toggle` sets light, dark, or system. The value stays after a reload.
- `nav-focus` tells a screen reader the new page after a link. A link in the page unmounts, so the focus goes to the level 1 heading of the new page, or to the main landmark when the page has no level 1 heading. A page that shows its heading after its data loads gets the focus on the heading then. After this focus move, the status region stays empty. A sidebar link keeps the focus, and the status region `locator('[data-slot="page-announcement"]')` gets the breadcrumb name of the page.
- `nav-mobile` opens the sidebar as a sheet on a narrow viewport. A link in the sheet goes to its page and closes the sheet.

## How to get to it (user POV)

- Choose a link in the left sidebar.
- Choose the panel icon at the left of the header (`Toggle Sidebar`).
- Choose the sun, moon, or monitor icon at the bottom of the sidebar.
- Press Ctrl+B (Cmd+B on macOS) to collapse or expand the sidebar.

## Driving it with browse.mjs

Preconditions:

- `doctor.sh` exits with 0.
- The browser context is new, so `localStorage` has no `ui-theme` value.

- **Log in.** Run `await login()`. Each page of the app needs a session.
- **Link in the page.** Open `/no-such-page` and choose `Go to the home page`. The URL ends with `/`, and the level 1 heading has the focus.
- **Journal.** Open `/`. Run `page.goto('/')`. `getByRole('navigation', { name: 'breadcrumb', exact: true })` has the text `Journal`. Use `exact: true`, because a page can have a breadcrumb of its own. `page.locator('[data-slot="sidebar"] [data-active]')` has 1 element, `Home`. No element has `data-active="false"`.
- **About.** Choose `About`. Run `page.getByRole('link', { name: 'About' }).click()`. The URL ends with `/about`, the breadcrumb is `About`, and the heading `About` (level 1) shows. The link `About` keeps the focus, and `locator('[data-slot="page-announcement"]')` has the text `About`. The capture `about` shows it.
- **Collapse.** Choose the header button. Run `page.getByRole('main').getByRole('button', { name: 'Toggle Sidebar' }).click()`. `[data-slot="sidebar"][data-state="collapsed"]` has count 1. Choose it again for `data-state="expanded"`.
- **Dark mode.** Choose `Dark mode`. Run `page.getByRole('button', { name: 'Dark mode' }).click()`. `<html>` has the class `dark`, and `localStorage.getItem('ui-theme')` is `dark`. After `page.reload()`, `<html>` still has the class `dark`.
- **Light and system.** Run `page.getByRole('button', { name: 'Light mode' }).click()`. `<html>` has the class `light`. Then run `page.getByRole('button', { name: 'System theme' }).click()`. `localStorage.getItem('ui-theme')` is `system`.
- **Mobile sheet.** Open `/`, then set the viewport to 390x844. A link to the current page changes no route, so the status region stays empty. Choose the header button `Toggle Sidebar`. `[data-slot="sidebar"][data-mobile="true"]` shows. It is 288 px (18rem) wide (1 px tolerance) and has no `Close` button. In the sheet, choose `About`. The URL ends with `/about`, the breadcrumb is `About`, and the sheet closes. The header button `Toggle Sidebar` gets the focus back, and `locator('[data-slot="page-announcement"]')` has the text `About`.
- **Proof.** Run `node $S/scripts/browse.mjs $S/recipes/navigation-and-theme.mjs`. The captures `about`, `collapsed`, `dark`, `mobile-sidebar`, and `mobile-about` show each state.

## Gotchas

- The rail of the sidebar is a mouse shortcut with `aria-hidden`. The header button is the one `Toggle Sidebar`.
- When the sidebar is collapsed, the theme toggle is wider than the icon rail and its left edge is clipped. This is a known visual defect. Look at the `collapsed` capture.
- In `system` mode, the class on `<html>` follows the color scheme of the browser. Headless Chromium uses light.
