import { vi } from 'vitest'

import { parseDocument } from '@/domain/sessions/editor/content'
import { ProblemDetailsError } from '@/lib/problem-details'

import type { Tab } from './draft-model-tab'

/** The time of the model clock, which the world fakes, as the Server stamps a save. */
export const stampOfNow = () => new Date().toISOString()

export const owner = 'person-a'

export const randomFrom = (seed: number) => {
  let state = seed >>> 0
  const next = () => {
    state = (state + 0x6d2b79f5) >>> 0
    let mixed = Math.imul(state ^ (state >>> 15), 1 | state)
    mixed = (mixed + Math.imul(mixed ^ (mixed >>> 7), 61 | mixed)) ^ mixed
    return ((mixed ^ (mixed >>> 14)) >>> 0) / 4294967296
  }
  return { below: (limit: number) => Math.floor(next() * limit), chance: (odds: number) => next() < odds }
}

export type Random = ReturnType<typeof randomFrom>

export interface Row {
  id: string
  clientSessionId: string
  text: string
  draftRevision: number
  latestRevision: number
  lastChunkRevision: number
  savedAt: string | null
  revisions: { number: number; text: string; claimedAt: string; tookAt: number | null }[]
  chunks: string[]
}

export const delay = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms))

/** Moves the clock in steps of 10 ms until the work ends. */
export async function passUntil<T>(work: Promise<T>): Promise<T> {
  const pending = Symbol('pending')
  for (;;) {
    const result = await Promise.race([work, Promise.resolve(pending)])
    if (result !== pending) return result as T
    await vi.advanceTimersByTimeAsync(10)
  }
}

/** The rules of `DraftSlot.Decide` on the Server, SES-36: a replay gets the answer of its first try, and only a base that is the current Draft wins. A request reaches the Server and answers later, also when its tab is gone. */
class ModelServer {
  rows: Row[] = []
  isDown = false
  losesNextReply = false
  refusesACreate = false
  latencyMs = () => 50
  readsTakeMs: number | null = null
  /** With MODEL_DEBUG, each save that a tab makes goes in the steps of the run. */
  noteSave: ((step: string) => void) | null = null

  private fault() {
    return new ProblemDetailsError({ type: 'about:blank', title: 'The server failed.', status: 503 })
  }

  private dto(row: Row) {
    return { id: row.id, clientSessionId: row.clientSessionId, rawText: row.text, cleanedText: null, rawDraftRevision: row.draftRevision, rawLatestRevision: row.latestRevision, cleanedDraftRevision: 0, cleanedLatestRevision: 0, cleanupStatus: 'NotRun', version: row.latestRevision, metadataVersion: 1 }
  }

  async addSession({ body }: { body: { clientSessionId: string; startedAt: string } }) {
    const latency = this.latencyMs()
    await delay(latency / 2)
    if (this.isDown) {
      await delay(latency / 2)
      throw this.fault()
    }
    if (this.refusesACreate) throw this.fault()
    let row = this.rows.find((other) => other.clientSessionId === body.clientSessionId)
    if (!row) {
      row = { id: `ses_${this.rows.length + 1}`, clientSessionId: body.clientSessionId, text: '', draftRevision: 0, latestRevision: 0, lastChunkRevision: 0, savedAt: null, revisions: [], chunks: [] }
      this.rows.push(row)
    }
    await delay(latency / 2)
    return this.dto(row)
  }

  async saveRaw({ path, body }: { path: { id: string }; body: { text: string; baseRevision: number; savedAt: string } }) {
    const latency = this.latencyMs()
    await delay(latency / 2)
    if (this.isDown) {
      await delay(latency / 2)
      throw this.fault()
    }
    const row = this.rows.find((other) => other.id === path.id)
    if (!row) {
      // A load of a tab resets the modules, so the error must come from the module of the newest load, or the saver does not know it.
      const current = await import('@/lib/problem-details')
      throw new current.ProblemDetailsError({ type: 'about:blank', title: 'Gone', status: 404 })
    }
    const reply = this.decide(row, body)
    await delay(latency / 2)
    if (this.losesNextReply) {
      this.losesNextReply = false
      throw this.fault()
    }
    return reply
  }

