import path from 'node:path'

const configs = [
  { width: 320, height: 640, scheme: 'light', fontSize: 16 },
  { width: 320, height: 640, scheme: 'dark', fontSize: 16 },
  { width: 390, height: 844, scheme: 'light', fontSize: 16 },
  { width: 390, height: 844, scheme: 'dark', fontSize: 16 },
  { width: 1280, height: 800, scheme: 'light', fontSize: 16 },
  { width: 1280, height: 800, scheme: 'dark', fontSize: 16 },
  { width: 320, height: 640, scheme: 'light', fontSize: 24 },
  { width: 390, height: 844, scheme: 'light', fontSize: 24 },
  { width: 1280, height: 800, scheme: 'light', fontSize: 24 },
]
// The touch target check runs at one phone config. A dark scheme or a larger font does not make a control smaller.
const isPhone = ({ width, height, scheme, fontSize }) => width === 390 && height === 844 && scheme === 'light' && fontSize === 16
const configName = ({ width, scheme, fontSize }) => `${width}px ${scheme} ${fontSize}px font`
// A new font size closes an open submenu, so the sweep of an overlay keeps the size and the font of the recipe.
const overlayConfigs = ({ width, height }) => [
  { width, height, scheme: 'light', fontSize: 16 },
  { width, height, scheme: 'dark', fontSize: 16 },
]

const longName = 'Maximilianbartholomewalexandervanderwesthuizenmontgomerysmythesinclairfitzgeraldworthingtonhughesson'
const longEmail = 'maximilian.bartholomew-alexander.vanderwesthuizen@long-subdomain.example-company-name.com'
const nameKeys = new Set(['name', 'title', 'summary', 'description', 'label', 'firstName', 'lastName', 'fullName', 'tenantName',
  'requestedBy', 'given_name', 'family_name', 'fileName', 'canonicalTerm'])
const emailKeys = new Set(['email'])

function longValues() {
  const seen = new Map()
  const originals = new Map()
  const longFor = (key, value) => {
    const seenKey = `${emailKeys.has(key) ? 'email' : 'name'}|${value}`
    if (!seen.has(seenKey)) {
      const id = String(seen.size).padStart(3, '0')
      seen.set(seenKey, emailKeys.has(key) ? longEmail.replace('@', `${id}@`) : longName.slice(0, -id.length) + id)
      originals.set(seen.get(seenKey), value)
    }
    return seen.get(seenKey)
  }
  const rewrites = (key, value) => typeof value === 'string' && value !== '' && (nameKeys.has(key) || emailKeys.has(key))
  const walk = (node) => {
    if (Array.isArray(node)) return node.map(walk)
    if (!node || typeof node !== 'object') return node
    if (typeof node.type === 'string' && 'value' in node) {
      return rewrites(node.type, node.value) ? { ...node, value: longFor(node.type, node.value) } : node
    }
    return Object.fromEntries(Object.entries(node).map(([key, value]) => [key, rewrites(key, value) ? longFor(key, value) : walk(value)]))
  }
  // The page sends some names back as keys, such as the label of a People proposal. A request gets the value of the Server again.
  const restore = (node) => {
    if (typeof node === 'string') return originals.get(node) ?? node
    if (Array.isArray(node)) return node.map(restore)
    if (!node || typeof node !== 'object') return node
    return Object.fromEntries(Object.entries(node).map(([key, value]) => [key, restore(value)]))
  }
  return { walk, restore }
}

// The request body limit of Kestrel in the Server. The Server answers a larger body with a 413 and closes the connection
// while the body still comes. Chromium reads that early answer, but route.fetch sends the body from Node, and Node
// often fails with no answer. So the browser itself sends such a request, and the sweep does not change its answer.
const SERVER_BODY_LIMIT_BYTES = 30_000_000

const parsedOrUndefined = (text) => {
  try {
    return JSON.parse(text)
  } catch {
    return undefined
  }
}

export async function routeLongValues(context, webUrl) {
  const { walk: rewrite, restore } = longValues()
  await context.route((url) => url.origin === new URL(webUrl).origin && (url.pathname.startsWith('/api/') || url.pathname === '/auth/me'),
    async (route) => {
      if ((route.request().postDataBuffer()?.length ?? 0) > SERVER_BODY_LIMIT_BYTES) return route.continue()
      const sent = route.request().postData()
      const sentJson = sent && (route.request().headers()['content-type'] ?? '').includes('json') ? parsedOrUndefined(sent) : undefined
      const response = await route.fetch(sentJson === undefined ? undefined : { postData: JSON.stringify(restore(sentJson)) }).catch(() => null)
      if (!response) return route.abort().catch(() => {})
      const { 'content-length': _, ...headers } = response.headers()
      if (!(headers['content-type'] ?? '').includes('json')) return route.fulfill({ response })
      const json = await response.json().catch(() => undefined)
      if (json === undefined) return route.fulfill({ response })
      return route.fulfill({ response, headers, json: rewrite(json) })
    })
}

