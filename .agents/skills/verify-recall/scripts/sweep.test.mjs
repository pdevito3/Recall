import assert from 'node:assert/strict'
import { createRequire } from 'node:module'
import { after, before, test } from 'node:test'
import { knownMissingRings, knownSmallTargets, markFocusRingFaults, markTouchTargetFaults, ownsPageOf } from './sweep.mjs'

const requireFromFrontend = createRequire(new URL('../../../../frontend/package.json', import.meta.url))
const { chromium } = requireFromFrontend('@playwright/test')

let browser
let page
before(async () => {
  browser = await chromium.launch()
  page = await browser.newPage({ viewport: { width: 390, height: 844 } })
})
after(async () => {
  await browser.close()
})

const ring = 'box-shadow:0 0 0 3px rgb(59 130 246 / 0.5)'
const focusRingFaultsOf = async (html, insideOverlay = false) => {
  await page.setContent(`<!doctype html><html><body>${html}</body></html>`)
  return (await page.evaluate(markFocusRingFaults, { insideOverlay, known: knownMissingRings })).map(({ kind, text }) => ({ kind, text }))
}
const missingRing = (text) => [{ kind: 'focus ring is missing', text }]

const missingRings = [
  { name: 'a button with outline: none and no ring', html: '<button style="outline:none">Save</button>' },
  { name: 'a link with outline: none and no ring', html: '<a href="/" style="outline:none">Save</a>' },
  { name: 'an option that only changes its text color on focus', html: '<style>[role=option]{outline:none}[role=option]:focus{color:red}</style><div role="listbox"><div role="option" tabindex="0">Save</div></div>' },
  { name: 'a button that only changes its background on focus', html: '<style>button{outline:none}button:focus-visible{background:#eee}</style><button>Save</button>' },
  { name: 'a button with a ring of a transparent color', html: '<style>button{outline:none}button:focus-visible{box-shadow:0 0 0 3px transparent}</style><button>Save</button>' },
  { name: 'a button that has its ring before the focus too', html: `<button style="outline:none;${ring}">Save</button>` },
  { name: 'a text box with outline: none and no ring', html: '<input aria-label="Save" style="outline:none">' },
  { name: 'an option with a highlight box that does not follow the focus', html: `<style>[role=option]{outline:none;position:relative}</style>
    <div role="listbox"><div role="option" tabindex="0">Save<span aria-hidden="true" style="position:absolute;inset:0;z-index:-1;background:#eee"></span></div></div>` },
]

for (const { name, html } of missingRings) {
  test(`reports ${name}`, async () => {
    assert.deepEqual(await focusRingFaultsOf(html), missingRing('Save'))
  })
}

