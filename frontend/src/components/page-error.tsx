import type { ErrorComponentProps } from '@tanstack/react-router'

import { FaultReference } from '@/components/fault-reference'
import { Button } from '@/components/ui/button'
import { PageHeading } from '@/components/page-heading'
import { leaveTheApp, thisPageAgain, useLeftTheApp } from '@/domain/auth/apis/leave-the-app'
import { WordsLeftAtSignOut } from '@/domain/auth/components/words-left-at-sign-out'
import { faultTraceIdOf } from '@/lib/problem-details'

export function PageError({ error }: Pick<ErrorComponentProps, 'error'>) {
  // The error page of the root route takes the place of the screen of the root, so it shows the words itself.
  const left = useLeftTheApp()
  if (left && left.why !== 'anotherPerson') return <WordsLeftAtSignOut {...left} />
  const traceId = faultTraceIdOf(error)
  return (
    <div className="mx-auto flex max-w-md flex-col items-center px-4 py-16 text-center">
      <PageHeading>This page did not load</PageHeading>
      <p className="mt-2 text-muted-foreground">Check your connection, then load the page again.</p>
      <Button className="mt-6" onPress={() => leaveTheApp({ why: 'pageDidNotLoad', to: thisPageAgain() })}>
        Load the page again
      </Button>
      {traceId && <FaultReference traceId={traceId} className="mt-4 text-muted-foreground" />}
    </div>
  )
}
