import { afterEach, beforeEach, expect, test, vi } from 'vitest'

import { ProblemDetailsError } from '@/lib/problem-details'
import { fieldsOf, rulesOfLocation, saverOn, server, stale, type Fields, type Row } from '@/test/row-saver'

import { RowSaver, type RowSaverState } from './row-saver'

beforeEach(() => {
  vi.useFakeTimers()
})

afterEach(() => {
  vi.useRealTimers()
})

type Click = 'on' | 'off' | 'other'

const clicksOf: Record<Click, Partial<Fields>> = { on: { capture: true }, off: { capture: false }, other: { zone: 'Asia/Tokyo' } }

/** Each order of the clicks of two tabs, with the order inside each tab kept. */
function ordersOf(one: Click[], other: Click[]): [Click, 'A' | 'B'][][] {
  if (one.length === 0) return [other.map((click) => [click, 'B'])]
  if (other.length === 0) return [one.map((click) => [click, 'A'])]
  return [
    ...ordersOf(one.slice(1), other).map((rest): [Click, 'A' | 'B'][] => [[one[0] as Click, 'A'], ...rest]),
    ...ordersOf(one, other.slice(1)).map((rest): [Click, 'A' | 'B'][] => [[other[0] as Click, 'B'], ...rest]),
  ]
}

async function twoTabsOffline(start: Partial<Row>, order: [Click, 'A' | 'B'][]) {
  const api = server(start)
  api.goesDown()
  const copyA = { current: api.row.current }
  const copyB = { current: api.row.current }
  let keyOfA: RowSaverState<Fields> | null = null
  const a = saverOn(api, copyA, { onState: (state) => { keyOfA = state }, rules: rulesOfLocation }).saver
  const b = saverOn(api, copyB, { rules: rulesOfLocation }).saver
  for (const [click, tab] of order) {
    ;(tab === 'A' ? a : b).edit(clicksOf[click])
    await vi.advanceTimersByTimeAsync(10)
  }
  a.dispose()
  const taken = keyOfA as RowSaverState<Fields> | null
  if (taken) b.adopt(taken)
  api.comesBack()
  const putsBeforeTheReturn = api.puts.length
  await vi.advanceTimersByTimeAsync(40_000)
  return { api, saver: b, putsAfterTheReturn: api.puts.slice(putsBeforeTheReturn) }
}

const firstOrders = ordersOf(['on', 'other'], ['on', 'off'])

test.each(firstOrders.map((order) => [order.map(([click, tab]) => `${tab} ${click}`).join(', '), order] as const))('row off, offline: %s. No turn on goes over the wire', async (_, order) => {
  const { api, saver, putsAfterTheReturn } = await twoTabsOffline({ capture: false }, order)

  expect(api.row.current.capture).toBe(false)
  expect(putsAfterTheReturn.filter(({ values }) => values.capture)).toEqual([])
  saver.dispose()
})

const secondOrders = ordersOf(['off', 'on', 'other'], ['off'])

test.each(secondOrders.map((order) => [order.map(([click, tab]) => `${tab} ${click}`).join(', '), order] as const))('row on, offline: %s. The later off holds', async (_, order) => {
  const { api, saver } = await twoTabsOffline({ capture: true }, order)
  expect(api.row.current.capture).toBe(false)
  saver.dispose()
})

test.each([401, 408, 429])('a click on that gets a %i is not sent again: the page asks', async (status) => {
  const api = server({ capture: false })
  const copy = { current: api.row.current }
  let puts = 0
  const { saver } = saverOn({ ...api, put: (values, version) => {
    puts += 1
    return puts === 1 ? Promise.reject(new ProblemDetailsError({ type: 'about:blank', title: 'No', status })) : api.put(values, version)
  } }, copy, { rules: rulesOfLocation })

  saver.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(40_000)

  expect(puts).toBe(1)
  expect(saver.asks()).toMatchObject([{ field: 'capture', yours: true, didNotReachTheServer: true }])
  expect(api.row.current.capture).toBe(false)
  saver.dispose()
})