  private decide(row: Row, save: { text: string; baseRevision: number; savedAt: string }) {
    const answer = (outcome: string, draftRevision: number | null) => ({ outcome, draftRevision, latestRevision: row.latestRevision, savedAt: row.savedAt ?? save.savedAt, cleanupStatus: 'NotRun', version: row.latestRevision })
    const earlier = row.revisions.find((old) => old.claimedAt === save.savedAt && old.text === save.text)
    if (earlier) return earlier.tookAt === null ? answer('Lost', null) : answer('Kept', earlier.tookAt)
    if (save.text === row.text) return answer('Unchanged', row.draftRevision)
    const number = row.latestRevision + 1
    const wins = save.baseRevision === row.draftRevision
    row.revisions.push({ number, text: save.text, claimedAt: save.savedAt, tookAt: wins ? number : null })
    row.latestRevision = number
    if (!wins) return answer('Lost', null)
    row.text = save.text
    row.draftRevision = number
    row.savedAt = save.savedAt
    return answer('Won', number)
  }

  async getSession({ path }: { path: { id: string } }) {
    const latency = this.readsTakeMs ?? this.latencyMs()
    await delay(latency)
    const row = this.rows.find((other) => other.id === path.id)
    if (!row) throw new ProblemDetailsError({ type: 'about:blank', title: 'Gone', status: 404 })
    return this.dto(row)
  }

  appendChunk(row: Row, chunk: string) {
    const number = row.latestRevision + 1
    row.text = withChunk(row.text, chunk)
    row.savedAt = stampOfNow()
    row.revisions.push({ number, text: row.text, claimedAt: row.savedAt, tookAt: number })
    row.draftRevision = number
    row.latestRevision = number
    row.lastChunkRevision = number
    row.chunks.push(chunk)
  }

  allText() {
    return this.rows.flatMap((row) => [row.text, ...row.revisions.map(({ text }) => text)]).join(' ')
  }
}

export let world = new ModelServer()

export function storageWith(isFull: () => boolean) {
  const values = new Map<string, string>()
  // A full storage has room only for what a page removed since it became full, as a browser quota has.
  let room = 0
  const api = {
    getItem: (key: string) => values.get(key) ?? null,
    setItem: (key: string, value: string) => {
      if (!isFull()) room = 0
      else if (value.length > room) throw new DOMException('full', 'QuotaExceededError')
      else room -= value.length
      values.set(key, String(value))
    },
    removeItem: (key: string) => {
      if (isFull()) room += values.get(key)?.length ?? 0
      values.delete(key)
    },
    clear: () => values.clear(),
    key: (index: number) => [...values.keys()][index] ?? null,
    get length() {
      return values.size
    },
  }
  return new Proxy(api, {
    ownKeys: () => [...values.keys()],
    getOwnPropertyDescriptor: (_, key) => (typeof key === 'string' && values.has(key) ? { enumerable: true, configurable: true, value: values.get(key) } : undefined),
  })
}

/**
 * The tab whose code runs now. A timer, a request, a lock event, or a message runs as the tab that it belongs to, and
 * the code that it starts goes on as that tab. A fake timer runs only after each promise of the timer before it, so
 * the promises of one timer run as its tab.
 */
export let current: Tab | null = null

export function becomeCurrent(tab: Tab | null) {
  current = tab
}

export interface Waiting {
  timer: unknown
  work: () => void
}

/** The fake timers, before the stub that runs each timer as its tab. */
export const clock = { set: setTimeout, clear: clearTimeout }

export function runWaiting(tab: Tab, one: Waiting) {
  const at = tab.waiting.indexOf(one)
  if (at < 0 || tab.isFrozen || tab.isClosed) return
  tab.waiting.splice(at, 1)
  current = tab
  one.work()
}

/** Runs work as `tab`: never for a closed tab, and after the wake for a frozen tab. */
function asTab(tab: Tab | null, work: () => void, timer: unknown = null) {
  if (tab?.isClosed) return
  if (tab?.isFrozen) {
    tab.waiting.push({ timer, work })
    return
  }
  // A tab that woke runs what waited first, and each later answer after it, in the order that the answers came.
  if (tab && tab.waiting.length > 0) {
    const one = { timer, work }
    tab.waiting.push(one)
    clock.set(() => runWaiting(tab, one), 0)
    return
  }
  current = tab
  work()
}

function tabTimeout(work: (...args: unknown[]) => void, ms?: number, ...args: unknown[]) {
  const tab = current
  const timer: unknown = clock.set(() => asTab(tab, () => work(...args), timer), ms)
  return timer
}

function tabClearTimeout(timer: unknown) {
  clock.clear(timer as never)
  if (timer === null || timer === undefined) return
  for (const tab of everyTab) {
    const at = tab.waiting.findIndex((one) => one.timer === timer)
    if (at >= 0) tab.waiting.splice(at, 1)
  }
}

export const everyTab = new Set<Tab>()

