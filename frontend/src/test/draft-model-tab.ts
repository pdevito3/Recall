import { QueryClient } from '@tanstack/react-query'
import { vi } from 'vitest'

import type { JSONContent } from '@tiptap/react'

import { parseDocument } from '@/domain/sessions/editor/content'
import { ProblemDetailsError } from '@/lib/problem-details'

import { becomeCurrent, channels, clock, current, delay, everyTab, freshModel, locks, owner, runWaiting, storageWith, tokensIn, viaTab, world, type Random, type Row, type Waiting } from './draft-model-world'

let tabNames = 0

export function restartTabNames() {
  tabNames = 0
}

type DraftSaverModule = typeof import('@/domain/sessions/autosave/draft-saver')
type TabKeysModule = typeof import('@/domain/sessions/autosave/tab-keys')
type TabSaversModule = typeof import('@/domain/sessions/autosave/tab-savers')
type Saver = ReturnType<DraftSaverModule['draftSaverFor']>
export type Notice = ReturnType<TabSaversModule['draftNotices']>[number]

export interface Page {
  saver: Saver
  stopListening: () => void
  clientSessionId: string
  /** The words in the editor, or null while the page reads the entry or shows the words of another tab. */
  editor: string | null
  held: string | null
  /** Where the entry is edited, as the page last rendered it. */
  place: 'waiting' | 'here' | 'elsewhere'
  /** The page showed the words of another tab since it last edited, so a take opens the text that the read of the take gave. */
  wasElsewhere: boolean
}

/** The editor writes a document, so a word typed after a merge goes at the end of the last paragraph, and the text stays a document. */
function typedInto(text: string, token: string): string {
  const document = parseDocument(text)
  if (!document) return text ? `${text} ${token}` : token
  const blocks = document.content ?? []
  const last = blocks[blocks.length - 1] as JSONContent | undefined
  if (last?.type !== 'paragraph') return JSON.stringify({ ...document, content: [...blocks, { type: 'paragraph', content: [{ type: 'text', text: token }] }] })
  const content = last.content ?? []
  const end = content[content.length - 1] as JSONContent | undefined
  const typed = end?.type === 'text' && !end.marks ? [...content.slice(0, -1), { ...end, text: `${end.text ?? ''} ${token}` }] : [...content, { type: 'text', text: content.length > 0 ? ` ${token}` : token }]
  return JSON.stringify({ ...document, content: [...blocks.slice(0, -1), { ...last, content: typed }] })
}

const textOf = (token: string): JSONContent => ({ type: 'text', text: token })
const listItemOf = (token: string): JSONContent => ({ type: 'listItem', content: [{ type: 'paragraph', content: [textOf(token)] }] })

/** A word at the end of a paragraph or a heading, or in a list item, old or new. */
function withWordAtEnd(block: JSONContent, token: string, random: Random): JSONContent {
  if (block.type === 'bulletList') {
    const items = block.content ?? []
    const at = random.below(items.length + 1)
    if (at === items.length) return { ...block, content: [...items, listItemOf(token)] }
    const paragraphs = items[at].content ?? []
    const last = paragraphs[paragraphs.length - 1] ?? { type: 'paragraph' }
    return { ...block, content: items.map((item, index) => (index === at ? { ...item, content: [...paragraphs.slice(0, -1), withWordAtEnd(last, token, random)] } : item)) }
  }
  const content = block.content ?? []
  const end = content[content.length - 1] as JSONContent | undefined
  return { ...block, content: end?.type === 'text' && !end.marks ? [...content.slice(0, -1), { ...end, text: `${end.text ?? ''} ${token}` }] : [...content, textOf(content.length > 0 ? ` ${token}` : token)] }
}

