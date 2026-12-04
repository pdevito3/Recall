import { zodResolver } from '@hookform/resolvers/zod'
import { useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'

import type { LifeDetailDto } from '@/api/generated/models/types/life-detail-dto'
import { Notification } from '@/components/notification'
import { RefusedSaveAlert } from '@/components/refused-save-alert'
import { LatestLoadedNote, StaleVersionAlert } from '@/components/stale-version-alert'
import { Button } from '@/components/ui/button'
import { Label } from '@/components/ui/label'
import {
  ResponsiveDialogClose,
  ResponsiveDialogDescription,
  ResponsiveDialogFooter,
  ResponsiveDialogHeader,
  ResponsiveDialogTitle,
} from '@/components/ui/responsive-dialog'
import { Textarea } from '@/components/ui/textarea'
import { useLoadLatest } from '@/hooks/use-load-latest'
import { useServerErrors } from '@/hooks/use-server-errors'
import { focusFirstError } from '@/lib/focus-first-error'

import { lifeDetailOptions, useAddLifeDetail, useUpdateLifeDetail } from '../apis/life-details'
import { EMPTY_LIFE_DETAIL, LIFE_DETAIL_FIELDS, lifeDetailSchema, valuesOf, type LifeDetailFormValues } from './life-detail-form-schema'
import { FieldMessage } from './field-message'

const FIELD_LABELS: Record<(typeof LIFE_DETAIL_FIELDS)[number], string> = { text: 'Life detail' }

interface LifeDetailFormProps {
  detail?: LifeDetailDto
  onSaved: () => void
}

export function LifeDetailForm({ detail, onSaved }: LifeDetailFormProps) {
  const queryClient = useQueryClient()
  const add = useAddLifeDetail()
  const update = useUpdateLifeDetail()
  const form = useForm<LifeDetailFormValues>({
    resolver: zodResolver(lifeDetailSchema),
    defaultValues: detail ? valuesOf(detail) : EMPTY_LIFE_DETAIL,
    shouldFocusError: false,
  })
  const serverErrors = useServerErrors(form, LIFE_DETAIL_FIELDS)
  const latest = useLoadLatest(form, LIFE_DETAIL_FIELDS)
  const { errors } = form.formState
  const save = detail ? update : add
  const fieldId = detail ? `life-detail-${detail.id}` : 'new-life-detail'

  const handleSubmit = form.handleSubmit((values) => {
    serverErrors.clear()
    latest.clear()
    const text = values.text.trim()
    const handlers = {
      onSuccess: () => {
        Notification.success(detail ? 'Life detail saved' : 'Life detail added')
        onSaved()
      },
      onError: (error: Error) => serverErrors.show(error),
    }
    if (detail) update.mutate({ id: detail.id, body: { text, version: values.version } }, handlers)
    else add.mutate({ text }, handlers)
  }, focusFirstError(form, LIFE_DETAIL_FIELDS))

  const handleLoadLatest = async () => {
    if (!detail) return
    const loaded = await latest.load(async () => {
      const record = await queryClient.fetchQuery({ ...lifeDetailOptions(detail.id), staleTime: 0 }).catch(() => undefined)
      return record && valuesOf(record)
    })
    if (loaded) serverErrors.clear()
  }

  return (
    <form onSubmit={(event) => void handleSubmit(event)} noValidate className="flex flex-col gap-4">
      <ResponsiveDialogHeader>
        <ResponsiveDialogTitle>{detail ? 'Edit life detail' : 'Add a life detail'}</ResponsiveDialogTitle>
        <ResponsiveDialogDescription>
          One fact in your words, such as where you work or who you live with.
        </ResponsiveDialogDescription>
      </ResponsiveDialogHeader>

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

      <RefusedSaveAlert problem={serverErrors.problem} />
      <StaleVersionAlert
        noun="life detail"
        problem={serverErrors.problem}
        isLoadingLatest={latest.isLoading}
        onLoadLatest={() => void handleLoadLatest()}
      />
      <LatestLoadedNote noun="life detail" changed={latest.changed} labels={FIELD_LABELS} />

      <ResponsiveDialogFooter>
        <ResponsiveDialogClose>Cancel</ResponsiveDialogClose>
        <Button type="submit" isPending={save.isPending} isDisabled={latest.isLoading}>
          Save life detail
        </Button>
      </ResponsiveDialogFooter>
    </form>
  )
}
