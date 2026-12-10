import { afterEach, beforeEach, expect, test, vi } from 'vitest'


import { allKeys, restartTabNames, Tab, typedSomewhere, type Notice, type Trace } from '@/test/draft-model-tab'
import { channels, delay, everyTab, freshModel, locks, modelClients, owner, passUntil, randomFrom, setUpTheModel, stampOfNow, storageWith, tearDownTheModel, tokensIn, world, type Random, type Row } from '@/test/draft-model-world'


vi.mock('@/api/generated/sessions/clients/add-session', () => ({ addSession: modelClients.addSession }))
vi.mock('@/api/generated/sessions/clients/save-raw-draft', () => ({ saveRawDraft: modelClients.saveRawDraft }))
vi.mock('@/api/generated/sessions/clients/save-cleaned-draft', () => ({ saveCleanedDraft: modelClients.saveCleanedDraft }))
vi.mock('@/api/generated/sessions/clients/get-session', () => ({ getSession: modelClients.getSession }))
vi.mock('@/api/generated/sessions/clients/get-raw-revision', () => ({ getRawRevision: modelClients.getRawRevision }))
vi.mock('@/api/generated/sessions/clients/get-cleaned-revision', () => ({ getCleanedRevision: modelClients.getCleanedRevision }))
vi.mock('@/components/notification', () => ({ Notification: { error: () => undefined, success: () => undefined, info: () => undefined } }))
vi.mock('../apis/timeline-cache', () => ({ patchTimelineRow: () => undefined, refreshTimelineHead: () => Promise.resolve() }))

beforeEach(setUpTheModel)

afterEach(tearDownTheModel)

const defaultSeed = 20261107
const runs = Number(process.env.MODEL_RUNS ?? 40)
const stepsInARun = 120
const hasFullStorage = process.env.MODEL_NO_FULL_STORAGE === undefined
const hasSignOut = process.env.MODEL_NO_SIGN_OUT === undefined
// A grant whose query fails, or gets no answer, sends on the words of its hand-over and keeps them in memory until a tab takes them.
// The check of each step can count those words as gone, so these faults run only on demand, with MODEL_QUERY_FAULTS.
const hasQueryFaults = process.env.MODEL_QUERY_FAULTS !== undefined

/**
 * The Draft invariant: at rest, each word that a person typed last into an entry is in the Draft of that entry, or a notice or a conflict on a page names it.
 * A word in a Revision only is not enough, because the person looks at the Draft. A notice of History excuses only words that the Draft took once and that left it later:
 * the words of a `Lost` save go into the Draft by a merge, with no click, once the other writer stops.
 */
function lastWordsThatLeftTheDraftWithNoNotice(tabs: Tab[], storage: Storage, trace: Trace) {
  const notices = tabs.flatMap((tab) => tab.notices())
  const namedInHistory = new Set(tokensIn(notices.map((notice) => (notice.kind === 'inHistory' ? notice.words : '')).join(' ')))
  const named = new Set(tokensIn(notices.map((notice) => (notice.kind !== 'inHistory' && 'words' in notice ? notice.words : '')).join(' ')))
  for (const tab of tabs) {
    const { conflict, status, isOnlyInMemory } = tab.page?.saver.getSnapshot() ?? { conflict: null, status: { kind: 'idle' }, isOnlyInMemory: false }
    const onScreen = tokensIn(tab.page?.editor ?? '')
    if (status.kind === 'refused' || isOnlyInMemory || conflict === 'discardedInAnotherTab') for (const token of onScreen) named.add(token)
    else if (conflict === 'wordsMovedToHistory') for (const token of onScreen) namedInHistory.add(token)
  }
  // A key that holds words only as a notice of History is no queue: no save goes from it.
  const waiting = (value: string | null) => {
    const entry = (() => {
      try {
        return JSON.parse(value ?? 'null') as unknown
      } catch {
        return null
      }
    })()
    if (entry === null || typeof entry !== 'object' || !('change' in entry)) return value ?? ''
    const { change, held } = entry as { change: { value: string } | null; held?: string | null }
    return `${change?.value ?? ''} ${held ?? ''}`
  }
  const keys = new Set(tokensIn(Object.keys(storage).map((key) => waiting(storage.getItem(key))).join(' ')))
  return [...trace.lastTyped.values()].filter(({ token, clientSessionId }) => {
    const row = world.rows.find((other) => other.clientSessionId === clientSessionId)
    const tookOnce = tokensIn((row?.revisions ?? []).filter(({ tookAt }) => tookAt !== null).map(({ text }) => text).join(' '))
    const isExcused = named.has(token) || (namedInHistory.has(token) && tookOnce.includes(token))
    return !tokensIn(row?.text ?? '').includes(token) && !isExcused && !keys.has(token) && !trace.discarded.has(token) && !trace.knownToBeGone.has(token)
  }).map(({ token, clientSessionId }) => `${token} in ${clientSessionId}`)
}

