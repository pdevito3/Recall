import { describe, expect, test } from 'vitest'
import type { ZodType } from 'zod'

import { acceptSchema, lifeDetailSchema, updateSchema } from './life-detail-form-schema'

const messagesOf = (schema: ZodType, value: unknown) => {
  const result = schema.safeParse(value)
  return result.success ? [] : result.error.issues.map((issue) => issue.message)
}

describe('the limits of the life detail forms', () => {
  test('@LD-4 takes a life detail of 500 characters, counts an emoji as one, and does not count the spaces that the Server trims', () => {
    // Arrange, Act, and Assert
    expect(messagesOf(lifeDetailSchema, { text: ` ${'😀'.repeat(500)} `, version: 1 })).toEqual([])
    expect(messagesOf(lifeDetailSchema, { text: 'a'.repeat(501), version: 1 })).toEqual(['Use 500 characters or fewer.'])
    expect(messagesOf(lifeDetailSchema, { text: '   ', version: 1 })).toEqual(['Please write the life detail.'])
  })

  test('@LD-13 takes edited words of an accept up to the same 500 characters', () => {
    // Arrange, Act, and Assert
    expect(messagesOf(acceptSchema, { text: 'a'.repeat(500) })).toEqual([])
    expect(messagesOf(acceptSchema, { text: 'a'.repeat(501) })).toEqual(['Use 500 characters or fewer.'])
    expect(messagesOf(acceptSchema, { text: '' })).toEqual(['Please write the life detail.'])
  })

  test('@LD-5 takes an update of 4000 characters, and asks for words when it is blank', () => {
    // Arrange, Act, and Assert
    expect(messagesOf(updateSchema, { words: 'a'.repeat(4000) })).toEqual([])
    expect(messagesOf(updateSchema, { words: 'a'.repeat(4001) })).toEqual(['Use 4000 characters or fewer.'])
    expect(messagesOf(updateSchema, { words: ' ' })).toEqual(['Please say or type what changed.'])
  })
})
