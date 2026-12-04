import { memo, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { parseDate } from '@internationalized/date'

import type { SessionSummaryDto } from '@/api/generated/models/types/session-summary-dto'
import { FirstEntryArt } from '@/components/empty-art/first-entry-art'
import { EmptyState } from '@/components/empty-state'
import { QueryError } from '@/components/query-error'
import { Badge } from '@/components/ui/badge'
import { buttonVariants } from '@/components/ui/button-variants'
import { Link } from '@/components/ui/link'
import { useLifeDetails } from '@/domain/life-details/apis/life-details'
import { usePeopleDirectory } from '@/domain/people/apis/people'
import { formatInstant, todayAt, type TimeZone } from '@/lib/zoned-time'

import { useSessionTimeline } from '../apis/get-session-timeline'
import { activityNone } from '../tags'
import { shownPreviewOf } from '../preview'
import { dayHeading, groupByDay, type DayGroup } from '../timeline-days'

const loadAheadPx = 1200

interface TimelineProps {
  zone: TimeZone
  hiddenSessionId: string | null
}

/** A load faster than this would only flash the words, so they show only for a load that a person waits for. */
const loadingShowsAfterMs = 400

function LoadingEntries() {
  const [isSlow, setIsSlow] = useState(false)
  useEffect(() => {
    const timer = setTimeout(() => setIsSlow(true), loadingShowsAfterMs)
    return () => clearTimeout(timer)
  }, [])
  if (!isSlow) return null
  return <p role="status" aria-label="Loading your entries" className="text-muted-foreground">Loading your entries</p>
}

export function Timeline({ zone, hiddenSessionId }: TimelineProps) {
  const timeline = useSessionTimeline()
  const { hasNextPage, isFetchingNextPage, isFetchNextPageError, fetchNextPage } = timeline
  const directory = usePeopleDirectory().data
  const labels = useMemo(() => new Map(directory?.map((person) => [person.id, person.label])), [directory])
  const sentinel = useRef<HTMLDivElement>(null)
  const pageCount = timeline.data?.pages.length ?? 0

  // An observer tells only of a change. A new observer tells where the end of the list is after each page.
  useEffect(() => {
    if (!hasNextPage || isFetchNextPageError || !sentinel.current) return
    const observer = new IntersectionObserver(
      ([entry]) => {
        if (entry.isIntersecting && !isFetchingNextPage) void fetchNextPage()
      },
      { rootMargin: `${loadAheadPx}px` },
    )
    observer.observe(sentinel.current)
    return () => observer.disconnect()
  }, [hasNextPage, isFetchingNextPage, isFetchNextPageError, fetchNextPage, pageCount])

  const groups = useMemo(() => {
    const rows = timeline.data?.pages.flatMap((page) => page.items) ?? []
    return groupByDay(rows.filter((row) => row.id !== hiddenSessionId))
  }, [timeline.data, hiddenSessionId])

  if (timeline.isPending) return <LoadingEntries />
  if (timeline.isLoadingError) {
    return <QueryError title="Your entries did not load." error={timeline.error} onRetry={() => timeline.refetch()} />
  }
  if (groups.length === 0) {
    const hasSession = hiddenSessionId !== null || timeline.data.pages.some((page) => page.items.length > 0)
    return hasSession ? <NoEntries /> : <NoSession />
  }

  const today = todayAt(zone, new Date())

  return (
    <div className="flex flex-col gap-6">
      {groups.map((group) => (
        <DaySection key={group.day} group={group} today={today.toString()} zone={zone} labels={labels} />
      ))}
      <div ref={sentinel}>
        {isFetchingNextPage && <p role="status" className="py-2 text-center text-sm text-muted-foreground">Loading more entries</p>}
        {timeline.isFetchNextPageError && (
          <QueryError title="More entries did not load." error={timeline.error} onRetry={() => fetchNextPage()} />
        )}
      </div>
    </div>
  )
}

function NoEntries({ invitation }: { invitation?: ReactNode }) {
  return <EmptyState art={<FirstEntryArt />} title="No entries yet" description="Your entries show here. Write your first one above." action={invitation} />
}

/** LD-18: a User with no Session and no Life detail gets an invitation to tell Recall about their life. */
function NoSession() {
  const lifeDetails = useLifeDetails()
  if (lifeDetails.data?.details.length !== 0) return <NoEntries />
  return (
    <NoEntries
      invitation={
        <div className="flex flex-col items-center gap-3">
          <p className="max-w-sm text-sm text-muted-foreground">
            Recall understands your entries better when it knows where you work, where you live, and who is close to you.
          </p>
          {/* The words wrap in a narrow window with a large font, as the page must not scroll sideways. */}
          <Link to="/life-details" className={buttonVariants({ variant: 'outline', className: 'h-auto min-h-8 max-w-full py-1.5 text-center whitespace-normal' })}>
            Tell Recall about your life
          </Link>
        </div>
      }
    />
  )
}

interface DaySectionProps {
  group: DayGroup
  today: string
  zone: TimeZone
  labels: Map<string, string>
}

const DaySection = memo(function DaySection({ group, today, zone, labels }: DaySectionProps) {
  const headingId = `day-${group.day}`
  const heading = dayHeading(parseDate(group.day), parseDate(today))
  return (
    <section aria-labelledby={headingId}>
      <div className="sticky top-0 z-10 flex items-center justify-between gap-2 bg-background py-1">
        <h2 id={headingId} className="min-w-0 text-sm font-semibold text-muted-foreground">
          {heading}
        </h2>
        <Link
          to="/summaries"
          search={{ period: 'Day', date: group.day }}
          aria-label={`Summary of ${heading}`}
          className={buttonVariants({ variant: 'ghost', size: 'sm' })}
        >
          Summary
        </Link>
      </div>
      <ul className="flex flex-col gap-2">
        {group.rows.map((row) => (
          <TimelineRow key={row.id} row={row} zone={zone} labels={labels} />
        ))}
      </ul>
    </section>
  )
}, sameDaySection)

function sameDaySection(a: DaySectionProps, b: DaySectionProps) {
  return (
    a.today === b.today &&
    a.zone === b.zone &&
    a.labels === b.labels &&
    a.group.rows.length === b.group.rows.length &&
    a.group.rows.every((row, index) => row === b.group.rows[index])
  )
}

function TimelineRow({ row, zone, labels }: { row: SessionSummaryDto; zone: TimeZone; labels: Map<string, string> }) {
  const time = formatInstant(new Date(row.startedAt), zone, { hour: 'numeric', minute: '2-digit' })
  const people = row.personIds.flatMap((id) => labels.get(id) ?? [])
  const tags = new Set([
    ...(row.activity && row.activity !== activityNone ? [row.activity] : []),
    ...row.moods,
    ...row.topics.map((topic) => topic.name),
    ...people.map((label) => `@${label}`),
  ])
  return (
    <li className="[contain-intrinsic-size:auto_5.5rem] [content-visibility:auto]">
      <Link
        to="/sessions/$id"
        params={{ id: row.id }}
        className="flex min-h-11 flex-col gap-1 rounded-lg border bg-card p-3 outline-none hover:bg-accent focus-visible:ring-[3px] focus-visible:ring-ring/50"
      >
        <span className="text-xs text-muted-foreground">{time}</span>
        <span dir="auto" className="line-clamp-3 wrap-anywhere">
          {shownPreviewOf(row.preview) || <span className="text-muted-foreground">No words yet</span>}
        </span>
        {tags.size > 0 && (
          <span className="flex flex-wrap gap-1 pt-1">
            {[...tags].map((tag) => (
              <Badge key={tag} variant="secondary" className="max-w-full">
                <span className="truncate">{tag}</span>
              </Badge>
            ))}
          </span>
        )}
      </Link>
    </li>
  )
}