const shownRings = [
  { name: 'a button with the outline of the browser', html: '<button>Save</button>' },
  { name: 'a button with a box shadow ring on :focus-visible', html: `<style>button{outline:none}button:focus-visible{${ring}}</style><button>Save</button>` },
  { name: 'a button with an outline on :focus-visible', html: '<style>button{outline:none}button:focus-visible{outline:2px solid blue}</style><button>Save</button>' },
  { name: 'a ring that comes in with a transition', html: `<style>button{outline:none;transition:box-shadow 2s}button:focus-visible{${ring}}</style><button>Save</button>` },
  { name: 'a ring on a ::after box', html: `<style>button{outline:none;position:relative}button:focus-visible::after{content:"";position:absolute;inset:0;${ring}}</style><button>Save</button>` },
  { name: 'a ring on the group that holds the text box', html: `<style>input{outline:none}div:focus-within{${ring}}</style><div><input aria-label="Save"></div>` },
  { name: 'a ring on the group that holds two text boxes', html: `<style>input{outline:none}div:focus-within{${ring}}</style><div><input aria-label="Save"><input aria-label="Save"></div>` },
  { name: 'a ring on a group in a dialog that takes the focus back after a blur', html: `<style>input{outline:none}div.group:focus-within{${ring}}</style>
    <script>document.addEventListener('focusout', (event) => { if (!event.relatedTarget) event.target.focus() })</script>
    <div class="group"><input aria-label="Save"><input aria-label="Save"></div><button>Close</button>` },
  { name: 'the one tabbable option of a list box that shows the focus with its background', html: `<style>[role=option]{outline:none}[role=option]:focus{background:#eee}</style>
    <script>document.addEventListener('focusout', (event) => { if (!event.relatedTarget) event.target.focus() })</script>
    <div role="dialog"><div role="listbox"><div><div role="option" tabindex="0">Save</div><div role="option" tabindex="-1">Other</div></div></div></div>`, insideOverlay: true },
  { name: 'the focused one of two options in a box of display: contents', html: `<style>[role=option]{outline:none}[role=option]:focus-visible{${ring}}</style>
    <div style="display:contents"><div role="listbox"><div role="option" tabindex="0">Save</div><div role="option" tabindex="-1" style="box-shadow:0 1px 2px #000">Other</div></div></div>` },
  { name: 'a ring that React Aria sets with data-focus-visible after the focus event', html: `<style>button{outline:none}[data-focus-visible]{${ring}}</style>
    <button onfocus="queueMicrotask(() => this.setAttribute('data-focus-visible', ''))" onblur="this.removeAttribute('data-focus-visible')">Save</button>` },
  { name: 'a visually hidden checkbox whose box draws the ring', html: `<style>input{outline:none}label:has(input:focus-visible) span.box{${ring}}</style>
    <label><span style="position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0,0,0,0)"><input type="checkbox"></span><span class="box">Save</span></label>` },
  { name: 'an option that a highlight box moves to in an animation frame, as @animate-ui does', html: `<style>[role=option]{outline:none;position:relative}</style>
    <script>
      document.addEventListener('focusin', (event) => requestAnimationFrame(() => {
        const highlight = document.querySelector('.highlight')
        if (event.target.matches('[role=option]')) event.target.append(highlight)
        highlight.animate([{ opacity: 0 }, { opacity: 1 }], 2000)
      }))
    </script>
    <div role="listbox"><div role="option" tabindex="0">Save</div><div role="option" tabindex="0">Other<span class="highlight" aria-hidden="true" style="position:absolute;inset:0;z-index:-1;background:#eee"></span></div></div>` },
  { name: 'a button that the focus of the button before it removes', html: `<button style="outline:none" onfocus="document.querySelector('.gone')?.remove(); this.style.boxShadow = '0 0 0 3px blue'" onblur="this.style.boxShadow = ''">Save</button>
    <button class="gone" style="outline:none">Save</button>` },
  { name: 'a button that the Tab key does not reach', html: '<button tabindex="-1" style="outline:none">Save</button>' },
  { name: 'a disabled button', html: '<button disabled style="outline:none">Save</button>' },
  { name: 'a hidden button', html: '<button style="outline:none;display:none">Save</button>' },
  { name: 'a ring that React Aria shows only after a key, when the last input was a click', html: `<style>button{outline:none}[data-focus-visible]{${ring}}</style>
    <script>
      let keyboard = false
      document.addEventListener('keydown', () => { keyboard = true }, true)
      document.addEventListener('pointerdown', () => { keyboard = false }, true)
      document.addEventListener('focusin', (event) => { if (keyboard) event.target.setAttribute('data-focus-visible', '') })
      document.addEventListener('focusout', (event) => event.target.removeAttribute('data-focus-visible'))
      document.dispatchEvent(new PointerEvent('pointerdown'))
    </script>
    <button>Save</button>` },
  { name: 'a known missing ring: an invalid text box', html: '<input aria-invalid="true" aria-label="Save" style="outline:none">' },
  { name: 'a button outside the open overlay', html: '<button style="outline:none">Save</button><div role="dialog"><button>Close</button></div>', insideOverlay: true },
]

for (const { name, html, insideOverlay } of shownRings) {
  test(`does not report ${name}`, async () => {
    assert.deepEqual(await focusRingFaultsOf(html, insideOverlay), [])
  })
}

test('gives the focus back to no element and keeps no transition off after the focus ring check', async () => {
  await focusRingFaultsOf(`<style>button{transition:color 1s}</style><button>Save</button>`)
  assert.deepEqual(await page.evaluate(() => [document.activeElement === document.body, getComputedStyle(document.querySelector('button')).transitionDuration]), [true, '1s'])
})