export const blockWebFonts = (context) => context.route(/\.(woff2?|ttf|otf)(\?|$)/, (route) => route.abort())

export function trackLastFocused() {
  document.addEventListener('focusin', (event) => {
    window.__sweepFocused = event.target
  }, true)
}

// React Aria gives the focus back in the animation frame after an overlay unmounts, so for one frame it is on the body.
// The check waits two frames, because a callback of the first frame can run before the callback of React Aria.
// A hidden headed window runs no frames, so the wait also ends after 100 ms.
async function readFocusLoss() {
  await new Promise((resolve) => {
    requestAnimationFrame(() => requestAnimationFrame(resolve))
    setTimeout(resolve, 100)
  })
  const el = window.__sweepFocused
  if (!el || (document.activeElement && document.activeElement !== document.body)) return null
  const reason = !el.isConnected ? 'was removed' : el.matches(':disabled') ? 'was disabled'
    : el.closest('[inert]') ? 'became inert' : !el.checkVisibility() ? 'was hidden' : null
  if (!reason) return null
  window.__sweepFocused = null
  const name = el.getAttribute('aria-label') ?? el.textContent.trim().replace(/\s+/g, ' ').slice(0, 60)
  return { element: `${el.getAttribute('role') ?? el.tagName.toLowerCase()} "${name}"`, reason }
}