/** The answer of a request goes to the tab that asked, when that tab runs. The server itself is no tab. */
export function viaTab<T>(tab: Tab | null, request: () => Promise<T>): Promise<T> {
  const before = current
  current = null
  const answer = request()
  current = before
  return new Promise<T>((resolve, reject) => {
    void (async () => {
      let value: T
      try {
        value = await answer
      } catch (error) {
        clock.set(() => asTab(tab, () => reject(error)), 0)
        return
      }
      clock.set(() => asTab(tab, () => resolve(value)), 0)
    })()
  })
}

/** The Web Locks of the browser: one holder of a name, a line of the tabs that wait, a steal, and the end of each lock of a tab that closed or crashed. */
class ModelLocks {
  private readonly held = new Map<string, LockAsk>()
  private line: LockAsk[] = []
  /** A query of the lock manager can fail, or get no answer. */
  queryFault: () => 'none' | 'rejects' | 'hangs' = () => 'none'

  managerFor(tab: Tab) {
    return {
      request: (name: string, options: LockOptions, callback: (lock: Lock | null) => Promise<void>) => this.request(tab, name, options, callback),
      // The manager answers each tab in order, so an answer comes after each end of a lock that the manager sent the tab before.
      query: () =>
        new Promise<LockManagerSnapshot>((resolve, reject) => {
          const fault = this.queryFault()
          if (fault === 'hangs') return
          clock.set(() => asTab(tab, () => (fault === 'rejects' ? reject(new DOMException('a fault', 'InvalidStateError')) : resolve({ held: [], pending: [] }))), 0)
        }),
    }
  }

  holderOf(name: string) {
    return this.held.get(name)?.tab ?? null
  }

  private request(tab: Tab, name: string, options: LockOptions, callback: (lock: Lock | null) => Promise<void>) {
    return new Promise<void>((resolve, reject) => {
      const ask: LockAsk = { tab, name, callback, resolve, reject }
      if (options.steal) {
        const holder = this.held.get(name)
        this.held.delete(name)
        if (holder) clock.set(() => asTab(holder.tab, () => holder.reject(new DOMException('stolen', 'AbortError'))), 0)
        this.grant(ask)
      } else if (options.ifAvailable) {
        if (!this.held.has(name) && !this.line.some((other) => other.name === name)) this.grant(ask)
        else this.answer(ask, null)
      } else {
        const signal = options.signal
        signal?.addEventListener('abort', () => {
          if (!this.line.includes(ask)) return
          this.line = this.line.filter((other) => other !== ask)
          clock.set(() => asTab(tab, () => reject(new DOMException('aborted', 'AbortError'))), 0)
        })
        if (signal?.aborted) return
        this.line.push(ask)
        this.next(name)
      }
    })
  }

  private grant(ask: LockAsk) {
    this.held.set(ask.name, ask)
    this.answer(ask, { name: ask.name, mode: 'exclusive' } as Lock, () => {
      if (this.held.get(ask.name) !== ask) return
      this.held.delete(ask.name)
      this.next(ask.name)
    })
  }

  private answer(ask: LockAsk, lock: Lock | null, release = () => undefined) {
    clock.set(() => asTab(ask.tab, () => {
      const holding = ask.callback(lock)
      void (async () => {
        try {
          await holding
        } catch (error) {
          release()
          ask.reject(error)
          return
        }
        release()
        ask.resolve()
      })()
    }), 0)
  }

  private next(name: string) {
    if (this.held.has(name)) return
    const ask = this.line.find((other) => other.name === name)
    if (!ask) return
    this.line = this.line.filter((other) => other !== ask)
    this.grant(ask)
  }

  /** A tab that closed or crashed holds no lock and waits for none. */
  closeTabOf(tab: Tab) {
    this.line = this.line.filter((ask) => ask.tab !== tab)
    for (const [name, ask] of [...this.held]) {
      if (ask.tab !== tab) continue
      this.held.delete(name)
      this.next(name)
    }
  }
}

interface LockAsk {
  tab: Tab
  name: string
  callback: (lock: Lock | null) => Promise<void>
  resolve: () => void
  reject: (error: unknown) => void
}

export let locks = new ModelLocks()

/** A channel belongs to the tab that runs when the channel opens, so that a closed tab hears nothing. A message waits while its tab is frozen. */
class ModelChannels {
  private open = new Set<ModelChannel>()
  /** The messages on their way, so a word that a hand-over carries is not a lost word. */
  readonly onTheWay = new Set<{ to: ModelChannel; data: unknown }>()

  add(channel: ModelChannel) {
    this.open.add(channel)
  }

  remove(channel: ModelChannel) {
    this.open.delete(channel)
  }

  /** The answer is the words of the messages that will not come to the tab now. */
  closeChannelsOf(tab: Tab) {
    const lost: unknown[] = []
    for (const message of [...this.onTheWay]) {
      if (message.to.tab !== tab) continue
      this.onTheWay.delete(message)
      lost.push(message.data)
    }
    for (const channel of [...this.open]) if (channel.tab === tab) this.open.delete(channel)
    return JSON.stringify(lost)
  }

