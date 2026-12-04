import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'

import { RefusedSaveAlert } from '@/components/refused-save-alert'
import { Button } from '@/components/ui/button'
import { Textarea } from '@/components/ui/textarea'
import { useServerErrors } from '@/hooks/use-server-errors'
import { focusFirstError } from '@/lib/focus-first-error'

import { useProposeLifeDetailUpdate } from '../apis/life-details'
import { FieldMessage } from './field-message'
import { UPDATE_FIELDS, updateSchema, type UpdateFormValues } from './life-detail-form-schema'

function outcomeOf(count: number): string {
  if (count === 0) return 'Recall found nothing new in your update, so it proposes no change.'
  return count === 1 ? 'Recall proposes 1 change. Accept or reject it below.' : `Recall proposes ${count} changes. Accept or reject each one below.`
}

/**
 * LD-5 and LD-6: the User says what changed, and the model provider proposes changes. A failure keeps the words in the
 * field with the reason, so the User can send them again.
 */
export function LifeDetailUpdate() {
  const propose = useProposeLifeDetailUpdate()
  const form = useForm<UpdateFormValues>({
    resolver: zodResolver(updateSchema),
    defaultValues: { words: '' },
    shouldFocusError: false,
  })
  const serverErrors = useServerErrors(form, UPDATE_FIELDS)
  const [outcome, setOutcome] = useState('')
  const { errors } = form.formState

  const handleSubmit = form.handleSubmit((values) => {
    serverErrors.clear()
    setOutcome('')
    propose.mutate(values.words.trim(), {
      onSuccess: (update) => {
        form.reset({ words: '' })
        setOutcome(outcomeOf(update.proposals.length))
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
          aria-describedby={errors.words ? 'life-detail-update-hint life-detail-update-error' : 'life-detail-update-hint'}
          {...form.register('words', { onChange: () => setOutcome('') })}
        />
        <FieldMessage id="life-detail-update-error" message={errors.words?.message} />
        <RefusedSaveAlert problem={serverErrors.problem} />
        <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
          <Button type="submit" isPending={propose.isPending}>Propose changes</Button>
          {propose.isPending && (
            <p role="status" className="text-sm text-muted-foreground">Recall is reading your update. This can take a few seconds.</p>
          )}
        </div>
        <p role="status" className="text-sm text-muted-foreground empty:hidden">{outcome}</p>
      </form>
    </section>
  )
}
