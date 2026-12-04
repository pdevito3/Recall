import { createFileRoute } from '@tanstack/react-router'
import { useRef } from 'react'

import { Page } from '@/components/page'
import { PageHeading } from '@/components/page-heading'
import { LifeDetailProposals } from '@/domain/life-details/components/life-detail-proposals'
import { LifeDetailUpdate } from '@/domain/life-details/components/life-detail-update'
import { LifeDetailsList } from '@/domain/life-details/components/life-details-list'

export const Route = createFileRoute('/life-details/')({
  component: LifeDetailsRoute,
  staticData: { breadcrumb: 'Life details' },
})

function LifeDetailsRoute() {
  const headingRef = useRef<HTMLHeadingElement>(null)

  return (
    <Page>
      <PageHeading ref={headingRef}>Life details</PageHeading>
      {/* LD-17: the facts go to the model provider. */}
      <p className="max-w-prose text-muted-foreground">
        These are facts about your life, such as where you work, where you live, and who is close to you. Cleanup and
        Summaries read them to understand your entries, so each one goes to the model provider that an Admin connected.
      </p>
      <LifeDetailUpdate />
      <LifeDetailProposals headingRef={headingRef} />
      <LifeDetailsList headingRef={headingRef} />
    </Page>
  )
}