function markLayoutFaults() {
  document.querySelectorAll('[data-sweep-fault]').forEach((el) => el.removeAttribute('data-sweep-fault'))
  const isHidden = (el) => {
    while (el.parentElement && getComputedStyle(el).display === 'contents') el = el.parentElement
    if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return true
    for (let node = el; node; node = node.parentElement) {
      if (getComputedStyle(node).display === 'contents') continue
      const box = node.getBoundingClientRect()
      if (getComputedStyle(node).clip !== 'auto' || (box.width <= 1 && box.height <= 1)) return true
    }
    return false
  }
  const clipsContent = (overflow) => overflow === 'hidden' || overflow === 'clip'
  const scrolls = (overflow) => overflow === 'auto' || overflow === 'scroll'
  const label = (el) => el.dataset.slot ?? el.closest('[data-slot]')?.dataset.slot ?? el.tagName.toLowerCase()
  const textOf = (el) => el.textContent.trim().replace(/\s+/g, ' ').slice(0, 80)
  const oneLine = (value) => (value ?? '').trim().replace(/\s+/g, ' ')
  // The sweep cannot tell whether a press shows the full value. It only finds that the title or the name holds it.
  const canShowFullValue = (el) => {
    const host = el.closest('a[href], button, input, select, textarea, summary, [tabindex]')
    if (!host || host.matches(':disabled, [aria-disabled="true"]')) return false
    // A roving tabindex gives -1 to each item of a composite widget but the current one. The arrow keys focus the others.
    if (host.tabIndex < 0 && !host.closest('[role=tablist], [role=menu], [role=listbox], [role=grid], [role=toolbar], [role=tree]')) return false
    const full = oneLine(el.textContent)
    const labelledBy = host.getAttribute('aria-labelledby')?.split(/\s+/).map((id) => document.getElementById(id)?.textContent).join(' ')
    const name = host.getAttribute('aria-label') ?? labelledBy ?? host.textContent
    return [host.getAttribute('title'), name].some((value) => oneLine(value).includes(full))
  }
  const ownText = (el) => [...el.childNodes].filter((node) => node.nodeType === Node.TEXT_NODE && node.textContent.trim())
  const textRect = (text) => {
    const range = document.createRange()
    range.setStartBefore(text[0])
    range.setEndAfter(text[text.length - 1])
    return range.getBoundingClientRect()
  }
  const faults = []
  const add = (el, fault) => {
    el.setAttribute('data-sweep-fault', `${el.getAttribute('data-sweep-fault') ?? ''} ${faults.length}`.trim())
    faults.push({ element: label(el), text: textOf(el), ...fault })
  }

  const width = document.documentElement.clientWidth
  const overlays = '[role=dialog], [role=alertdialog], [role=menu], [role=listbox], [role=tooltip], [data-slot=popover-content]'
  for (const el of document.querySelectorAll(overlays)) {
    if (isHidden(el) || el.parentElement?.closest(overlays)) continue
    const box = el.getBoundingClientRect()
    if (box.left < -1 || box.right > width + 1) {
      add(el, { kind: 'overlay goes past the window', how: `spans ${Math.round(box.left)} to ${Math.round(box.right)} px in a ${width} px window` })
    }
  }

  // React Aria sets an inline max-height from the space on the page, and an inline style wins over a class.
  for (const el of document.querySelectorAll('[style*="max-height"]')) {
    if (isHidden(el)) continue
    const inline = [el.style.getPropertyValue('max-height'), el.style.getPropertyPriority('max-height')]
    el.style.removeProperty('max-height')
    const classMax = getComputedStyle(el).maxHeight
    el.style.setProperty('max-height', ...inline)
    if (!classMax.endsWith('px')) continue
    const height = el.getBoundingClientRect().height
    if (height > parseFloat(classMax) + 1) {
      add(el, { kind: 'list grows past its max height', how: `is ${Math.round(height)} px high, and its class sets a max height of ${Math.round(parseFloat(classMax))} px` })
    }
  }

  const hasFixedHeight = (el) => {
    const height = el.getBoundingClientRect().height
    const inline = [el.style.getPropertyValue('height'), el.style.getPropertyPriority('height')]
    el.style.setProperty('height', 'auto', 'important')
    const contentHeight = el.getBoundingClientRect().height
    el.style.removeProperty('height')
    if (inline[0]) el.style.setProperty('height', ...inline)
    return Math.abs(contentHeight - height) > 1
  }
  for (const bar of document.querySelectorAll('header, [role=toolbar]')) {
    if (isHidden(bar) || !hasFixedHeight(bar)) continue
    const walker = document.createTreeWalker(bar, NodeFilter.SHOW_TEXT)
    const rects = []
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      if (!node.textContent.trim() || isHidden(node.parentElement)) continue
      const range = document.createRange()
      range.selectNodeContents(node)
      rects.push(...[...range.getClientRects()].filter((rect) => rect.width > 0 && rect.height > 0))
    }
    let lines = 0
    let lineBottom = -Infinity
    for (const rect of rects.sort((a, b) => a.top - b.top)) {
      if (rect.top >= lineBottom - 1) lines++
      lineBottom = Math.max(lineBottom, rect.bottom)
    }
    const box = bar.getBoundingClientRect()
    const element = bar.dataset.slot ?? bar.getAttribute('role') ?? bar.tagName.toLowerCase()
    if (lines > 1) add(bar, { kind: 'fixed-height bar wraps', element, how: `has its text on ${lines} lines` })
    else if (rects.some((rect) => rect.top < box.top - 1 || rect.bottom > box.bottom + 1)) {
      add(bar, { kind: 'fixed-height bar wraps', element, how: 'has text that runs out of its height' })
    }
  }

  if (document.documentElement.scrollWidth > width + 1) {
    const past = (right) => right > width + 1
    const clippedInside = (node) => {
      for (; node && node !== document.body; node = node.parentElement) {
        if (getComputedStyle(node).overflowX !== 'visible' && !past(node.getBoundingClientRect().right)) return true
      }
      return false
    }
    const wide = [...document.querySelectorAll('body *')].filter((el) => {
      if (isHidden(el)) return false
      const right = el.getBoundingClientRect().right
      const text = ownText(el)
      if (past(right)) return !past(el.parentElement?.getBoundingClientRect().right ?? 0) && !clippedInside(el.parentElement)
      return text.length > 0 && past(textRect(text).right) && !clippedInside(el)
    })
    for (const el of wide.slice(0, 3)) {
      const right = Math.max(el.getBoundingClientRect().right, ownText(el).length ? textRect(ownText(el)).right : 0)
      add(el, { kind: 'page scrolls sideways', how: `ends at ${Math.round(right)} px in a ${width} px window` })
    }
    if (!wide.length) {
      add(document.body, { kind: 'page scrolls sideways', element: 'page', text: '', how: `is ${document.documentElement.scrollWidth} px wide in a ${width} px window` })
    }
  }

  for (const el of document.querySelectorAll('body *')) {
    const text = ownText(el)
    if (!text.length || isHidden(el)) continue
    const style = getComputedStyle(el)
    const cutX = clipsContent(style.overflowX) && el.scrollWidth > el.clientWidth + 1
    const cutY = clipsContent(style.overflowY) && el.scrollHeight > el.clientHeight + 1
    if (cutX || cutY) {
      const ellipsis = (cutX && style.textOverflow === 'ellipsis') || (cutY && style.webkitLineClamp !== 'none')
      if (!ellipsis) add(el, { kind: 'text is cut', how: 'cut with no ellipsis' })
      else if (!canShowFullValue(el)) add(el, { kind: 'text is cut', how: 'ends with an ellipsis, and no focusable element shows the full value' })
      continue
    }
    const shown = { ...textRect(text).toJSON() }
    let checkX = true
    let checkY = true
    for (let node = el.parentElement; node && node !== document.body && (checkX || checkY); node = node.parentElement) {
      const nodeStyle = getComputedStyle(node)
      const clip = node.getBoundingClientRect()
      const outX = checkX && clipsContent(nodeStyle.overflowX) && (shown.left < clip.left - 1 || shown.right > clip.right + 1)
      const outY = checkY && clipsContent(nodeStyle.overflowY) && (shown.top < clip.top - 1 || shown.bottom > clip.bottom + 1)
      if (outX) Object.assign(shown, { left: Math.max(shown.left, clip.left), right: Math.min(shown.right, clip.right) })
      if (outY) Object.assign(shown, { top: Math.max(shown.top, clip.top), bottom: Math.min(shown.bottom, clip.bottom) })
      if (shown.right <= shown.left || shown.bottom <= shown.top) break
      if (outX || outY) {
        add(el, { kind: 'text is cut', how: `runs out of the ${label(node)} that clips it` })
        break
      }
      checkX &&= !scrolls(nodeStyle.overflowX)
      checkY &&= !scrolls(nodeStyle.overflowY)
    }
  }

  // A heading shows its overflow, so a word that is wider than the heading runs over the gutter but can stay inside the window.
  // Each text node counts only up to the edges of a box inside the heading that clips it, for example a title that truncates.
  const shownTextOf = (heading) => {
    const shown = { left: Infinity, right: -Infinity }
    const walker = document.createTreeWalker(heading, NodeFilter.SHOW_TEXT)
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      if (!node.textContent.trim() || isHidden(node.parentElement)) continue
      const range = document.createRange()
      range.selectNodeContents(node)
      let { left, right } = range.getBoundingClientRect()
      for (let box = node.parentElement; box !== heading; box = box.parentElement) {
        if (!clipsContent(getComputedStyle(box).overflowX)) continue
        const clip = box.getBoundingClientRect()
        left = Math.max(left, clip.left)
        right = Math.min(right, clip.right)
      }
      if (right <= left) continue
      shown.left = Math.min(shown.left, left)
      shown.right = Math.max(shown.right, right)
    }
    return shown
  }
  for (const heading of document.querySelectorAll('h1, h2, h3, h4, h5, h6, [role=heading]')) {
    if (!heading.offsetWidth || isHidden(heading)) continue
    const style = getComputedStyle(heading)
    if (style.display === 'inline' || style.overflowX !== 'visible') continue
    const rect = heading.getBoundingClientRect()
    const scale = rect.width / heading.offsetWidth
    const left = rect.left + (heading.clientLeft + parseFloat(style.paddingLeft)) * scale
    const right = left + (heading.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight)) * scale
    const shown = shownTextOf(heading)
    const overrun = Math.max(0, shown.right - right) + Math.max(0, left - shown.left)
    if (overrun > 1) {
      add(heading, { kind: 'heading text runs past its box', element: heading.dataset.slot ?? heading.tagName.toLowerCase(),
        how: `runs ${Math.round(overrun)} px past the ${Math.round(right - left)} px of its box` })
    }
  }
  return faults
}

