import { zodResolver } from '@hookform/resolvers/zod'
import { parseDate } from '@internationalized/date'
import { useEffect, useRef, useState, type RefObject } from 'react'
import { useForm } from 'react-hook-form'

import type { LifeDetailProposalDto, LifeDetailProposalDtoKindEnumKey } from '@/api/generated/models/types/life-detail-proposal-dto'
import { Notification } from '@/components/notification'
import { RefusedSaveAlert } from '@/components/refused-save-alert'
import { Button } from '@/components/ui/button'
import { Label } from '@/components/ui/label'
import { Link } from '@/components/ui/link'
import {
  ResponsiveDialog,
  ResponsiveDialogClose,
  ResponsiveDialogDescription,
  ResponsiveDialogFooter,
  ResponsiveDialogHeader,
  ResponsiveDialogTitle,
  ResponsiveDialogTrigger,
} from '@/components/ui/responsive-dialog'
import { Textarea } from '@/components/ui/textarea'
import { useServerErrors } from '@/hooks/use-server-errors'
import { focusFirstError } from '@/lib/focus-first-error'
import { faultTraceIdOf, isProblemDetailsError } from '@/lib/problem-details'
import { formatDate } from '@/lib/zoned-time'

import { useAcceptLifeDetailProposal, useLifeDetails, useRejectLifeDetailProposal } from '../apis/life-details'
import { excerptOf } from '../excerpt'
import { FieldMessage } from './field-message'
import { acceptSchema, LIFE_DETAIL_FIELDS, type AcceptFormValues } from './life-detail-form-schema'

const KIND_LABELS: Record<LifeDetailProposalDtoKindEnumKey, string> = {
  Add: 'Add a life detail',
  Change: 'Change a life detail',
  Remove: 'Remove a life detail',
}

const ACCEPTED: Record<LifeDetailProposalDtoKindEnumKey, string> = {
  Add: 'Life detail added',
  Change: 'Life detail changed',
  Remove: 'Life detail removed',
}

const goneMessage = 'This proposal is no longer open. The list shows the proposals that are open now.'

const isGone = (error: unknown) => isProblemDetailsError(error) && error.status === 404

function nameOf(proposal: LifeDetailProposalDto): string {
  switch (proposal.kind) {
    case 'Add':
      return `the new life detail “${excerptOf(proposal.text ?? '')}”`
    case 'Change':
      return `the change to “${excerptOf(proposal.targetText ?? '')}”`
    case 'Remove':
      return `the removal of “${excerptOf(proposal.targetText ?? '')}”`
  }
}

export function LifeDetailProposals({ headingRef }: { headingRef: RefObject<HTMLHeadingElement | null> }) {
  const overview = useLifeDetails()
  // An accept or a reject takes away the row, its buttons, and an open dialog. The dialog keeps the focus while it is
  // open, so the heading takes the focus only after the row is gone, and only when the focus has no other place.
  const [settledId, setSettledId] = useState<string | null>(null)
  const focusedAfter = useRef<string | null>(null)
  const isSettledRowGone = settledId !== null && !overview.data?.proposals.some((proposal) => proposal.id === settledId)
  useEffect(() => {
    if (!isSettledRowGone || focusedAfter.current === settledId) return
    focusedAfter.current = settledId
    const focused = document.activeElement
    if (!focused || focused === document.body || !focused.isConnected) headingRef.current?.focus()
  }, [isSettledRowGone, settledId, headingRef])

  const proposals = overview.data?.proposals ?? []
  if (proposals.length === 0) return null

  return (
    <section aria-labelledby="life-detail-proposals-heading" className="flex flex-col gap-4">
      <div className="flex flex-col gap-2">
        <h2 id="life-detail-proposals-heading" className="text-lg font-semibold">Proposed changes</h2>
        <p className="text-sm text-muted-foreground">
          Each proposal comes from one of your entries or from an update. Nothing changes until you accept it.
        </p>
      </div>
      <ul aria-label="Proposed changes" className="flex flex-col divide-y rounded-lg border">
        {proposals.map((proposal) => (
          <li key={proposal.id} className="flex flex-wrap items-start justify-between gap-x-3 gap-y-2 p-3">
            <div className="flex min-w-0 flex-1 basis-60 flex-col gap-1">
              <h3 className="font-semibold">{KIND_LABELS[proposal.kind]}</h3>
              <ProposalWords proposal={proposal} />
              <ProposalSource proposal={proposal} />
            </div>
            <div className="flex shrink-0 gap-1">
              <AcceptProposal proposal={proposal} onSettled={setSettledId} />
              <RejectProposal proposal={proposal} onSettled={setSettledId} />
            </div>
          </li>
        ))}
      </ul>
    </section>
  )
}