  post(from: ModelChannel, data: unknown) {
    for (const channel of [...this.open]) {
      if (channel === from || channel.name !== from.name) continue
      const message = { to: channel, data }
      this.onTheWay.add(message)
      clock.set(() => asTab(channel.tab, () => {
        this.onTheWay.delete(message)
        if (this.open.has(channel)) channel.onmessage?.({ data } as MessageEvent)
      }), 1)
    }
  }
}

export let channels = new ModelChannels()

class ModelChannel {
  readonly name: string
  readonly tab: Tab | null
  onmessage: ((event: MessageEvent) => void) | null = null

  constructor(name: string) {
    this.name = name
    this.tab = current
    channels.add(this)
  }

  postMessage(data: unknown) {
    channels.post(this, data)
  }

  close() {
    channels.remove(this)
  }

  addEventListener(_: 'message', listener: (event: MessageEvent) => void) {
    this.onmessage = listener
  }

  removeEventListener() {
    this.onmessage = null
  }
}

// A line break in a document is the escape `\n`, so a token can follow the letter `n`. A person types `w`, a recording adds `c`, and another device types `d`.
export const tokensIn = (text: string): string[] => text.match(/(?<=^|[^\w]|\\n)[wcd]\d+x\b/g) ?? []

/** A chunk of a recording joins as `RawTranscript.Append` on the Server joins it: a new paragraph of a document, or after an empty line of plain text. */
function withChunk(text: string, chunk: string): string {
  const paragraph = { type: 'paragraph', content: [{ type: 'text', text: chunk }] }
  if (!text.trim()) return JSON.stringify({ type: 'doc', content: [paragraph] })
  const document = parseDocument(text)
  if (!document) return `${text}\n\n${chunk}`
  const blocks = document.content ?? []
  const isEmpty = blocks.length === 1 && blocks[0].type === 'paragraph' && (blocks[0].content ?? []).length === 0
  return JSON.stringify({ ...document, content: [...(isEmpty ? [] : blocks), paragraph] })
}

// A request of a tab reaches the server also while the tab is frozen. Only the answer waits until the tab wakes.
export const modelClients = {
  addSession: (request: never) => viaTab(current, () => world.addSession(request)),
  saveRawDraft: (request: { path: { id: string }; body: { text: string; baseRevision: number } }) => {
    const tab = current
    return viaTab(current, async () => {
      const reply = await world.saveRaw(request as never)
      world.noteSave?.(`tab ${tab?.name} saves "${tokensIn(request.body.text).join(' ')}" on base ${request.body.baseRevision} in ${request.path.id}: ${reply.outcome}`)
      return reply
    })
  },
  saveCleanedDraft: () => Promise.reject(new Error('The model has no cleaned channel.')),
  getSession: (request: never) => {
    const tab = current
    return viaTab(current, async () => {
      const read = await world.getSession(request)
      world.noteSave?.(`tab ${tab?.name} reads ${read.id}: rev ${read.rawDraftRevision}`)
      return read
    })
  },
  // Every key of the model holds the text of its base, so a read of a base by number is a fault.
  getRawRevision: () => Promise.reject(new Error('The model keeps the base in each key.')),
  getCleanedRevision: () => Promise.reject(new Error('The model has no cleaned channel.')),
}

export function freshModel() {
  world = new ModelServer()
  channels = new ModelChannels()
  locks = new ModelLocks()
}

export function setUpTheModel() {
  vi.useFakeTimers({ now: new Date('2026-11-07T00:00:00.000Z'), toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval', 'Date'] })
  clock.set = globalThis.setTimeout
  clock.clear = globalThis.clearTimeout
  current = null
  vi.stubGlobal('setTimeout', tabTimeout)
  vi.stubGlobal('clearTimeout', tabClearTimeout)
  vi.stubGlobal('queueMicrotask', (work: () => void) => {
    const tab = current
    void (async () => {
      await Promise.resolve()
      asTab(tab, work)
    })()
  })
  vi.stubGlobal('BroadcastChannel', ModelChannel)
  vi.stubGlobal('window', { addEventListener: () => undefined, removeEventListener: () => undefined })
  vi.stubGlobal('sessionStorage', storageWith(() => false))
  vi.stubGlobal('navigator', {})
  vi.stubGlobal('document', { documentElement: {}, addEventListener: () => undefined, removeEventListener: () => undefined, visibilityState: 'visible' })
}

export function tearDownTheModel() {
  vi.unstubAllGlobals()
  vi.useRealTimers()
  vi.restoreAllMocks()
}
