import type { ModelProviderDtoKindEnumKey } from '@/api/generated/models/types/model-provider-dto'

export const KIND_LABELS: Record<ModelProviderDtoKindEnumKey, string> = {
  Anthropic: 'Anthropic',
  OpenAiCompatible: 'OpenAI-compatible',
  Bedrock: 'AWS Bedrock',
}