const touchTargetFaultsOf = async (html) => {
  await page.setContent(`<!doctype html><html><body>${html}</body></html>`)
  return (await page.evaluate(markTouchTargetFaults, { known: knownSmallTargets })).map(({ kind, text, how }) => ({ kind, text, how }))
}

const smallTargets = [
  { name: 'a button of 36 px', html: '<button style="height:36px;width:80px">Save</button>', how: 'is 80x36 px, under the 44x44 px of a touch target' },
  { name: 'an icon button of 32 px', html: '<button aria-label="Save" style="width:32px;height:32px;padding:0"></button>', how: 'is 32x32 px, under the 44x44 px of a touch target' },
  { name: 'a link that is a block of 24 px', html: '<a href="/" style="display:block;width:200px;height:24px">Save</a>', how: 'is 200x24 px, under the 44x44 px of a touch target' },
  { name: 'a visually hidden checkbox whose box is 16 px', html: `<label style="display:inline-block;width:16px;height:16px">
    <span style="position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0,0,0,0)"><input type="checkbox" aria-label="Save"></span></label>`, how: 'is 16x16 px, under the 44x44 px of a touch target' },
  { name: 'a tab of a tab list with a roving tab index', html: '<div role="tablist"><button role="tab" tabindex="-1" style="height:30px;width:80px">Save</button></div>', how: 'is 80x30 px, under the 44x44 px of a touch target' },
]

for (const { name, html, how } of smallTargets) {
  test(`reports ${name}`, async () => {
    assert.deepEqual(await touchTargetFaultsOf(html), [{ kind: 'touch target is small', text: 'Save', how }])
  })
}

const largeTargets = [
  { name: 'a button of 44 px', html: '<button style="height:44px;width:44px;padding:0">Save</button>' },
  { name: 'a button of 32 px with an ::after box that makes the target 48 px', html: `<style>button{position:relative;width:32px;height:32px;padding:0}
    button::after{content:"";position:absolute;inset:-8px}</style><button aria-label="Save"></button>` },
  { name: 'a visually hidden checkbox whose label is 44 px', html: `<label style="display:flex;width:200px;height:44px">
    <span style="position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0,0,0,0)"><input type="checkbox"></span>Save</label>` },
  { name: 'a segment of a date field of 44 px', html: `<div role="group" style="display:flex;width:200px;height:44px">
    <div role="spinbutton" data-type="hour" tabindex="0" aria-label="Save" style="width:12px;height:24px"></div></div>` },
  { name: 'the input of the Known words field', html: '<div data-slot="known-words-field" style="height:44px"><input aria-label="Save" style="height:36px"></div>' },
  { name: 'a link in a line of text', html: '<p>Read the <a href="/">terms</a> before you save.</p>' },
  { name: 'a disabled button', html: '<button disabled style="height:20px">Save</button>' },
  { name: 'a hidden button', html: '<button style="display:none">Save</button>' },
  { name: 'a button that the Tab key does not reach', html: '<button tabindex="-1" style="height:20px">Save</button>' },
]

for (const { name, html } of largeTargets) {
  test(`does not report ${name}`, async () => {
    assert.deepEqual(await touchTargetFaultsOf(html), [])
  })
}

test('turns off the transitions with no style element, which the Content Security Policy of a Server page refuses', async () => {
  const refusals = []
  const listen = (message) => {
    if (message.type() === 'error') refusals.push(message.text())
  }
  page.on('console', listen)
  try {
    await page.setContent(`<!doctype html><html><head><meta http-equiv="Content-Security-Policy" content="style-src 'none'"></head><body><button>Save</button></body></html>`)
    assert.deepEqual(await page.evaluate(markFocusRingFaults, { insideOverlay: false, known: knownMissingRings }), [])
    assert.deepEqual(refusals, [])
  } finally {
    page.off('console', listen)
  }
})

const web = 'https://localhost:5173'
for (const url of [`${web}/`, `${web}/settings`]) {
  test(`checks ${url}, a page of Recall`, () => {
    assert.equal(ownsPageOf(url, web), true)
  })
}
for (const url of ['http://localhost:8180/realms/recall/protocol/openid-connect/auth', `${web}/backwave`, `${web}/backwave/queues`]) {
  test(`does not check ${url}, a page that Recall does not make`, () => {
    assert.equal(ownsPageOf(url, web), false)
  })
}