function wordsThatVanished(tabs: Tab[], storage: Storage, trace: Trace) {
  const keys = `${Object.keys(storage).map((key) => storage.getItem(key)).join(' ')} ${[...channels.onTheWay].map(({ data }) => JSON.stringify(data)).join(' ')}`
  const notices = tabs.flatMap((tab) => tab.notices()).map((notice) => ('words' in notice ? notice.words : '')).join(' ')
  const screens = tabs.map((tab) => tab.page?.editor ?? tab.page?.held ?? '').join(' ')
  const present = new Set(tokensIn(`${world.allText()} ${keys} ${notices} ${screens}`))
  return [...trace.typed].filter((token) => !present.has(token) && !trace.discarded.has(token))
}

const chunksPushedOut = () => world.rows.flatMap((row) => row.chunks.filter((chunk) => !row.text.includes(chunk)).map((chunk) => `${chunk} in ${row.id}`))

/** A roll of 0 to 99: 3 in 100 queries of the lock manager fail, and 3 in 100 get no answer. */
function queryFaultOf(roll: number): 'none' | 'rejects' | 'hangs' {
  if (roll < 3) return 'rejects'
  if (roll < 6) return 'hangs'
  return 'none'
}

class ModelRun {
  private readonly random: Random
  private readonly tabs: Tab[] = []
  private readonly trace: Trace = { steps: [], discarded: new Set(), typed: new Set(), lastTyped: new Map(), knownToBeGone: new Set(), deleted: new Map() }
  private storageIsFull = false
  private readonly storage = storageWith(() => this.storageIsFull)
  private readonly pointers = new Map<Tab, string>()
  private tokenCount = 0
  /** The tab that the person used last. A move to another tab takes the person a moment. */
  private lastTab: Tab | null = null

  constructor(seed: number) {
    this.random = randomFrom(seed)
    // The wait after losses has a random part. A second stream from the seed keeps each run the same each time.
    const jitter = randomFrom(seed ^ 0x9e3779b9)
    vi.spyOn(Math, 'random').mockImplementation(() => jitter.below(1_000_000) / 1_000_000)
    vi.stubGlobal('localStorage', this.storage)
    freshModel()
    world.latencyMs = () => 20 + this.random.below(1500)
    if (process.env.MODEL_DEBUG) world.noteSave = (step) => this.note(step)
    // A third stream from the seed, so that the faults of the lock manager do not change the steps of a seed.
    const faults = randomFrom(seed ^ 0x5bd1e995)
    if (hasQueryFaults) locks.queryFault = () => {
      const fault = queryFaultOf(faults.below(100))
      if (fault !== 'none') this.note(`the lock manager ${fault === 'rejects' ? 'fails' : 'never answers'} a query`)
      return fault
    }
    everyTab.clear()
    restartTabNames()
  }

  private readonly tabNames = new Map<Tab, number>()

  private nameTab(tab: Tab) {
    const name = this.tabNames.size
    this.tabNames.set(tab, name)
    return name
  }

  private note(step: string) {
    this.trace.steps.push(step)
  }

  private pick<T>(items: T[]): T | undefined {
    return items[this.random.below(items.length)]
  }

  private newEntryId() {
    return `client-${this.random.below(1e9)}`
  }

