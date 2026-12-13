import type { CalendarDate, CalendarDateTime } from '@internationalized/date'

import type { SessionSummaryDto } from '@/api/generated/models/types/session-summary-dto'
import { formatDate, formatInstant, isSameZone, parseTimeZoneOrUtc, wallClockAt, type TimeZone } from '@/lib/zoned-time'

export interface DayGroup {
  day: string
  rows: SessionSummaryDto[]
}

/**
 * The rows of each Journaling day, newest clock time first. A day can hold Sessions of several zones, so the order of
 * the start instants, which the API gives, can differ from the order of the clock times that a row shows.
 */
export function groupByDay(rows: SessionSummaryDto[]): DayGroup[] {
  const groups = new Map<string, { row: SessionSummaryDto; clock: CalendarDateTime }[]>()
  for (const row of rows) {
    const entry = { row, clock: wallClockAt(new Date(row.startedAt), parseTimeZoneOrUtc(row.timeZone)) }
    const group = groups.get(row.journalingDay)
    if (group) group.push(entry)
    else groups.set(row.journalingDay, [entry])
  }
  return [...groups]
    .map(([day, entries]) => ({ day, rows: entries.sort((a, b) => b.clock.compare(a.clock)).map(({ row }) => row) }))
    .sort((a, b) => b.day.localeCompare(a.day))
}

/**
 * The start of a Session at the clock of its own zone, so that it agrees with its Journaling day. The time names the
 * zone when it is not the zone of the Journal, because the reader would take it for a time of their own zone.
 */
export function startTimeOf(session: Pick<SessionSummaryDto, 'startedAt' | 'timeZone'>, journalZone: TimeZone, options: Intl.DateTimeFormatOptions): string {
  const zone = parseTimeZoneOrUtc(session.timeZone)
  return formatInstant(new Date(session.startedAt), zone, { ...options, showZone: !isSameZone(zone, journalZone) })
}

export function dayHeading(day: CalendarDate, today: CalendarDate): string {
  if (day.compare(today) === 0) return 'Today'
  if (day.compare(today.subtract({ days: 1 })) === 0) return 'Yesterday'
  const year = day.year === today.year ? undefined : 'numeric'
  return formatDate(day, { weekday: 'long', month: 'long', day: 'numeric', year })
}
