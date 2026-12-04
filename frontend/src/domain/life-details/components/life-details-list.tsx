import { useState, type RefObject } from 'react'

import type { LifeDetailDto } from '@/api/generated/models/types/life-detail-dto'
import { Notification } from '@/components/notification'
import { QueryError } from '@/components/query-error'
import { Button } from '@/components/ui/button'
import {
  ResponsiveDialog,
  ResponsiveDialogClose,
  ResponsiveDialogDescription,
  ResponsiveDialogFooter,
  ResponsiveDialogHeader,
  ResponsiveDialogTitle,
  ResponsiveDialogTrigger,
} from '@/components/ui/responsive-dialog'
import { isProblemDetailsError } from '@/lib/problem-details'

import { useDeleteLifeDetail, useLifeDetails } from '../apis/life-details'
import { excerptOf } from '../excerpt'
import { LifeDetailForm } from './life-detail-form'

interface LifeDetailsListProps {
  headingRef: RefObject<HTMLHeadingElement | null>
}

export function LifeDetailsList({ headingRef }: LifeDetailsListProps) {
  return (
    <section aria-labelledby="your-life-details-heading" className="flex flex-col gap-4">
      <div className="flex flex-col gap-2">
        <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
          <h2 id="your-life-details-heading" className="text-lg font-semibold">Your life details</h2>
          <AddLifeDetail />
        </div>
        <p className="text-sm text-muted-foreground">
          Add, edit, or delete a fact at any time. Recall changes none of them unless you accept a proposal.
        </p>
      </div>
      <LifeDetailRows headingRef={headingRef} />
    </section>
  )
}

function LifeDetailRows({ headingRef }: LifeDetailsListProps) {
  const overview = useLifeDetails()

  if (overview.isPending) {
    return <p role="status" aria-label="Loading your life details" className="text-muted-foreground">Loading your life details</p>
  }
  if (overview.isError) {
    return <QueryError title="Your life details did not load." error={overview.error} onRetry={() => overview.refetch()} />
  }
  if (overview.data.details.length === 0) {
    return <p className="text-muted-foreground">You have no life details yet. Add one, such as where you work or who you live with.</p>
  }

  return (
    <ul aria-label="Your life details" className="flex flex-col divide-y rounded-lg border">
      {overview.data.details.map((detail) => (
        <li key={detail.id} className="flex flex-wrap items-start justify-between gap-x-3 gap-y-2 p-3">
          <span dir="auto" className="min-w-0 flex-1 basis-60 whitespace-pre-line wrap-anywhere">{detail.text}</span>
          <div className="flex shrink-0 gap-1">
            <EditLifeDetail detail={detail} />
            <DeleteLifeDetail detail={detail} headingRef={headingRef} />
          </div>
        </li>
      ))}
    </ul>
  )
}

function AddLifeDetail() {
  const [isOpen, setIsOpen] = useState(false)

  return (
    <ResponsiveDialogTrigger isOpen={isOpen} onOpenChange={setIsOpen}>
      <Button>Add life detail</Button>
      <ResponsiveDialog>
        <LifeDetailForm onSaved={() => setIsOpen(false)} />
      </ResponsiveDialog>
    </ResponsiveDialogTrigger>
  )
}

function EditLifeDetail({ detail }: { detail: LifeDetailDto }) {
  const [isOpen, setIsOpen] = useState(false)

  return (
    <ResponsiveDialogTrigger isOpen={isOpen} onOpenChange={setIsOpen}>
      <Button variant="ghost" aria-label={`Edit ${excerptOf(detail.text)}`}>Edit</Button>
      <ResponsiveDialog>
        <LifeDetailForm detail={detail} onSaved={() => setIsOpen(false)} />
      </ResponsiveDialog>
    </ResponsiveDialogTrigger>
  )
}

function DeleteLifeDetail({ detail, headingRef }: { detail: LifeDetailDto; headingRef: RefObject<HTMLHeadingElement | null> }) {
  const remove = useDeleteLifeDetail()

  const handleDelete = () =>
    remove.mutate({ id: detail.id, version: detail.version }, {
      onSuccess: () => {
        Notification.success('Life detail deleted')
        headingRef.current?.focus()
      },
      onError: (error) => {
        if (isProblemDetailsError(error) && error.status === 404) headingRef.current?.focus()
      },
    })

  return (
    <ResponsiveDialogTrigger>
      <Button variant="ghost" aria-label={`Delete ${excerptOf(detail.text)}`} isPending={remove.isPending}>
        Delete
      </Button>
      <ResponsiveDialog>
        <ResponsiveDialogHeader>
          <ResponsiveDialogTitle>Delete this life detail?</ResponsiveDialogTitle>
          <ResponsiveDialogDescription>
            Cleanup and Summaries stop reading this life detail, and each proposal about it goes too. You cannot undo a
            delete.
          </ResponsiveDialogDescription>
        </ResponsiveDialogHeader>
        <p dir="auto" className="mt-4 text-sm whitespace-pre-line wrap-anywhere">{detail.text}</p>
        <ResponsiveDialogFooter>
          <ResponsiveDialogClose>Keep life detail</ResponsiveDialogClose>
          <ResponsiveDialogClose variant="destructive" onPress={handleDelete}>
            Delete life detail
          </ResponsiveDialogClose>
        </ResponsiveDialogFooter>
      </ResponsiveDialog>
    </ResponsiveDialogTrigger>
  )
}