  private async openTab(pointer?: string) {
    const clientSessionId = pointer ?? this.newEntryId()
    const tab = new Tab()
    await tab.load()
    this.tabs.push(tab)
    const row = world.rows.find((other) => other.clientSessionId === clientSessionId)
    tab.openDraft(clientSessionId, row?.id ?? null, row?.draftRevision ?? 0, pointer === undefined)
    this.pointers.set(tab, clientSessionId)
    this.note(`open tab ${tab.name} on ${clientSessionId}`)
    return tab
  }

  private removeTab(tab: Tab) {
    this.tabs.splice(this.tabs.indexOf(tab), 1)
  }

  private async step() {
    const roll = this.random.below(100)
    const tab = this.pick(this.tabs)
    if (!tab) {
      await this.openTab()
      return
    }
    const index = tab.name
    const isAPersonOn = roll < 40 || (roll >= 62 && roll < 84) || roll >= 87
    if (isAPersonOn && tab !== this.lastTab) {
      await vi.advanceTimersByTimeAsync(100)
      this.note(`the person goes to tab ${index}`)
    }
    if (isAPersonOn) this.lastTab = tab
    if (tab.isFrozen && isAPersonOn && !(roll >= 68 && roll < 81)) {
      this.note(`tab ${index} is frozen, so the person waits`)
      return
    }
    if (roll < 40) {
      const deleted = this.random.chance(0.1) ? tab.deleteAWord(this.random) : null
      if (deleted !== null && tab.page) {
        this.trace.discarded.add(deleted)
        // A copy that another tab, a notice, or a key still holds has no base, so its merge keeps each word that it holds, as the merge of the iOS client does.
        const others = this.tabs.filter((other) => other !== tab)
        const copies = `${allKeys(this.storage)} ${others.map((other) => other.page?.editor ?? other.page?.held ?? '').join(' ')} ${this.tabs.flatMap((other) => other.notices()).map((notice) => ('words' in notice ? notice.words : '')).join(' ')}`
        if (!tokensIn(copies).includes(deleted)) this.trace.deleted.set(deleted, { clientSessionId: tab.page.clientSessionId, place: tokensIn(world.rows.find((row) => row.clientSessionId === tab.page?.clientSessionId)?.text ?? '').includes(deleted) ? 'inDraft' : 'notYet' })
        this.note(`tab ${index} deletes ${deleted}`)
        return
      }
      if (!tab.page) tab.openDraft(this.newEntryId(), null, 0, true)
      if (tab.page?.place !== 'here') {
        if (this.random.chance(0.5) && tab.editHere()) this.note(`tab ${index} presses Edit here`)
        else this.note(`tab ${index} shows the words of another tab, so the person does not type there`)
        return
      }
      const token = `w${(this.tokenCount += 1)}x`
      this.trace.typed.add(token)
      tab.type(token, this.random)
      const entry = tab.page?.clientSessionId as string
      this.trace.lastTyped.set(`${this.tabNames.get(tab) ?? this.nameTab(tab)} ${entry}`, { token, clientSessionId: entry })
      this.note(`tab ${index} types ${token}`)
    } else if (roll < 44) {
      const row = this.pick(world.rows)
      if (row) void this.anotherDeviceTypesInto(row)
    } else if (roll < 62) {
      if (this.random.chance(0.12)) {
        await this.freezeOrWake(tab)
        return
      }
      const ms = this.random.below(2500)
      await vi.advanceTimersByTimeAsync(ms)
      this.note(`${ms} ms pass`)
    } else if (roll < 68) {
      if (this.tabs.length < 3) {
        const same = this.random.chance(0.5) ? tab.page?.clientSessionId : undefined
        await this.openTab(same)
      }
    } else if (roll < 73) {
      if (tab.isFrozen) {
        // The browser ends a frozen page with no `pagehide`, as at a crash.
        this.crash(tab)
        this.note(`tab ${index} is frozen, and the person closes it`)
      } else if (tab.look(() => tab.savers.isAnyWordOnlyInMemory())) {
        this.note(`tab ${index} would close, and the browser warns, so the person stays`)
      } else {
        tab.close()
        this.removeTab(tab)
        this.note(`tab ${index} closes`)
      }
    } else if (roll < 76) {
      this.crash(tab)
      this.note(`tab ${index} crashes`)
    } else if (roll < 81) {
      const pointer = tab.page?.clientSessionId
      if (tab.isFrozen) {
        this.crash(tab)
        this.note(`tab ${index} is frozen, and the person reloads it`)
        await this.openTab(pointer)
      } else if (tab.look(() => tab.savers.isAnyWordOnlyInMemory())) {
        this.note(`tab ${index} would reload, and the browser warns, so the person stays`)
      } else {
        tab.close()
        this.removeTab(tab)
        this.note(`tab ${index} reloads`)
        await this.openTab(pointer)
      }
    } else if (roll < 85) {
      world.isDown = !world.isDown
      this.note(world.isDown ? 'the server goes down' : 'the server comes back')
    } else if (roll < 87) {
      this.storageIsFull = hasFullStorage && !this.storageIsFull
      this.note(this.storageIsFull ? 'storage is full' : 'storage has room')
    } else if (roll < 90) {
      await this.discardANotice()
    } else if (roll < 92) {
      tab.done()
      this.note(`tab ${index} presses Done`)
    } else if (roll < 94) {
      void tab.answerConflict(this.random, this.trace)
      this.note(`tab ${index} answers a conflict`)
    } else if (roll < 95) {
      void tab.refetch()
      this.note(`tab ${index} reads the entry`)
    } else if (roll < 96) {
      tab.resume()
      this.note(`the person sees tab ${index} again`)
    } else if (roll < 98) {
      const row = this.pick(world.rows)
      if (row) {
        const chunk = `c${(this.tokenCount += 1)}x`
        world.appendChunk(row, chunk)
        this.note(`a chunk ${chunk} joins ${row.id}`)
      }
    } else if (hasSignOut) {
      await this.signOut(tab)
    }
  }

