import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'

import { RefusedSaveAlert } from '@/components/refused-save-alert'
import { Button } from '@/components/ui/button'
import { Textarea } from '@/components/ui/textarea'
import { useServerErrors } from '@/hooks/use-server-errors'
import { focusFirstError } from '@/lib/focus-first-error'

import { useLifeDetails, useProposeLifeDetailUpdate } from '../apis/life-details'
import { FieldMessage } from './field-message'
import { UPDATE_FIELDS, updateSchema, type UpdateFormValues } from './life-detail-form-schema'

const readingMessage = 'Recall is reading your update. This can take a few seconds.'

/** The result of an update counts only its proposals that are still open, so an accept or a reject leaves no old count. */
function outcomeOf(proposedIds: readonly string[], openIds: ReadonlySet<string>): string {
  if (proposedIds.length === 0) return 'Recall found nothing new in your update, so it proposes no change.'
  const count = proposedIds.filter((id) => openIds.has(id)).length
  if (count === 0) return ''
  return count === 1 ? 'Recall proposes 1 change. Accept or reject it below.' : `Recall proposes ${count} changes. Accept or reject each one below.`
}

export function LifeDetailUpdate() {
  const propose = useProposeLifeDetailUpdate()
  const openProposals = useLifeDetails().data?.proposals
  const form = useForm<UpdateFormValues>({
    resolver: zodResolver(updateSchema),
    defaultValues: { words: '' },
    shouldFocusError: false,
  })
  const serverErrors = useServerErrors(form, UPDATE_FIELDS)
  const [proposedIds, setProposedIds] = useState<string[] | null>(null)
  const { errors } = form.formState
  const outcome = proposedIds ? outcomeOf(proposedIds, new Set(openProposals?.map((proposal) => proposal.id))) : ''

  const handleSubmit = form.handleSubmit((values) => {
    serverErrors.clear()
    setProposedIds(null)
    propose.mutate(values.words.trim(), {
      onSuccess: (update) => {
        form.reset({ words: '' })
        setProposedIds(update.proposals.map((proposal) => proposal.id))
      },
      onError: (error) => serverErrors.show(error),
    })
  }, focusFirstError(form, UPDATE_FIELDS))

  return (
    <section aria-labelledby="life-detail-update-heading" className="flex flex-col gap-4">
      <form onSubmit={(event) => void handleSubmit(event)} noValidate className="flex flex-col gap-2">
        <h2 id="life-detail-update-heading" className="text-lg font-semibold">Tell Recall what changed</h2>
        <p id="life-detail-update-hint" className="text-sm text-muted-foreground">
          Type it in your own words, such as “I started a new job at Mercy Hospital.” Recall proposes changes to your life
          details, and nothing changes until you accept one.
        </p>
        <Textarea
          id="life-detail-update"
          dir="auto"
          aria-labelledby="life-detail-update-heading"
          readOnly={propose.isPending}
          aria-invalid={Boolean(errors.words)}
          aria-describedby={errors.words ? 'life-detail-update-hint life-detail-update-voice-hint life-detail-update-error' : 'life-detail-update-hint life-detail-update-voice-hint'}
          {...form.register('words', { onChange: () => setProposedIds(null) })}
        />
        <p id="life-detail-update-voice-hint" className="text-sm text-muted-foreground">
          You can also say it when you record an entry. Recall proposes the change after Cleanup.
        </p>
        <FieldMessage id="life-detail-update-error" message={errors.words?.message} />
        <RefusedSaveAlert problem={serverErrors.problem} />
        <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
          <p role="status" className="min-w-0 text-sm text-muted-foreground">{propose.isPending ? readingMessage : outcome}</p>
          <Button type="submit" className="ml-auto" isPending={propose.isPending}>Propose changes</Button>
        </div>
      </form>
    </section>
  )
}
