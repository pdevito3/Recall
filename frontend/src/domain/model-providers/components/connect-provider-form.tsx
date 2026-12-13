import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm, useWatch } from 'react-hook-form'

import type { ModelProviderForCreationDto } from '@/api/generated/models/types/model-provider-for-creation-dto'
import { modelProviderForCreationDtoSchema } from '@/api/generated/models/zod/model-provider-for-creation-dto'
import { RefusedSaveAlert } from '@/components/refused-save-alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select'
import { useServerErrors } from '@/hooks/use-server-errors'

import { useAddModelProvider } from '../apis/model-providers'
import {
  DEFAULT_BEDROCK_REGION,
  PROVIDER_PRESETS,
  PROVIDER_PRESET_IDS,
  type ProviderPresetId,
  bedrockBaseUrl,
  isProviderPresetId,
} from './provider-presets'

const FIELDS = ['kind', 'name', 'baseUrl', 'apiKey'] as const

const FIRST_PRESET: ProviderPresetId = 'anthropic'

function valuesOf(presetId: ProviderPresetId): ModelProviderForCreationDto {
  const preset = PROVIDER_PRESETS[presetId]
  return { kind: preset.kind, name: preset.label, baseUrl: preset.baseUrl, apiKey: '' }
}

function FieldMessage({ id, message }: { id: string; message?: string }) {
  if (!message) return null
  return (
    <p id={id} className="text-sm text-destructive">
      {message}
    </p>
  )
}

export function ConnectProviderForm() {
  const add = useAddModelProvider()
  const [presetId, setPresetId] = useState<ProviderPresetId>(FIRST_PRESET)
  const [region, setRegion] = useState(DEFAULT_BEDROCK_REGION)
  const form = useForm<ModelProviderForCreationDto>({
    resolver: zodResolver(modelProviderForCreationDtoSchema),
    defaultValues: valuesOf(FIRST_PRESET),
  })
  const serverErrors = useServerErrors(form, FIELDS)
  const name = useWatch({ control: form.control, name: 'name' })
  const { errors } = form.formState
  const preset = PROVIDER_PRESETS[presetId]

  // A name that a person typed stays. A name that a preset filled in follows the next preset.
  const choosePreset = (next: ProviderPresetId) => {
    const typedName = name.trim() !== '' && name !== preset.label ? name : null
    form.reset({ ...valuesOf(next), name: typedName ?? PROVIDER_PRESETS[next].label, apiKey: form.getValues('apiKey') })
    setRegion(DEFAULT_BEDROCK_REGION)
    setPresetId(next)
    serverErrors.clear()
  }

  const chooseRegion = (next: string) => {
    setRegion(next)
    form.setValue('baseUrl', bedrockBaseUrl(next))
  }

  const handleSubmit = form.handleSubmit((values) => {
    serverErrors.clear()
    add.mutate(values, {
      onSuccess: () => {
        form.reset(valuesOf(presetId))
        setRegion(DEFAULT_BEDROCK_REGION)
      },
      onError: serverErrors.show,
    })
  })

  return (
    <form onSubmit={(event) => void handleSubmit(event)} noValidate className="flex flex-col gap-4">
      <Select
        value={presetId}
        onChange={(key) => {
          if (isProviderPresetId(key)) choosePreset(key)
        }}
        className="flex w-full flex-col gap-2"
      >
        <Label>Service</Label>
        <SelectTrigger className="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          {PROVIDER_PRESET_IDS.map((id) => (
            <SelectItem key={id} id={id}>
              {PROVIDER_PRESETS[id].label}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      <div className="flex flex-col gap-2">
        <Label htmlFor="provider-name">Name</Label>
        <Input
          id="provider-name"
          aria-invalid={Boolean(errors.name)}
          aria-describedby={errors.name ? 'provider-name-error' : undefined}
          {...form.register('name')}
        />
        <FieldMessage id="provider-name-error" message={errors.name?.message} />
      </div>

      {preset.kind === 'Bedrock' && (
        <div className="flex flex-col gap-2">
          <Label htmlFor="provider-region">Region</Label>
          <Input
            id="provider-region"
            autoComplete="off"
            spellCheck={false}
            aria-describedby="provider-region-hint"
            placeholder={DEFAULT_BEDROCK_REGION}
            value={region}
            onChange={(event) => chooseRegion(event.target.value)}
          />
          <p id="provider-region-hint" className="text-sm text-muted-foreground">
            The AWS Region of the models, such as us-east-1 or eu-west-1.
          </p>
        </div>
      )}

      <div className="flex flex-col gap-2">
        <Label htmlFor="provider-base-url">Base URL</Label>
        <Input
          id="provider-base-url"
          type="url"
          aria-invalid={Boolean(errors.baseUrl)}
          aria-describedby="provider-base-url-hint"
          placeholder={preset.urlPlaceholder}
          {...form.register('baseUrl')}
        />
        <p id="provider-base-url-hint" className="text-sm text-muted-foreground">
          {preset.urlHint}
        </p>
        <FieldMessage id="provider-base-url-error" message={errors.baseUrl?.message} />
      </div>

      <div className="flex flex-col gap-2">
        <Label htmlFor="provider-api-key">API key</Label>
        <Input
          id="provider-api-key"
          type="password"
          autoComplete="new-password"
          data-1p-ignore
          data-lpignore="true"
          aria-invalid={Boolean(errors.apiKey)}
          aria-describedby="provider-api-key-hint"
          {...form.register('apiKey')}
        />
        <p id="provider-api-key-hint" className="text-sm text-muted-foreground">
          {preset.keyHint}
        </p>
        <FieldMessage id="provider-api-key-error" message={errors.apiKey?.message} />
      </div>

      <RefusedSaveAlert problem={serverErrors.problem} />

      <div>
        <Button type="submit" isPending={add.isPending}>
          Connect
        </Button>
      </div>
    </form>
  )
}
