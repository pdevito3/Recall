import * as z from 'zod'

import type { LifeDetailDto } from '@/api/generated/models/types/life-detail-dto'
import { lifeDetailForCreationDtoSchema } from '@/api/generated/models/zod/life-detail-for-creation-dto'
import { lifeDetailForUpdateDtoSchema } from '@/api/generated/models/zod/life-detail-for-update-dto'
import { lifeDetailProposalAcceptDtoSchema } from '@/api/generated/models/zod/life-detail-proposal-accept-dto'
import { lifeDetailUpdateForCreationDtoSchema } from '@/api/generated/models/zod/life-detail-update-for-creation-dto'
import { maxLengthOf } from '@/lib/api-contract'

export const textMaxLength = maxLengthOf(lifeDetailForCreationDtoSchema.shape.text)
export const acceptedTextMaxLength = maxLengthOf(lifeDetailProposalAcceptDtoSchema.shape.text.unwrap().unwrap())
export const wordsMaxLength = maxLengthOf(lifeDetailUpdateForCreationDtoSchema.shape.words)

export const LIFE_DETAIL_FIELDS = ['text'] as const
export const UPDATE_FIELDS = ['words'] as const

const fits = (limit: number) => (text: string) => [...text.trim()].length <= limit
const hasWords = (text: string) => text.trim().length > 0

const lifeDetailText = (limit: number) =>
  z.string().refine(hasWords, 'Please write the life detail.').refine(fits(limit), `Use ${limit} characters or fewer.`)

export const lifeDetailSchema = z.object({
  text: lifeDetailText(textMaxLength),
  version: lifeDetailForUpdateDtoSchema.shape.version,
})

export type LifeDetailFormValues = z.infer<typeof lifeDetailSchema>

export const EMPTY_LIFE_DETAIL: LifeDetailFormValues = { text: '', version: 0 }

export const valuesOf = (detail: LifeDetailDto): LifeDetailFormValues => ({ text: detail.text, version: detail.version })

/** The words of an Add or a Change, as the User edits them before the accept (LD-13). */
export const acceptSchema = z.object({ text: lifeDetailText(acceptedTextMaxLength) })

export type AcceptFormValues = z.infer<typeof acceptSchema>

/** The words of an update (LD-5). */
export const updateSchema = z.object({
  words: z
    .string()
    .refine(hasWords, 'Please say or type what changed.')
    .refine(fits(wordsMaxLength), `Use ${wordsMaxLength} characters or fewer.`),
})

export type UpdateFormValues = z.infer<typeof updateSchema>