// The elements that show no focus ring today, each with the reason. Remove an entry when its element shows a ring.
export const knownMissingRings = [
  // Input, Textarea, and the Known words field: the aria-invalid ring wins over the focus ring, so the focus does not
  // change an invalid field. The fix changes the look of shared components in ui/, so a person decides it.
  'input[aria-invalid=true], textarea[aria-invalid=true]',
]

// Each element that the Tab key reaches shows a focus ring when the keyboard focuses it: an outline or a box shadow that
// the focus adds to the element, to one of its three nearest ancestors, or to the box that draws a visually hidden input.
// An item of a list, a menu, a grid, or a tree can show it with a background instead, or with a hidden box inside it
// that has a background, such as the highlight that @animate-ui moves from item to item.
// focus({ focusVisible: true }) matches :focus-visible, so the check presses no key. Transitions are off while it runs,
// so that a ring shows at once.
// With an open overlay, it checks only the elements in the overlay, because a focus outside closes a popover.
export async function markFocusRingFaults({ insideOverlay, known }) {
  document.querySelectorAll('[data-sweep-fault]').forEach((el) => el.removeAttribute('data-sweep-fault'))
  // React Aria sets data-focus-visible only when the last input was a key, and a recipe often ends with a click. A key
  // event on the document sets the keyboard mode, as a press of Tab does, and no element gets it.
  document.dispatchEvent(new KeyboardEvent('keydown', { key: 'F24', bubbles: true }))
  document.dispatchEvent(new KeyboardEvent('keyup', { key: 'F24', bubbles: true }))
  const overlays = '[role=dialog], [role=alertdialog], [role=menu], [role=listbox], [data-slot=popover-content]'
  const root = insideOverlay ? [...document.querySelectorAll(overlays)].filter((el) => el.checkVisibility()).at(-1) : document.body
  if (!root) return []
  const focusable = [...root.querySelectorAll('a[href], button, input:not([type=hidden]), select, textarea, summary, [tabindex], [contenteditable]')]
    .filter((el) => !el.matches(':disabled') && !el.closest('[inert]') && el.checkVisibility({ visibilityProperty: true }))
  const tabbable = focusable.filter((el) => el.tabIndex >= 0 && !known.some((selector) => el.matches(selector)))
  // An item of a list, a menu, a grid, or a tree may show the focus with its background, as the arrow keys move it.
  const item = '[role=option], [role^=menuitem], [role=gridcell], [role=row], [role=treeitem]'
  // A box of display: contents has no size, and it does not clip.
  const isClipped = (el) => {
    const style = getComputedStyle(el)
    if (style.display === 'contents') return false
    const box = el.getBoundingClientRect()
    return style.clip !== 'auto' || (box.width <= 1 && box.height <= 1)
  }
  const nodesOf = (el) => {
    let host = el
    for (let node = el; node && node !== document.body; node = node.parentElement) {
      if (isClipped(node)) host = node.parentElement
    }
    const nodes = [el, host, ...[...host.querySelectorAll('*')].slice(0, 200)]
    for (let node = host.parentElement, i = 0; node && node !== document.body && i < 3; node = node.parentElement, i++) nodes.push(node)
    return { host, nodes: [...new Set(nodes)] }
  }
  const isTransparent = (color) => color === 'transparent' || /,\s*0\)$|\/\s*0\)$/.test(color)
  // A computed box shadow lists its layers with commas, and a color such as rgba(0, 0, 0, 0) has commas too.
  const shadowLayers = (value) => (value === 'none' ? [] : value.split(/,(?![^(]*\))/).map((layer) => layer.trim()))
  const isShown = (layer) => {
    const color = layer.match(/^(\w+\([^)]*\)|transparent)/)?.[0] ?? ''
    return !isTransparent(color) && [...layer.slice(color.length).matchAll(/(-?[\d.]+)px/g)].some(([, length]) => parseFloat(length) !== 0)
  }
  // The highlight box is a child of the item, and it fills the item.
  const backgroundOf = (node) => {
    const box = node.getBoundingClientRect()
    const fills = (child) => {
      const childBox = child.getBoundingClientRect()
      return Math.abs(childBox.width - box.width) <= 2 && Math.abs(childBox.height - box.height) <= 2
    }
    return [node, ...[...node.children].filter((child) => child.matches('[aria-hidden=true]') && fills(child))]
      .map((el) => getComputedStyle(el).backgroundColor).filter((color) => !isTransparent(color))
      .map((color) => `background ${color}`).join(' ')
  }
  const ringsOf = (node) => ['', '::before', '::after'].map((pseudo) => {
    const style = getComputedStyle(node, pseudo || null)
    const outline = style.outlineStyle !== 'none' && parseFloat(style.outlineWidth) > 0 && !isTransparent(style.outlineColor)
      ? `outline ${style.outlineStyle} ${style.outlineWidth} ${style.outlineColor}` : ''
    const background = pseudo === '' && node.matches(item) ? backgroundOf(node) : ''
    return [outline, background, ...shadowLayers(style.boxShadow).filter(isShown)].filter(Boolean).join(' | ')
  })
  const faults = []
  // A constructed style sheet, because the Content Security Policy of a page that the Server renders refuses a style element.
  const noTransitions = new CSSStyleSheet()
  noTransitions.replaceSync('*, *::before, *::after { transition-duration: 0s !important; transition-delay: 0s !important; }')
  document.adoptedStyleSheets = [...document.adoptedStyleSheets, noTransitions]
  // React renders a state that a focus event sets, such as data-focus-visible, in a microtask.
  const rendered = () => new Promise((resolve) => setTimeout(resolve, 0))
  // A highlight moves to the focused item in an animation frame, with an animation. The check ends the animation.
  const frames = () => new Promise((resolve) => {
    requestAnimationFrame(() => requestAnimationFrame(resolve))
    setTimeout(resolve, 100)
  })
  const settled = async (el) => {
    await rendered()
    if (!el.matches(item)) return
    await frames()
    for (const animation of el.parentElement.getAnimations({ subtree: true })) {
      if (animation.effect?.getComputedTiming().endTime !== Infinity) animation.finish()
    }
  }
  // Before each element, the focus goes to an element outside the boxes that the check reads, so that a ring of a group
  // that holds both is off. With no such element, a blur. A dialog that holds the focus takes it back after a blur, and
  // then the focus goes to another item of the same group, such as another option of a list box. That element does not
  // open a list on focus.
  const opensOnFocus = '[role=combobox], [aria-haspopup]:not([aria-haspopup=false])'
  for (const el of tabbable) {
    // A focus of an element before it can remove it, as a row that a list renders again.
    if (!el.isConnected) continue
    const { host, nodes } = nodesOf(el)
    const candidates = focusable.filter((other) => !other.matches(opensOnFocus) && !host.contains(other) && !other.contains(el))
    const away = candidates.find((other) => !nodes.some((node) => node.contains(other)))
    if (away) {
      away.focus({ focusVisible: true, preventScroll: true })
      await settled(el)
    } else {
      // React Aria gives the focus back to a dialog in an animation frame after the blur. A hidden window runs no frames.
      document.activeElement?.blur()
      await frames()
    }
    if (!away && host.contains(document.activeElement) && candidates.length) {
      candidates[0].focus({ focusVisible: true, preventScroll: true })
      await settled(el)
    }
    const before = nodes.map(ringsOf)
    el.focus({ focusVisible: true, preventScroll: true })
    await settled(el)
    if (document.activeElement !== el) continue
    const after = nodes.map(ringsOf)
    const showsRing = after.some((rings, i) => rings.some((ring, part) => ring !== '' && ring !== before[i][part]))
    if (showsRing) continue
    el.setAttribute('data-sweep-fault', `${el.getAttribute('data-sweep-fault') ?? ''} ${faults.length}`.trim())
    const name = el.getAttribute('aria-label') ?? el.textContent.trim().replace(/\s+/g, ' ').slice(0, 80)
    faults.push({ kind: 'focus ring is missing', element: el.dataset.slot ?? el.closest('[data-slot]')?.dataset.slot ?? el.tagName.toLowerCase(),
      text: name, how: 'shows no outline or box shadow when the keyboard focuses it' })
  }
  document.activeElement?.blur()
  document.adoptedStyleSheets = document.adoptedStyleSheets.filter((sheet) => sheet !== noTransitions)
  return faults
}

