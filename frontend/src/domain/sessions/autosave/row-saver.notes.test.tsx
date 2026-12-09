import { afterEach, beforeEach, expect, test, vi } from 'vitest'

import { ProblemDetailsError } from '@/lib/problem-details'
import { saverOn, server, stale } from '@/test/row-saver'


beforeEach(() => {
  vi.useFakeTimers()
})

afterEach(() => {
  vi.useRealTimers()
})

test('the note of a change with no ask comes after the Server took the change', async () => {
  const api = server({ capture: true })
  const { saver, told } = saverOn(api, { current: api.row.current })
  api.otherClientSets({ zone: 'Africa/Cairo' })
  const { put } = api
  let puts = 0
  let answer = () => undefined as void
  api.put = (values, version) => {
    puts += 1
    if (puts === 1) return put(values, version)
    return new Promise((resolve) => {
      answer = () => resolve(put(values, version))
    })
  }

  saver.edit({ capture: false })
  await vi.advanceTimersByTimeAsync(0)
  expect(puts).toBe(2)
  expect(told).not.toHaveBeenCalled()

  answer()
  await vi.advanceTimersByTimeAsync(0)
  expect(told).toHaveBeenCalledWith(['capture'])
  saver.dispose()
})

test('the note of a change with no ask also comes after a retry', async () => {
  const api = server({ capture: true })
  const { saver, told } = saverOn(api, { current: api.row.current })
  api.otherClientSets({ zone: 'Africa/Cairo' })
  const { put } = api
  let puts = 0
  api.put = (values, version) => {
    puts += 1
    return puts === 2 ? Promise.reject(new Error('Network Error')) : put(values, version)
  }

  saver.edit({ capture: false })
  await vi.advanceTimersByTimeAsync(60_000)

  expect(api.row.current.capture).toBe(false)
  expect(told).toHaveBeenCalledWith(['capture'])
  saver.dispose()
})

test('the note of a change with no ask comes once when the reply was lost, and never with a later change', async () => {
  const api = server({ capture: true })
  const { saver, told } = saverOn(api, { current: api.row.current })
  api.otherClientSets({ zone: 'Africa/Cairo' })
  const { put } = api
  let puts = 0
  api.put = async (values, version) => {
    puts += 1
    const reply = await put(values, version)
    if (puts === 2) throw new Error('Network Error')
    return reply
  }

  saver.edit({ capture: false })
  await vi.advanceTimersByTimeAsync(60_000)
  expect(told).toHaveBeenCalledTimes(1)

  saver.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(60_000)
  expect(api.row.current.capture).toBe(true)
  expect(told).toHaveBeenCalledTimes(1)
  saver.dispose()
})

test('a person who takes the change back during the read of a stale round gets no note about it', async () => {
  const api = server({ capture: true })
  const { saver, told } = saverOn(api, { current: api.row.current })
  api.otherClientSets({ zone: 'Africa/Cairo' })
  const { read } = api
  let answerRead = () => undefined as void
  api.read = () =>
    new Promise((resolve) => {
      answerRead = () => resolve(read())
    })

  saver.edit({ capture: false })
  await vi.advanceTimersByTimeAsync(0)
  saver.edit({ capture: true })
  answerRead()
  await vi.advanceTimersByTimeAsync(60_000)

  expect(api.row.current.capture).toBe(true)
  expect(told).not.toHaveBeenCalled()
  saver.dispose()
})

test('an answer that can change keeps the note of a change with no ask', async () => {
  const api = server({ capture: true })
  const { saver, told } = saverOn(api, { current: api.row.current })
  api.otherClientSets({ zone: 'Africa/Cairo' })
  const { put } = api
  let puts = 0
  api.put = (values, version) => {
    puts += 1
    return puts === 2 ? Promise.reject(new ProblemDetailsError({ type: 'about:blank', status: 429, title: 'Too many requests' })) : put(values, version)
  }

  saver.edit({ capture: false })
  await vi.advanceTimersByTimeAsync(60_000)

  expect(api.row.current.capture).toBe(false)
  expect(told).toHaveBeenCalledWith(['capture'])
  saver.dispose()
})

test('a refused read ends the note of a change with no ask', async () => {
  const api = server({ capture: true })
  const { saver, told } = saverOn(api, { current: api.row.current })
  api.otherClientSets({ zone: 'Africa/Cairo' })
  const { put, read } = api
  let puts = 0
  let reads = 0
  api.put = (values, version) => {
    puts += 1
    if (puts === 2) {
      api.otherClientSets({ zone: 'Asia/Tokyo' })
      return Promise.reject(stale())
    }
    return put(values, version)
  }
  api.read = () => {
    reads += 1
    return reads === 2 ? Promise.reject(new ProblemDetailsError({ type: 'about:blank', status: 403, title: 'Refused' })) : read()
  }

  saver.edit({ capture: false })
  await vi.advanceTimersByTimeAsync(0)
  saver.edit({ topics: ['mine'] })
  await vi.advanceTimersByTimeAsync(60_000)

  expect(api.row.current.topics).toEqual(['mine'])
  expect(api.row.current.capture).toBe(true)
  expect(told).not.toHaveBeenCalled()
  saver.dispose()
})

test('a person who takes the change back during a retry gets no note about it', async () => {
  const api = server({ capture: true })
  const { saver, told } = saverOn(api, { current: api.row.current })
  api.otherClientSets({ zone: 'Africa/Cairo' })
  const { put } = api
  let puts = 0
  api.put = (values, version) => {
    puts += 1
    return puts === 2 ? Promise.reject(new Error('Network Error')) : put(values, version)
  }

  saver.edit({ capture: false })
  await vi.advanceTimersByTimeAsync(0)
  expect(puts).toBe(2)
  saver.edit({ capture: true })
  await vi.advanceTimersByTimeAsync(60_000)

  expect(api.row.current.capture).toBe(true)
  expect(told).not.toHaveBeenCalled()
  saver.dispose()
})

test('a refused change gets no note, also when a later change of another field works', async () => {
  const api = server({ capture: true })
  const { saver, told } = saverOn(api, { current: api.row.current })
  api.otherClientSets({ zone: 'Africa/Cairo' })
  const { put } = api
  let puts = 0
  api.put = (values, version) => {
    puts += 1
    return puts === 2 ? Promise.reject(new ProblemDetailsError({ type: 'about:blank', title: 'Refused', status: 422 })) : put(values, version)
  }

  saver.edit({ capture: false })
  await vi.advanceTimersByTimeAsync(0)
  expect(puts).toBe(2)
  saver.edit({ zone: 'Europe/Athens' })
  await vi.advanceTimersByTimeAsync(60_000)

  expect(api.row.current.zone).toBe('Europe/Athens')
  expect(told).not.toHaveBeenCalled()
  saver.dispose()
})