/** Half of the words go at the end, as `typedInto` puts them. The others go into a heading, a paragraph, or a list, or start a new heading or list, so that a merge meets structure and changes side by side. */
export function typedSomewhere(text: string, token: string, random: Random): string {
  const roll = random.below(100)
  if (roll < 50) return typedInto(text, token)
  const document = parseDocument(text) ?? { type: 'doc', content: text.trim() ? [{ type: 'paragraph', content: [textOf(text)] }] : [] }
  const blocks = [...(document.content ?? [])]
  const at = random.below(blocks.length + 1)
  if (roll < 75 && blocks.length > 0) blocks[Math.min(at, blocks.length - 1)] = withWordAtEnd(blocks[Math.min(at, blocks.length - 1)], token, random)
  else if (roll < 88) blocks.splice(at, 0, { type: 'heading', attrs: { level: 2 }, content: [textOf(token)] })
  else blocks.splice(at, 0, { type: 'bulletList', content: [listItemOf(token)] })
  return JSON.stringify({ ...document, content: blocks })
}

/** The text with one word gone, as a person deletes it. */
function withoutWord(text: string, token: string): string {
  const cut = (words: string) => words.replace(new RegExp(`(^|\\s+)${token}(?=\\s|$)`), '')
  const document = parseDocument(text)
  if (!document) return cut(text)
  const strip = (node: JSONContent): JSONContent => {
    if (node.type === 'text') return { ...node, text: cut(node.text ?? '') }
    if (!node.content) return node
    return { ...node, content: node.content.map(strip).filter((child) => child.type !== 'text' || child.text !== '') }
  }
  return JSON.stringify(strip(document))
}

/** The text of the Draft of a row at a revision, as the read of the entry page gives it. A new entry has no text. */
function textAtRevision(row: Row | undefined, revision: number): string {
  if (row === undefined || revision === 0) return ''
  if (revision === row.draftRevision) return row.text
  return row.revisions.find(({ number }) => number === revision)?.text ?? ''
}

export class Tab {
  mod!: DraftSaverModule
  savers!: TabSaversModule
  keys!: TabKeysModule
  queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  page: Page | null = null
  isClosed = false
  tokenCount = 0

  /** The name of the tab in the steps of a run. */
  readonly name = (tabNames += 1)
  isFrozen = false
  /** The timers, answers, and messages that came while the tab was frozen, in order. */
  readonly waiting: Waiting[] = []

  async load() {
    everyTab.add(this)
    becomeCurrent(this)
    // The lock reads the lock manager of its page when its module loads.
    vi.stubGlobal('navigator', { locks: locks.managerFor(this) })
    vi.resetModules()
    this.mod = await import('@/domain/sessions/autosave/draft-saver')
    this.savers = await import('@/domain/sessions/autosave/tab-savers')
    this.keys = await import('@/domain/sessions/autosave/tab-keys')
    becomeCurrent(this)
    this.keys.joinTheOtherTabs(async () => {
      await Promise.race([this.savers.settleDraftSavers(), delay(4000)])
      return { wordsOnlyInMemory: this.savers.wordsOfThisTabOnlyInMemory(), hasUnsavedTags: false }
    })
    this.keys.watchOtherTabs(() => this.resume())
  }

  /** The browser stops the code of the tab: no timer, answer, message, or lock event reaches it until it wakes. */
  freeze() {
    this.isFrozen = true
  }

  wake() {
    this.isFrozen = false
    for (const one of this.waiting) clock.set(() => runWaiting(this, one), 0)
  }

  /** The effect of the root route: a load, a tab that left, a tab that the person sees again, or a network that returns. */
  resume() {
    if (!this.isClosed) void this.run(() => this.mod.resumeUnsentDrafts(owner, this.queryClient))
  }

  /** Runs code of this tab, so that a timer, a request, or a channel that it makes is of this tab. The code that it starts goes on as this tab. */
  run<T>(work: () => T): T {
    becomeCurrent(this)
    return work()
  }

  /** Reads the state of this tab, as a person who looks at it, also when it is frozen. */
  look<T>(work: () => T): T {
    const before = current
    becomeCurrent(this)
    try {
      return work()
    } finally {
      becomeCurrent(before)
    }
  }