// The controls that are smaller than a touch target today. Remove an entry when its control is 44 px in each direction.
export const knownSmallTargets = [
  // The input of Known words is 36 px, in a field of 44 px that gives the focus to the input on a click.
  '[data-slot=known-words-field] input',
]

// At the phone config, each control that the Tab key reaches, and each item of a tab list, a menu, or a list box, is at
// least 44 px in each direction. The size is the box of the control, or the box that draws a visually hidden input, with a
// ::before or ::after box that the control places over itself to make the target larger.
// A link in a line of text is not a control: WCAG 2.5.8 excepts it, because its size comes from the line.
export function markTouchTargetFaults({ known }) {
  // The size of a touch target on a phone, in CSS px. The Button of ui/ has max-md:min-h-11 max-md:min-w-11 for it.
  const target = 44
  document.querySelectorAll('[data-sweep-fault]').forEach((el) => el.removeAttribute('data-sweep-fault'))
  const isClipped = (el) => {
    const style = getComputedStyle(el)
    if (style.display === 'contents') return false
    const box = el.getBoundingClientRect()
    return style.clip !== 'auto' || (box.width <= 1 && box.height <= 1)
  }
  const visibleBoxOf = (el) => {
    // A press on a date field of React Aria focuses a segment, so the field is the target of each segment.
    if (el.matches('[role=spinbutton][data-type]') && el.closest('[role=group]')) return el.closest('[role=group]')
    let host = el
    for (let node = el; node && node !== document.body; node = node.parentElement) {
      if (isClipped(node)) host = node.parentElement
    }
    return host
  }
  const px = (value) => (value.endsWith('px') ? parseFloat(value) : null)
  const targetOf = (host) => {
    const box = host.getBoundingClientRect()
    let { width, height } = box
    for (const pseudo of ['::before', '::after']) {
      const style = getComputedStyle(host, pseudo)
      if (style.content === 'none' || style.display === 'none' || style.position !== 'absolute') continue
      const [top, right, bottom, left] = [style.top, style.right, style.bottom, style.left].map(px)
      if (left !== null && right !== null) width = Math.max(width, box.width - left - right)
      if (top !== null && bottom !== null) height = Math.max(height, box.height - top - bottom)
    }
    return { width, height }
  }
  const isInlineLink = (el) => {
    if (!el.matches('a[href]') || getComputedStyle(el).display !== 'inline') return false
    const line = el.parentElement
    return line !== null && line.textContent.trim().length > el.textContent.trim().length
  }
  const item = '[role=tab], [role=option], [role^=menuitem]'
  const controls = [...document.body.querySelectorAll('a[href], button, input:not([type=hidden]), select, textarea, summary, [tabindex], [contenteditable]')]
    .filter((el) => (el.tabIndex >= 0 || el.matches(item)) && !el.matches(':disabled') && !el.closest('[inert]')
      && el.checkVisibility({ opacityProperty: true, visibilityProperty: true }))
    .filter((el) => !known.some((selector) => el.matches(selector)) && !isInlineLink(el))
  const faults = []
  for (const el of controls) {
    const { width, height } = targetOf(visibleBoxOf(el))
    if (width >= target - 0.5 && height >= target - 0.5) continue
    el.setAttribute('data-sweep-fault', `${el.getAttribute('data-sweep-fault') ?? ''} ${faults.length}`.trim())
    const name = el.getAttribute('aria-label') ?? el.textContent.trim().replace(/\s+/g, ' ').slice(0, 80)
    faults.push({ kind: 'touch target is small', element: el.dataset.slot ?? el.closest('[data-slot]')?.dataset.slot ?? el.tagName.toLowerCase(),
      text: name, how: `is ${Math.round(width)}x${Math.round(height)} px, under the ${target}x${target} px of a touch target` })
  }
  return faults
}

