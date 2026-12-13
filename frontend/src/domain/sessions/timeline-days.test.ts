import { parseDate } from '@internationalized/date'
import { expect, test } from 'vitest'

import type { SessionSummaryDto } from '@/api/generated/models/types/session-summary-dto'

import { parseTimeZone } from '@/lib/zoned-time'

import { dayHeading, groupByDay, startTimeOf } from './timeline-days'

const today = parseDate('2026-11-06')
const row = (id: string, journalingDay: string, startedAt: string, timeZone = 'UTC') => ({ id, journalingDay, startedAt, timeZone }) as SessionSummaryDto

test('the two newest days have a name, and an older day has its date', () => {
  expect(dayHeading(today, today)).toBe('Today')
  expect(dayHeading(parseDate('2026-11-05'), today)).toBe('Yesterday')
  expect(dayHeading(parseDate('2026-11-01'), today)).toContain('November 1')
})

test('a day of another year names the year', () => {
  expect(dayHeading(parseDate('2025-11-01'), today)).toContain('2025')
})

test('rows of one day form one group, newest first', () => {
  const groups = groupByDay([row('a', '2026-11-06', '2026-11-06T20:00:00Z'), row('b', '2026-11-06', '2026-11-06T08:00:00Z'), row('c', '2026-11-05', '2026-11-05T20:00:00Z')])

  expect(groups.map((group) => [group.day, group.rows.map((r) => r.id)])).toEqual([
    ['2026-11-06', ['a', 'b']],
    ['2026-11-05', ['c']],
  ])
})

test('a Session that keeps the day of an earlier zone joins its day, and the days stay newest first', () => {
  const groups = groupByDay([
    row('in-los-angeles', '2026-11-10', '2026-11-11T06:00:00Z', 'America/Los_Angeles'),
    row('in-tokyo', '2026-11-11', '2026-11-10T16:00:00Z', 'Asia/Tokyo'),
    row('older', '2026-11-10', '2026-11-10T12:00:00Z'),
  ])

  expect(groups.map((group) => [group.day, group.rows.map((r) => r.id)])).toEqual([
    ['2026-11-11', ['in-tokyo']],
    ['2026-11-10', ['in-los-angeles', 'older']],
  ])
})

// Friday, November 20, 2026, read from Athens. By instant, 21:00 in Chicago (03:00 UTC on Saturday) is the newest.
const inChicago = row('chicago', '2026-11-20', '2026-11-21T03:00:00Z', 'America/Chicago')
const inAthens = row('athens', '2026-11-20', '2026-11-20T21:00:00Z', 'Europe/Athens')
const athens = parseTimeZone('Europe/Athens')

test('@SES-3 a day with Sessions of two zones lists them by the clock time that each shows', () => {
  const groups = groupByDay([inChicago, inAthens])

  expect(groups.map((group) => [group.day, group.rows.map((r) => r.id)])).toEqual([['2026-11-20', ['athens', 'chicago']]])
})

test('@SES-3 a start shows at the clock of the zone of its Session, and names that zone when it is not the zone of the Journal', () => {
  const time = { hour: 'numeric', minute: '2-digit' } as const

  expect(startTimeOf(inChicago, athens, time).replace(/\s/g, ' ')).toBe('9:00 PM CST')
  expect(startTimeOf(inAthens, athens, time).replace(/\s/g, ' ')).toBe('11:00 PM')
})

test('@SES-3 a start names no zone when the zone of the Journal is the same place under another name', () => {
  const inKolkata = row('kolkata', '2026-11-20', '2026-11-20T15:30:00Z', 'Asia/Kolkata')

  expect(startTimeOf(inKolkata, parseTimeZone('Asia/Calcutta'), { hour: 'numeric', minute: '2-digit' }).replace(/\s/g, ' ')).toBe('9:00 PM')
})