  /** The entry page or the composer. It edits only while this tab holds the lock of the entry, and else it shows the words of the tab that edits. */
  openDraft(clientSessionId: string, sessionId: string | null, baseRevision: number, isNewEntry = false) {
    // As the entry page, the saver starts from the read of the page: the text of the Draft at its revision.
    const row = world.rows.find((other) => other.id === sessionId)
    const baseText = textAtRevision(row, baseRevision)
    const target = { owner, channel: 'raw' as const, clientSessionId, startedAt: '2026-11-07T00:00:00.000Z', sessionId, baseRevision, baseText }
    this.run(() => {
      const saver = this.mod.draftSaverFor(target, this.queryClient, isNewEntry)
      const page: Page = { saver, stopListening: () => undefined, clientSessionId, editor: null, held: null, place: 'waiting', wasElsewhere: false }
      this.page = page
      // A page opens its editor after the render, so a take of the words ends first.
      page.stopListening = saver.subscribe(() => queueMicrotask(() => this.notePlace(page)))
      saver.subscribeToNewWords((words) => {
        if (page.place === 'here') page.editor = words
      })
      this.notePlace(page)
    })
    this.resume()
  }

  /** The page edits from the moment that this tab holds the lock, and it opens the words of the saver or of the Draft. A page that lost the lock shows the words of the other tab, and it holds none. */
  private notePlace(page: Page) {
    if (this.isClosed || this.page !== page) return
    const place = page.saver.getSnapshot().editing
    if (place === page.place) return
    page.place = place
    if (place !== 'here') {
      if (place === 'elsewhere') page.wasElsewhere = true
      page.editor = null
      page.held = null
      return
    }
    const kept = page.saver.wordsToOpen()
    const id = page.saver.getSnapshot().sessionId
    // As the entry page: after a take with no words to open, the editor opens the text of the base with the held words joined, not an older read of the page.
    const ofTheTake = kept === null && page.wasElsewhere ? page.saver.wordsOfTheBase() : null
    page.wasElsewhere = false
    page.editor = kept ?? (ofTheTake === null ? null : page.saver.joinHoldInto(ofTheTake)) ?? (id ? null : '')
    page.held = page.saver.wordsInHold()
    if (page.editor === null) {
      page.saver.takeHold()
      void this.readInto(page, id as string)
    }
  }

  private async readInto(page: Page, id: string) {
    for (;;) {
      const session = await viaTab(this, () => world.getSession({ path: { id } })).catch((error: unknown) => (error instanceof ProblemDetailsError && error.status === 404 ? ('gone' as const) : null))
      if (this.isClosed || this.page !== page || page.place !== 'here' || page.editor !== null) return

      if (session === null) {
        await delay(2000)
        continue
      }
      this.run(() => {
        if (session === 'gone') {
          page.editor = page.saver.joinHoldInto('')
          return
        }
        page.saver.moveBaseTo(session.rawDraftRevision, session.rawText)
        page.editor = page.saver.joinHoldInto(session.rawText)
      })
      return
    }
  }

  /** False when the page shows the words of another tab, so the person cannot type. */
  type(token: string, random?: Random) {
    const page = this.page
    if (!page || page.place !== 'here') return false
    this.run(() => {
      if (page.editor === null) {
        page.held = typedInto(page.held ?? '', token)
        page.saver.holdInOutbox(page.held)
        return
      }
      page.editor = random ? typedSomewhere(page.editor, token, random) : typedInto(page.editor, token)
      page.saver.edit(page.editor)
    })
    return true
  }

  /** The words that a page with no edit shows. A storage event makes the page read them again. */
  wordsOfTheEditor() {
    return this.look(() => {
      this.savers.refreshWordsOfEditors()
      return this.page?.saver.getSnapshot().wordsOfTheEditor ?? null
    })
  }

  /** Edit here, on a page that shows the words of another tab. */
  editHere() {
    const page = this.page
    if (!page || page.place !== 'elsewhere') return false
    this.run(() => page.saver.takeHere())
    return true
  }

  /** The person deletes one word that the person typed. The answer is the word, or null when the screen shows none. */
  deleteAWord(random: Random): string | null {
    const page = this.page
    const own = tokensIn(page?.editor ?? '').filter((token) => token.startsWith('w'))
    if (!page || page.place !== 'here' || page.editor === null || own.length === 0) return null
    const token = own[random.below(own.length)]
    this.run(() => {
      page.editor = withoutWord(page.editor as string, token)
      page.saver.edit(page.editor)
    })
    return token
  }