  /** A crash loses what only a page holds, and the person saw the notice about those words before the crash. A hand-over on its way to the tab is in its memory too. */
  private crash(tab: Tab) {
    for (const token of tokensIn(tab.look(() => tab.savers.wordsOfThisTabOnlyInMemory()).join(' '))) this.trace.discarded.add(token)
    for (const notice of tab.notices()) if (notice.kind === 'inHistory') for (const token of tokensIn(notice.words)) this.trace.knownToBeGone.add(token)
    if (tab.page?.saver.hasConflict()) for (const token of tokensIn(tab.page.editor ?? '')) this.trace.knownToBeGone.add(token)
    const onTheWay = [...channels.onTheWay].filter(({ to }) => to.tab === tab).map(({ data }) => JSON.stringify(data)).join(' ')
    for (const token of tokensIn(onTheWay)) this.trace.discarded.add(token)
    tab.kill(this.storage)
    this.removeTab(tab)
  }

  /** The browser freezes a tab, or a frozen tab wakes. At the wake, the tab runs what waited before the person can use it. */
  private async freezeOrWake(tab: Tab) {
    const index = tab.name
    if (tab.isFrozen) {
      tab.wake()
      await vi.advanceTimersByTimeAsync(0)
      // A tab that learns at the wake that it lost the entry asks for it again, and the lock manager answers the request and the query of the grant in later tasks, before the person can look.
      await vi.advanceTimersByTimeAsync(10)
      this.note(`tab ${index} wakes`)
      return
    }
    tab.freeze()
    this.note(`tab ${index} freezes`)
  }

  /** A second writer through the Draft route, as the iOS client: it reads, types one word somewhere, and saves from the number of the read. After a loss it reads and tries once more. A word of a save that won must stay in the Draft. */
  private async anotherDeviceTypesInto(row: Row) {
    const token = `d${(this.tokenCount += 1)}x`
    this.note(`another device types ${token} into ${row.id}`)
    for (let attempt = 0; attempt < 2; attempt += 1) {
      const read = await world.getSession({ path: { id: row.id } }).catch(() => null)
      if (!read) return
      const body = { text: typedSomewhere(read.rawText, token, this.random), baseRevision: read.rawDraftRevision, savedAt: stampOfNow() }
      const reply = await world.saveRaw({ path: { id: row.id }, body }).catch(() => null)
      if (reply?.outcome === 'Won') {
        row.chunks.push(token)
        this.note(`the save of ${token} by another device wins`)
        return
      }
    }
  }

