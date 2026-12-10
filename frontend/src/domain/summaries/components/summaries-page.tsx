import type { Key } from 'react-aria-components'
import { Tab, TabList, TabPanel, Tabs } from 'react-aria-components'

import { Page } from '@/components/page'
import { PageHeading } from '@/components/page-heading'
import { QueryError } from '@/components/query-error'
import { journalZoneOf, useUserSetting } from '@/domain/settings/apis/user-setting'
import { todayAt } from '@/lib/zoned-time'

import type { SummaryPeriod } from '../types'
import { SUMMARY_PERIODS } from './summary-words'
import { SummaryPanel } from './summary-panel'

interface SummariesPageProps {
  period: SummaryPeriod
  /** A date in the period, as yyyy-MM-dd. With none, the page shows the period of today. */
  date: string | undefined
  onPeriodChange: (period: SummaryPeriod) => void
}

export function SummariesPage({ period, date, onPeriodChange }: SummariesPageProps) {
  const setting = useUserSetting()
  // The Server puts each Session in a day of the time zone of Settings, so today is the date in that zone, as in the Journal.
  // An open of the page starts a run, so the page waits for the zone and does not run a Summary of another day first.
  const shownDate = date ?? (setting.data ? todayAt(journalZoneOf(setting.data), new Date()).toString() : undefined)
  const handleSelectionChange = (key: Key) => {
    const picked = SUMMARY_PERIODS.find((each) => each === key)
    if (picked) onPeriodChange(picked)
  }

  const panelOf = (period: SummaryPeriod) => {
    if (shownDate) return <SummaryPanel period={period} date={shownDate} />
    if (setting.isError)
      return <QueryError title="Your time zone did not load, so the page cannot tell which day is today." error={setting.error} onRetry={() => void setting.refetch()} />
    return <p role="status" className="text-muted-foreground">Loading your time zone</p>
  }

  return (
    <Page>
      <PageHeading>Summaries</PageHeading>
      {/* Manual activation: an arrow key moves the focus, and only Enter or Space opens a period and starts its run. */}
      <Tabs selectedKey={period} onSelectionChange={handleSelectionChange} keyboardActivation="manual" className="flex flex-col gap-6">
        <TabList aria-label="Period" className="grid grid-cols-5 gap-1 self-stretch rounded-lg bg-muted p-1 sm:self-start">
          {SUMMARY_PERIODS.map((each) => (
            <Tab
              key={each}
              id={each}
              className="flex h-8 cursor-default items-center justify-center rounded-md px-3 text-sm font-medium text-muted-foreground outline-none transition-colors hover:text-foreground data-focus-visible:ring-3 data-focus-visible:ring-ring/50 data-selected:bg-background data-selected:text-foreground data-selected:shadow-sm max-sm:h-11 max-sm:px-1"
            >
              {each}
            </Tab>
          ))}
        </TabList>
        {SUMMARY_PERIODS.map((each) => (
          <TabPanel key={each} id={each} className="rounded-lg outline-none data-focus-visible:ring-3 data-focus-visible:ring-ring/50">
            {panelOf(each)}
          </TabPanel>
        ))}
      </Tabs>
    </Page>
  )
}