  /** Done, or a move away from a page that shows the words of another tab. */
  done() {
    const page = this.page
    if (!page || (page.place === 'here' && (page.editor === null || page.saver.hasConflict()))) return
    this.run(() => {
      page.saver.flush()
      page.stopListening()
    })
    this.page = null
  }

  /** Show the newest words replaces the words of the notice on the page, so the person knows that those words leave the Draft. */
  async answerConflict(random: Random, trace: Trace) {
    const page = this.page
    if (!page || page.place !== 'here' || page.editor === null || page.saver.getSnapshot().conflict === null) return
    if (random.chance(0.5)) {
      const before = tokensIn(page.editor)
      const newest = await this.run(() => page.saver.takeNewestWords())
      if (newest !== null && this.page === page) {
        const after = tokensIn(newest)
        for (const token of before) if (!after.includes(token)) trace.knownToBeGone.add(token)
        page.editor = newest
      }
      return
    }
    const kept: unknown = await this.run(() => page.saver.keepWords(page.editor as string))
    if (typeof kept === 'string' && this.page === page) page.editor = kept
  }

  /** The effect of an open entry page: a newer Draft replaces the words on the screen when nothing is unsaved. */
  async refetch() {
    const page = this.page
    const id = page?.saver.getSnapshot().sessionId
    if (!page || !id || page.place !== 'here' || page.editor === null) return
    const session = await viaTab(this, () => world.getSession({ path: { id } })).catch(() => null)
    if (!session || this.isClosed || this.page !== page || page.place !== 'here') return
    this.run(() => {
      const { baseRevision, conflict } = page.saver.getSnapshot()
      if (session.rawDraftRevision <= baseRevision || page.saver.unsettledText() !== null || conflict !== null) return
      page.saver.moveBaseTo(session.rawDraftRevision, session.rawText)
      page.editor = session.rawText
    })
  }

  notices(): Notice[] {
    return this.look(() => this.savers.draftNotices())
  }

  /** A close that a person makes: the page hears `pagehide`, and its timers and listeners end. The browser frees its locks. */
  close() {
    this.run(() => {
      this.keys.noteThisTabLeaves()
      this.mod.stopDraftSavers()
    })
    this.isClosed = true
    channels.closeChannelsOf(this)
    locks.closeTabOf(this)
  }

  /** A crash: no `pagehide`, and no code of this tab writes to storage again. The browser frees its locks. */
  kill(storage: Storage) {
    const before = Object.keys(storage).map((key) => [key, storage.getItem(key) as string] as const)
    this.look(() => this.mod.stopDraftSavers())
    for (const key of Object.keys(storage)) storage.removeItem(key)
    for (const [key, value] of before) storage.setItem(key, value)
    this.isClosed = true
    channels.closeChannelsOf(this)
    locks.closeTabOf(this)
  }
}

export interface Trace {
  steps: string[]
  discarded: Set<string>
  typed: Set<string>
  /** The newest word that each tab typed into each entry. */
  lastTyped: Map<string, { token: string; clientSessionId: string }>
  /** A notice named these words, and the person answered it. */
  knownToBeGone: Set<string>
  /** The words that a person deleted, with the entry, and where the word is: not yet in the Draft, as a save in flight can still bring it, in the Draft, or out of it since. */
  deleted: Map<string, { clientSessionId: string; place: 'notYet' | 'inDraft' | 'left' }>
}

export function aScene() {
  const storage = storageWith(() => false)
  vi.stubGlobal('localStorage', storage)
  freshModel()
  everyTab.clear()
  return storage
}

/** A tab that opens the entry. It edits once the lock comes, unless another tab edits the entry. */
export async function aTabOn(clientSessionId: string, sessionId: string | null = null, baseRevision = 0) {
  const tab = new Tab()
  await tab.load()
  tab.openDraft(clientSessionId, sessionId, baseRevision)
  await vi.advanceTimersByTimeAsync(10)
  return tab
}

/** The same entry in another tab, as a person opens it from the list. */
export const aSecondTabOn = (row: Row) => aTabOn(row.clientSessionId, row.id, row.draftRevision)

export const pass = (ms: number) => vi.advanceTimersByTimeAsync(ms)
export const allKeys = (storage: Storage) => Object.keys(storage).map((key) => storage.getItem(key)).join(' ')