  private async discardANotice() {
    for (const notice of this.tabs.flatMap((other) => other.notices())) {
      if (notice.kind !== 'inHistory' || !this.random.chance(0.5)) continue
      for (const token of tokensIn(notice.words)) this.trace.knownToBeGone.add(token)
      notice.saver.dismissConflict()
    }
    const canDiscard = (notice: Notice) => 'words' in notice && notice.kind !== 'inHistory' && (notice.kind !== 'onlyInMemory' || notice.canDiscard)
    const tab = this.pick(this.tabs.filter((other) => !other.isFrozen && other.notices().some(canDiscard)))
    if (!tab) return
    const notice = this.pick(tab.notices().filter(canDiscard))
    if (!notice || !('words' in notice)) return
    for (const token of tokensIn(notice.words)) this.trace.discarded.add(token)
    tab.run(() => notice.saver.discard())
    this.note(`tab ${tab.name} discards a notice with: ${notice.words}`)
  }

  private async signOut(tab: Tab) {
    const index = tab.name
    // As on the page, the dialog lists the words once each tab reported and the savers of this tab settled, or at 5 s. The person answers at once.
    const list = () => {
      const settling = tab.run(() => Promise.all([tab.keys.askOtherTabsToSettle(5000), Promise.race([tab.savers.settleDraftSavers(), delay(5000)])]))
      return passUntil((async () => {
        const [otherTabs] = await settling
        return tab.run(() => tab.savers.unsentWordsOnThisDevice(owner, otherTabs))
      })())
    }
    let shown = await list()
    const discards = this.random.chance(0.3)
    for (;;) {
      if (!discards && shown.some(({ isOnlyInMemory }) => isOnlyInMemory)) {
        this.note(`tab ${index} would sign out, and the dialog names words in memory, so the person stays`)
        return
      }
      if (shown.length === 0) break
      // As on the page, the answer lists again, and the person answers the new list when the words changed.
      const now = await list()
      if (tab.look(() => tab.savers.losesOnlyNamedWords(shown, now))) break
      this.note(`tab ${index} lists again at the answer, and words of the list are only in memory now, so the dialog asks again`)
      shown = now
    }
    if (discards) {
      for (const token of tokensIn(shown.map(({ words }) => words).join(' '))) this.trace.discarded.add(token)
      tab.run(() => {
        for (const { discard } of shown) discard()
      })
    }
    this.note(`tab ${index} signs out and ${discards ? `discards: ${shown.map(({ words }) => words).join(' | ')}` : 'keeps'}`)
    // A notice about History ends at a sign-out. The person saw it, and the Server holds the words.
    for (const other of this.tabs) {
      for (const notice of other.notices()) if (notice.kind === 'inHistory') for (const token of tokensIn(notice.words)) this.trace.knownToBeGone.add(token)
      if (other.page?.saver.hasConflict()) for (const token of tokensIn(other.page.editor ?? '')) this.trace.knownToBeGone.add(token)
    }
    tab.run(() => tab.savers.removeNoticesOfWordsInHistory(owner))
    // The other tabs hear of the sign-out when the Server answers the logout.
    await vi.advanceTimersByTimeAsync(world.latencyMs())
    for (const other of [...this.tabs]) {
      if (other.isFrozen) {
        this.crash(other)
        continue
      }
      // As on the page, each tab with words only in its memory shows them alone, also the tab that signs out, and the person copies them before the tab goes.
      const shownAtTheLeave = other.look(() => other.savers.wordsOfThisTabOnlyInMemory())
      if (shownAtTheLeave.length > 0) {
        this.note(`tab ${other.name} shows its words in memory before it goes: ${shownAtTheLeave.join(' | ')}`)
        for (const token of tokensIn(shownAtTheLeave.join(' '))) this.trace.discarded.add(token)
      }
      other.close()
      this.removeTab(other)
    }
  }