test('a click on that waits behind a save that fails is not sent: the page asks', async () => {
  const api = server({ capture: false })
  const copy = { current: api.row.current }
  let fail: (error: Error) => void = () => undefined
  let puts = 0
  const { saver } = saverOn({ ...api, put: (values, version) => {
    puts += 1
    return puts === 1 ? new Promise((_, reject) => { fail = reject }) : api.put(values, version)
  } }, copy, { rules: rulesOfLocation })

  saver.edit({ zone: 'Asia/Tokyo' })
  await vi.advanceTimersByTimeAsync(10)
  saver.edit({ capture: true })
  fail(new Error('Network Error'))
  await vi.advanceTimersByTimeAsync(40_000)

  expect(api.row.current.capture).toBe(false)
  expect(saver.asks()).toMatchObject([{ field: 'capture', yours: true }])
  saver.dispose()
})

test('a click on with the Server up goes at once', async () => {
  const api = server({ capture: false })
  const { saver } = saverOn(api, { current: api.row.current }, { rules: rulesOfLocation })

  saver.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(10)

  expect(api.row.current.capture).toBe(true)
  expect(saver.asks()).toEqual([])
  saver.dispose()
})

test('a click on that gets no reply does not go again, and the page asks with the row in the question', async () => {
  const api = server({ capture: false })
  api.goesDown()
  const { saver } = saverOn(api, { current: api.row.current }, { rules: rulesOfLocation })

  saver.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(10)
  expect(saver.asks()).toEqual([expect.objectContaining({ field: 'capture', yours: true, now: false, didNotReachTheServer: true })])
  expect(saver.pendingFields()).toEqual({})

  api.comesBack()
  await vi.advanceTimersByTimeAsync(40_000)
  expect(api.puts).toHaveLength(1)
  expect(api.row.current.capture).toBe(false)
  expect(saver.asks()).toHaveLength(1)

  const [ask] = saver.asks()
  if (ask) saver.answerAsk(ask, true)
  await vi.advanceTimersByTimeAsync(10)
  expect(api.row.current.capture).toBe(true)
  expect(saver.asks()).toEqual([])
  saver.dispose()
})

test('a click on whose reply was lost ends the ask, because the row holds the choice', async () => {
  const api = server({ capture: false })
  const copy = { current: api.row.current }
  let isReplyLost = true
  const { saver } = saverOn({ ...api, put: (values, version) => {
    const answer = api.put(values, version)
    if (!isReplyLost) return answer
    isReplyLost = false
    return (async () => {
      await answer
      throw new Error('Network Error')
    })()
  } }, copy, { rules: rulesOfLocation })

  saver.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(40_000)

  expect(api.row.current.capture).toBe(true)
  expect(saver.asks()).toEqual([])
  saver.dispose()
})

test('a change of another setting after a failed turn on goes without the turn on', async () => {
  const api = server({ capture: false })
  api.goesDown()
  const { saver } = saverOn(api, { current: api.row.current }, { rules: rulesOfLocation })
  saver.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(10)
  saver.edit({ zone: 'Asia/Tokyo' })
  await vi.advanceTimersByTimeAsync(10)

  api.comesBack()
  await vi.advanceTimersByTimeAsync(40_000)

  expect(api.row.current).toMatchObject({ capture: false, zone: 'Asia/Tokyo' })
  expect(saver.asks()).toHaveLength(1)
  saver.dispose()
})

test('no key holds a turn on, and a key from an older version with a turn on does not send it', async () => {
  const states: (RowSaverState<Fields> | null)[] = []
  const api = server({ capture: false })
  api.goesDown()
  const { saver } = saverOn(api, { current: api.row.current }, { onState: (state) => states.push(state), rules: rulesOfLocation })
  saver.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(10)
  saver.edit({ zone: 'Asia/Tokyo' })
  await vi.advanceTimersByTimeAsync(10)
  expect(JSON.stringify(states)).not.toContain('"capture":true')
  saver.dispose()

  const next = server({ capture: false })
  const { saver: taker } = saverOn(next, { current: next.row.current }, { rules: rulesOfLocation })
  taker.adopt({ change: { value: { capture: true, zone: 'Asia/Tokyo' }, savedAt: '2026-11-06T00:00:00.000Z' }, attempt: { base: { values: fieldsOf(next.row.current), version: 1, epoch: null }, hadNoReply: true }, asks: [{ field: 'capture', yours: true, now: false }] })
  await vi.advanceTimersByTimeAsync(40_000)

  expect(next.row.current).toMatchObject({ capture: false, zone: 'Asia/Tokyo' })
  expect(taker.asks()).toEqual([])
  taker.dispose()
})

