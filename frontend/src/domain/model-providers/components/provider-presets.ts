import type { ModelProviderDtoKindEnumKey } from '@/api/generated/models/types/model-provider-dto'

export type ProviderPresetId = 'openai' | 'anthropic' | 'bedrock' | 'litellm' | 'ollama' | 'lmstudio' | 'custom'

export interface ProviderPreset {
  label: string
  kind: ModelProviderDtoKindEnumKey
  baseUrl: string
  urlPlaceholder: string
  urlHint: string
  keyHint: string
}

const KEY_IS_ENCRYPTED = 'The server encrypts each key, and no page shows it again.'

// A local server on the same machine as a container is not at localhost: there, localhost is the app itself.
const LOCAL_HINT = 'In a container, use the address of the machine that runs it, because localhost is the app itself.'

export const DEFAULT_BEDROCK_REGION = 'us-east-1'

export function bedrockBaseUrl(region: string) {
  const trimmed = region.trim().toLowerCase()
  return trimmed === '' ? '' : `https://bedrock-runtime.${trimmed}.amazonaws.com`
}

/** Each preset fills the fields of the form. The server keeps only the kind, the base URL, and the key. */
export const PROVIDER_PRESETS: Record<ProviderPresetId, ProviderPreset> = {
  openai: {
    label: 'OpenAI',
    kind: 'OpenAiCompatible',
    baseUrl: 'https://api.openai.com/v1',
    urlPlaceholder: 'https://api.openai.com/v1',
    urlHint: 'The address that comes before /models.',
    keyHint: `An API key of the OpenAI platform. ${KEY_IS_ENCRYPTED}`,
  },
  anthropic: {
    label: 'Anthropic',
    kind: 'Anthropic',
    baseUrl: '',
    urlPlaceholder: 'https://api.anthropic.com',
    urlHint: 'Leave this blank to use the address of Anthropic.',
    keyHint: KEY_IS_ENCRYPTED,
  },
  bedrock: {
    label: 'AWS Bedrock',
    kind: 'Bedrock',
    baseUrl: bedrockBaseUrl(DEFAULT_BEDROCK_REGION),
    urlPlaceholder: bedrockBaseUrl(DEFAULT_BEDROCK_REGION),
    urlHint: 'The region fills this in. Change it only for a private endpoint of your network.',
    keyHint: `A long-term Bedrock API key of the region. A short-term key stops working within 12 hours. ${KEY_IS_ENCRYPTED}`,
  },
  litellm: {
    label: 'LiteLLM',
    kind: 'OpenAiCompatible',
    baseUrl: 'http://localhost:4000/v1',
    urlPlaceholder: 'http://localhost:4000/v1',
    urlHint: `The address of the LiteLLM proxy, with /v1. ${LOCAL_HINT}`,
    keyHint: `The master key or a virtual key of the proxy. ${KEY_IS_ENCRYPTED}`,
  },
  ollama: {
    label: 'Ollama',
    kind: 'OpenAiCompatible',
    baseUrl: 'http://localhost:11434/v1',
    urlPlaceholder: 'http://localhost:11434/v1',
    urlHint: `The address of Ollama, with /v1. ${LOCAL_HINT}`,
    keyHint: 'Ollama takes no key, so leave this blank.',
  },
  lmstudio: {
    label: 'LM Studio',
    kind: 'OpenAiCompatible',
    baseUrl: 'http://localhost:1234/v1',
    urlPlaceholder: 'http://localhost:1234/v1',
    urlHint: `The address of the LM Studio server, with /v1. ${LOCAL_HINT}`,
    keyHint: `LM Studio takes no key unless you turned on its authentication. ${KEY_IS_ENCRYPTED}`,
  },
  custom: {
    label: 'Other OpenAI-compatible server',
    kind: 'OpenAiCompatible',
    baseUrl: '',
    urlPlaceholder: 'http://localhost:8080/v1',
    urlHint: 'The address that comes before /models.',
    keyHint: `A local server can work with no key. ${KEY_IS_ENCRYPTED}`,
  },
}

export const PROVIDER_PRESET_IDS = Object.keys(PROVIDER_PRESETS) as ProviderPresetId[]

export function isProviderPresetId(key: unknown): key is ProviderPresetId {
  return typeof key === 'string' && key in PROVIDER_PRESETS
}