  async play() {
    for (let step = 0; step < stepsInARun; step += 1) {
      await this.step()
      this.check()
    }
    world.isDown = false
    this.storageIsFull = false
    for (const tab of this.tabs) if (tab.isFrozen) tab.wake()
    this.note('the server and storage work again, each tab wakes, and a person opens a page')
    await this.openTab()
    await vi.advanceTimersByTimeAsync(120_000)
    this.check()
    const gone = lastWordsThatLeftTheDraftWithNoNotice(this.tabs, this.storage, this.trace)
    if (gone.length > 0) throw new Error(`Last words that left the Draft with no notice: ${gone.join(', ')}.\nLast steps:\n  ${this.trace.steps.slice(-Number(process.env.MODEL_TRAIL ?? 40)).join('\n  ')}`)
    for (const tab of [...this.tabs]) tab.run(() => tab.mod.stopDraftSavers())
  }

  private check() {
    const vanished = wordsThatVanished(this.tabs, this.storage, this.trace)
    // One tab edits an entry. A frozen tab does not know yet that it lost the entry, and the person cannot type there.
    const editing = this.tabs.filter((tab) => !tab.isFrozen && tab.page?.place === 'here').map((tab) => tab.page?.clientSessionId)
    const twoEditors = editing.filter((id, at) => editing.indexOf(id) !== at)
    const pushedOut = chunksPushedOut()
    const twice = world.rows.flatMap((row) => tokensIn(row.text).filter((token, at, all) => all.indexOf(token) !== at).map((token) => `${token} in ${row.id}`))
    // A deleted word that left the Draft must not come back. A crash can lose a deletion that only the page held, so a word that never left can stay.
    const back: string[] = []
    for (const [token, deletion] of this.trace.deleted) {
      const isInDraft = tokensIn(world.rows.find((row) => row.clientSessionId === deletion.clientSessionId)?.text ?? '').includes(token)
      if (isInDraft && deletion.place === 'left') back.push(token)
      else if (isInDraft) deletion.place = 'inDraft'
      else if (deletion.place === 'inDraft') deletion.place = 'left'
    }
    if (vanished.length === 0 && pushedOut.length === 0 && twice.length === 0 && back.length === 0 && twoEditors.length === 0) return
    const trail = this.trace.steps.slice(-Number(process.env.MODEL_TRAIL ?? 40)).join('\n  ')
    throw new Error(`${vanished.length > 0 ? `Words that vanished: ${vanished.join(', ')}.` : ''} ${pushedOut.length > 0 ? `Words of a recording or another device pushed out of the Draft: ${pushedOut.join(', ')}.` : ''} ${twice.length > 0 ? `Words twice in the Draft: ${twice.join(', ')}.` : ''} ${back.length > 0 ? `Deleted words back in the Draft: ${back.join(', ')}.` : ''} ${twoEditors.length > 0 ? `Two tabs edit: ${twoEditors.join(', ')}.` : ''}\nLast steps:\n  ${trail}`)
  }
}

test('each word that a person typed and did not discard is on the server, in a key, in a notice, or on a screen', async () => {
  const seed = Number(process.env.MODEL_SEED ?? defaultSeed)
  // Vitest hides the console of a test that passes.
  process.stdout.write(`draft saver model: seed ${seed}, ${runs} runs of ${stepsInARun} steps. Set MODEL_SEED to run another seed.\n`)
  const failures: string[] = []
  for (let run = 0; run < runs; run += 1) {
    await new ModelRun(seed + run).play().catch((error: unknown) => failures.push(`Run ${run}, seed ${seed + run}: ${error instanceof Error ? error.message : String(error)}`))
    vi.clearAllTimers()
    if (failures.length >= Number(process.env.MODEL_MAX_FAILURES ?? 3)) break
  }
  expect(failures.join('\n\n')).toBe('')
}, 170_000)
