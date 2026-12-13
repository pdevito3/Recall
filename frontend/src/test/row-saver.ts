import { vi } from 'vitest'

import { RowSaver, type RowSaverState, type StaleRules } from '@/domain/sessions/autosave/row-saver'
import { ProblemDetailsError, STALE_VERSION_PROBLEM_TYPE } from '@/lib/problem-details'

export interface Fields {
  capture: boolean
  zone: string | null
  topics: string[]
}

export interface Row extends Fields {
  version: number
}

export const stale = () => new ProblemDetailsError({ type: STALE_VERSION_PROBLEM_TYPE, title: 'Changed', status: 409 })

const rules = {
  asksFirst: (field: keyof Fields, value: Fields[keyof Fields]) => field === 'capture' && value === true,
  neverAsks: (field: keyof Fields, value: Fields[keyof Fields]) => field === 'capture' && value === false,
}

export const rulesOfLocation: StaleRules<Fields> = { ...rules, onlyFromALiveClick: (field, value) => field === 'capture' && value === true }

export const fieldsOf = ({ capture, zone, topics }: Row): Fields => ({ capture, zone, topics })

export function server(start: Partial<Row> = {}) {
  const row: { current: Row } = { current: { capture: false, zone: 'UTC', topics: [], version: 1, ...start } }
  const puts: { values: Fields; version: number }[] = []
  let reads = 0
  let isDown = false
  return {
    row,
    puts,
    reads: () => reads,
    goesDown() {
      isDown = true
    },
    comesBack() {
      isDown = false
    },
    otherClientSets(patch: Partial<Row>) {
      row.current = { ...row.current, ...patch, version: row.current.version + 1 }
    },
    read: () => {
      reads += 1
      return Promise.resolve(row.current)
    },
    put: (values: Fields, version: number) => {
      puts.push({ values, version })
      if (isDown) return Promise.reject(new Error('Network Error'))
      if (version !== row.current.version) return Promise.reject(stale())
      row.current = { ...values, version: version + 1 }
      return Promise.resolve(row.current)
    },
  }
}

export function saverOn(api: ReturnType<typeof server>, copy: { current: Row }, more: { onState?: (state: RowSaverState<Fields> | null) => void; rules?: StaleRules<Fields> } = {}) {
  const told = vi.fn()
  const saver = new RowSaver<Fields, Row>({
    copyOf: () => copy.current,
    read: async () => {
      copy.current = await api.read()
      return copy.current
    },
    fieldsOf,
    versionOf: (row) => row.version,
    epochOf: () => null,
    put: (values, version) => api.put(values, version),
    onReply: (row) => {
      copy.current = row
    },
    rules: more.rules ?? rules,
    onAppliedWithNoAsk: told,
    onStateChange: more.onState,
  })
  return { saver, told }
}