test('a click on after the row moved in a way that the page did not show asks and sends nothing', async () => {
  const api = server({ capture: false, version: 5 })
  const copy = { current: api.row.current }
  const { saver } = saverOn(api, copy, { rules: rulesOfLocation })
  let release: () => void = () => undefined
  const held = new Promise<void>((resolve) => { release = resolve })
  const realPut = api.put
  const { saver: slow } = saverOn({ ...api, put: async (values, version) => { await held; return realPut(values, version) } }, copy, { rules: rulesOfLocation })
  slow.edit({ zone: 'Asia/Tokyo' })
  await vi.advanceTimersByTimeAsync(10)
  slow.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(10)

  api.otherClientSets({ capture: true })
  api.otherClientSets({ capture: false })
  release()
  await vi.advanceTimersByTimeAsync(40_000)

  expect(api.row.current.capture).toBe(false)
  expect(slow.asks()).toEqual([expect.objectContaining({ field: 'capture', yours: true, now: false })])
  saver.dispose()
  slow.dispose()
})

test('your own save does not make your next click on ask', async () => {
  const api = server({ capture: false })
  const copy = { current: api.row.current }
  const { saver } = saverOn(api, copy, { rules: rulesOfLocation })
  saver.edit({ zone: 'Asia/Tokyo' })
  saver.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(10)

  expect(api.row.current).toMatchObject({ capture: true, zone: 'Asia/Tokyo' })
  expect(saver.asks()).toEqual([])
  saver.dispose()
})

test('an answer to a failed turn on leaves no old base, so the next change of another setting raises no false question', async () => {
  const api = server({ capture: false })
  api.goesDown()
  const { saver } = saverOn(api, { current: api.row.current }, { rules: rulesOfLocation })
  saver.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(10)
  api.comesBack()
  await vi.advanceTimersByTimeAsync(40_000)
  const [ask] = saver.asks()
  if (ask) saver.answerAsk(ask, false)
  await vi.advanceTimersByTimeAsync(10)
  api.otherClientSets({ topics: ['a'] })

  saver.edit({ zone: 'Asia/Tokyo' })
  await vi.advanceTimersByTimeAsync(40_000)

  expect(saver.asks()).toEqual([])
  expect(api.row.current).toMatchObject({ capture: false, zone: 'Asia/Tokyo', topics: ['a'] })
  saver.dispose()
})

test('a key from a tab of before a restore goes with its own base, so its turn on asks first and is not applied', async () => {
  let row: Row & { epoch: string } = { capture: false, zone: 'UTC', topics: [], version: 1, epoch: 'after-restore' }
  const epochsOfTurnOns: (string | null)[] = []
  let isDown = true
  const saver = new RowSaver<Fields, typeof row>({
    copyOf: () => row,
    read: () => Promise.resolve(row),
    fieldsOf,
    versionOf: ({ version }) => version,
    epochOf: ({ epoch }) => epoch,
    put: (values, version, _signal, epoch) => {
      if (values.capture) epochsOfTurnOns.push(epoch)
      if (isDown) return Promise.reject(new Error('Network Error'))
      if (epoch === 'before-restore' || version !== row.version) return Promise.reject(stale())
      row = { ...values, version: version + 1, epoch: row.epoch }
      return Promise.resolve(row)
    },
    onReply: () => undefined,
    rules: { asksFirst: (field, value) => field === 'capture' && value === true },
  })
  saver.edit({ zone: 'Asia/Tokyo' })
  await vi.advanceTimersByTimeAsync(10)

  saver.adopt({
    change: { value: { capture: true }, savedAt: '2026-11-06T00:00:00.000Z' },
    attempt: { base: { values: { capture: false, zone: 'UTC', topics: [] }, version: 2, epoch: 'before-restore' }, hadNoReply: true },
    asks: [],
  })
  isDown = false
  await vi.advanceTimersByTimeAsync(40_000)

  expect(row.capture).toBe(false)
  expect(new Set(epochsOfTurnOns)).toEqual(new Set(['before-restore']))
  expect(saver.asks()).toContainEqual(expect.objectContaining({ field: 'capture', yours: true }))
  saver.dispose()
})