// The focus ring and touch target checks hold the UI of Recall. The login page of the provider and the BackWave dashboard
// under /backwave come from other projects, so Recall cannot change them.
export const ownsPageOf = (url, webUrl) => new URL(url).origin === new URL(webUrl).origin && !new URL(url).pathname.startsWith('/backwave')

function recordFault(faults, measured, { at, url, config }) {
  const key = [new URL(url).pathname, measured.kind, measured.element, measured.text, measured.how.replace(/-?\d+/g, '')].join('|')
  const known = faults.find((fault) => fault.key === key)
  if (known) {
    if (!known.at.includes(at)) known.at.push(at)
    if (config && !known.configs.includes(configName(config))) known.configs.push(configName(config))
    return null
  }
  const fault = { key, ...measured, url, at: [at], configs: config ? [configName(config)] : [], screenshot: `sweep-${String(faults.length + 1).padStart(2, '0')}.png` }
  faults.push(fault)
  return fault
}

// A resize can cross a breakpoint and remount the element that has the focus. The sweep gives the focus back,
// or forgets the last focused element, so that the next focus check does not report a loss that the sweep caused.
// A loss from before the capture stays for the focus check at the end of the step.
// A capture that holds an open overlay is swept at the size and the font of the recipe, and its screenshots do not scroll.
export async function sweepCapture({ page, cdp, settle, outDir, capture, faults, holdsOverlay, webUrl }) {
  const url = page.url()
  const ownsPage = ownsPageOf(url, webUrl)
  const resting = { ...page.viewportSize(), scheme: 'light', fontSize: 16 }
  const scroll = await page.evaluate(() => [scrollX, scrollY])
  const focused = await page.evaluateHandle(() => document.activeElement)
  for (const config of holdsOverlay ? overlayConfigs(resting) : configs) {
    await applyConfig(page, cdp, settle, config)
    for (const [index, measured] of (await page.evaluate(markLayoutFaults)).entries()) {
      const fault = recordFault(faults, measured, { at: capture, url, config })
      if (fault) await screenshotOf(page, `[data-sweep-fault~="${index}"]`, path.join(outDir, fault.screenshot), { scroll: !holdsOverlay })
    }
    if (!ownsPage || !isPhone(config)) continue
    for (const [index, measured] of (await page.evaluate(markTouchTargetFaults, { known: knownSmallTargets })).entries()) {
      const fault = recordFault(faults, measured, { at: capture, url, config })
      if (fault) await screenshotOf(page, `[data-sweep-fault~="${index}"]`, path.join(outDir, fault.screenshot), { scroll: !holdsOverlay })
    }
  }
  await page.evaluate(() => document.querySelectorAll('[data-sweep-fault]').forEach((el) => el.removeAttribute('data-sweep-fault')))
  await applyConfig(page, cdp, settle, resting)
  await page.evaluate(([x, y]) => scrollTo(x, y), scroll)
  await page.evaluate(() => document.querySelectorAll('[aria-expanded=true]').forEach((el) => el.setAttribute('data-sweep-expanded', '')))
  const focusRingFaults = ownsPage ? await page.evaluate(markFocusRingFaults, { insideOverlay: Boolean(holdsOverlay), known: knownMissingRings }) : []
  for (const [index, measured] of focusRingFaults.entries()) {
    const fault = recordFault(faults, measured, { at: capture, url, config: resting })
    if (fault) await screenshotOf(page, `[data-sweep-fault~="${index}"]`, path.join(outDir, fault.screenshot), { scroll: !holdsOverlay })
  }
  await page.evaluate(([x, y]) => {
    document.querySelectorAll('[data-sweep-fault]').forEach((el) => el.removeAttribute('data-sweep-fault'))
    scrollTo(x, y)
  }, scroll)
  await focused.evaluate((el) => {
    if (!el || el === document.body) {
      window.__sweepFocused = null
      return
    }
    if (el.isConnected) el.focus({ preventScroll: true })
    window.__sweepFocused = document.activeElement === document.body ? null : document.activeElement
  })
  await focused.dispose()
  // The focus ring check moved the focus. A combobox that opens its list on focus opens it again when it gets the focus
  // back, so Escape closes a list that was closed at the capture.
  const opened = await page.evaluate(() => {
    const opened = document.querySelector('[aria-expanded=true]:not([data-sweep-expanded])') !== null
    document.querySelectorAll('[data-sweep-expanded]').forEach((el) => el.removeAttribute('data-sweep-expanded'))
    return opened
  })
  if (opened) {
    await page.keyboard.press('Escape')
    await settle()
  }
}