function ProposalWords({ proposal }: { proposal: LifeDetailProposalDto }) {
  if (proposal.kind === 'Change') {
    return (
      <>
        <span className="text-sm text-muted-foreground whitespace-pre-line wrap-anywhere">
          Now: <span dir="auto">{proposal.targetText}</span>
        </span>
        <span className="whitespace-pre-line wrap-anywhere">
          New: <span dir="auto">{proposal.text}</span>
        </span>
      </>
    )
  }
  return (
    <span dir="auto" className="whitespace-pre-line wrap-anywhere">
      {proposal.kind === 'Add' ? proposal.text : proposal.targetText}
    </span>
  )
}

function ProposalSource({ proposal }: { proposal: LifeDetailProposalDto }) {
  if (!proposal.sourceSessionId) return <span className="text-sm text-muted-foreground">From an update</span>
  const day = proposal.sourceJournalingDay
    ? formatDate(parseDate(proposal.sourceJournalingDay), { month: 'long', day: 'numeric', year: 'numeric' })
    : null
  return (
    <Link
      to="/sessions/$id"
      params={{ id: proposal.sourceSessionId }}
      className="flex w-fit items-center text-sm text-muted-foreground underline underline-offset-4 hover:text-primary max-sm:min-h-11"
    >
      {day ? `From your entry of ${day}` : 'From an entry'}
    </Link>
  )
}

interface ProposalActionProps {
  proposal: LifeDetailProposalDto
  onSettled: (id: string) => void
}

function AcceptProposal({ proposal, onSettled }: ProposalActionProps) {
  const [isOpen, setIsOpen] = useState(false)

  const handleDone = () => {
    setIsOpen(false)
    onSettled(proposal.id)
  }

  return (
    <ResponsiveDialogTrigger isOpen={isOpen} onOpenChange={setIsOpen}>
      <Button variant="ghost" aria-label={`Accept ${nameOf(proposal)}`}>Accept</Button>
      <ResponsiveDialog>
        <AcceptForm proposal={proposal} onDone={handleDone} />
      </ResponsiveDialog>
    </ResponsiveDialogTrigger>
  )
}