async function screenshotOf(page, selector, file, { scroll }) {
  const el = page.locator(selector).first()
  // Only the window scrolls. A scrollIntoView also scrolls each overflow: hidden ancestor, and the next config
  // then measures a page that the user cannot get to.
  await el.evaluate((node, scroll) => {
    if (scroll) scrollTo(scrollX, node.getBoundingClientRect().top + scrollY - innerHeight / 3)
    node.style.setProperty('outline', '3px solid red', 'important')
  }, scroll, { timeout: 1000 }).catch(() => {})
  await page.screenshot({ path: file })
  await el.evaluate((node) => node.style.removeProperty('outline'), null, { timeout: 1000 }).catch(() => {})
}

async function applyConfig(page, cdp, settle, { width, height, scheme, fontSize }) {
  await page.setViewportSize({ width, height })
  await page.emulateMedia({ colorScheme: scheme })
  await cdp.send('Page.setFontSizes', { fontSizes: { standard: fontSize, fixed: Math.round(fontSize * 13 / 16) } })
  await settle()
}

// An overlay gives the focus back to its trigger after its exit animation, so the check waits for the animations.
export async function sweepFocus({ page, settle, outDir, step, faults }) {
  await settle().catch(() => {})
  const loss = await page.evaluate(readFocusLoss).catch(() => null)
  if (!loss) return
  const measured = { kind: 'focus goes to the body', element: loss.element, text: '', how: `the focused element ${loss.reason}` }
  const fault = recordFault(faults, measured, { at: step, url: page.url() })
  if (fault) await page.screenshot({ path: path.join(outDir, fault.screenshot) }).catch(() => {})
}

export function report(faults) {
  if (!faults.length) return '# Sweep\n\nNo faults.\n'
  const lines = faults.map((fault, i) => [
    `${i + 1}. **${fault.kind}** on ${new URL(fault.url).pathname}: ${fault.element}${fault.text ? ` "${fault.text}"` : ''} ${fault.how}.`,
    `   At: ${fault.at.map((at) => `\`${at}\``).join(', ')}.`,
    ...(fault.configs.length ? [`   Configs: ${fault.configs.join(', ')}.`] : []),
    `   Screenshot: [${fault.screenshot}](${fault.screenshot}).`,
  ].join('\n'))
  return `# Sweep\n\n${faults.length} fault(s).\n\n${lines.join('\n')}\n`
}