function AcceptForm({ proposal, onDone }: { proposal: LifeDetailProposalDto; onDone: () => void }) {
  const accept = useAcceptLifeDetailProposal()
  const hasWords = proposal.kind !== 'Remove'
  const form = useForm<AcceptFormValues>({
    resolver: hasWords ? zodResolver(acceptSchema) : undefined,
    defaultValues: { text: proposal.text ?? '' },
    shouldFocusError: false,
  })
  const serverErrors = useServerErrors(form, LIFE_DETAIL_FIELDS)
  const isSending = useRef(false)
  const { errors } = form.formState
  const fieldId = `accept-${proposal.id}`

  // The awaited accept, not the callbacks of mutate: the refetch takes away the row, and this form, before it resolves.
  const handleSubmit = form.handleSubmit(async (values) => {
    if (isSending.current) return
    isSending.current = true
    serverErrors.clear()
    try {
      await accept.mutateAsync({ id: proposal.id, text: hasWords ? values.text.trim() : null })
    } catch (error) {
      if (isGone(error)) {
        Notification.error(goneMessage)
        onDone()
      } else {
        serverErrors.show(error)
      }
      return
    } finally {
      isSending.current = false
    }
    Notification.success(ACCEPTED[proposal.kind])
    onDone()
  }, focusFirstError(form, LIFE_DETAIL_FIELDS))

  return (
    <form onSubmit={(event) => void handleSubmit(event)} noValidate className="flex flex-col gap-4">
      <ResponsiveDialogHeader>
        <AcceptHeader proposal={proposal} />
      </ResponsiveDialogHeader>

      {proposal.kind === 'Change' && (
        <p className="text-sm whitespace-pre-line wrap-anywhere">
          Now: <span dir="auto">{proposal.targetText}</span>
        </p>
      )}
      {proposal.kind === 'Remove' && <p dir="auto" className="text-sm whitespace-pre-line wrap-anywhere">{proposal.targetText}</p>}

      {hasWords && (
        <div className="flex flex-col gap-2">
          <Label htmlFor={fieldId}>Life detail</Label>
          <Textarea
            id={fieldId}
            dir="auto"
            aria-invalid={Boolean(errors.text)}
            aria-describedby={errors.text ? `${fieldId}-error` : undefined}
            {...form.register('text')}
          />
          <FieldMessage id={`${fieldId}-error`} message={errors.text?.message} />
        </div>
      )}

      <RefusedSaveAlert problem={serverErrors.problem} />

      <ResponsiveDialogFooter>
        {hasWords ? (
          <>
            <ResponsiveDialogClose>Cancel</ResponsiveDialogClose>
            <Button type="submit" isPending={accept.isPending}>Accept</Button>
          </>
        ) : (
          <>
            <ResponsiveDialogClose>Keep life detail</ResponsiveDialogClose>
            <Button type="submit" variant="destructive" isPending={accept.isPending}>Remove life detail</Button>
          </>
        )}
      </ResponsiveDialogFooter>
    </form>
  )
}

function AcceptHeader({ proposal }: { proposal: LifeDetailProposalDto }) {
  switch (proposal.kind) {
    case 'Add':
      return (
        <>
          <ResponsiveDialogTitle>Add this life detail?</ResponsiveDialogTitle>
          <ResponsiveDialogDescription>Edit the words if you need to, then accept.</ResponsiveDialogDescription>
        </>
      )
    case 'Change':
      return (
        <>
          <ResponsiveDialogTitle>Change this life detail?</ResponsiveDialogTitle>
          <ResponsiveDialogDescription>Edit the new words if you need to, then accept.</ResponsiveDialogDescription>
        </>
      )
    case 'Remove':
      return (
        <>
          <ResponsiveDialogTitle>Remove this life detail?</ResponsiveDialogTitle>
          <ResponsiveDialogDescription>
            Cleanup and Summaries stop reading this life detail. You cannot undo this.
          </ResponsiveDialogDescription>
        </>
      )
  }
}

function RejectProposal({ proposal, onSettled }: ProposalActionProps) {
  const reject = useRejectLifeDetailProposal()

  // The awaited reject, as for the accept. The client shows no toast for it, so a gone proposal gets the words of the
  // accept, and each other failure gets the toast that the client would show.
  const handleReject = async () => {
    try {
      await reject.mutateAsync(proposal.id)
    } catch (error) {
      if (isGone(error)) {
        Notification.error(goneMessage)
        onSettled(proposal.id)
      } else if (error instanceof Error) {
        Notification.error(error.message, { traceId: faultTraceIdOf(error) ?? undefined })
      }
      return
    }
    Notification.success('Proposal rejected')
    onSettled(proposal.id)
  }

  return (
    <Button
      variant="ghost"
      aria-label={`Reject ${nameOf(proposal)}`}
      isPending={reject.isPending}
      onPress={() => void handleReject()}
    >
      Reject
    </Button>
  )
}
