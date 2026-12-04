import { describe, expect, test } from 'vitest'

import { excerptOf } from './excerpt'

describe('the excerpt of a life detail', () => {
  test('a short life detail stays as it is', () => {
    expect(excerptOf('I work as a nurse at Mercy Hospital.')).toBe('I work as a nurse at Mercy Hospital.')
  })

  test('a long life detail ends at a word and shows the cut', () => {
    expect(excerptOf('I work as a nurse at Mercy Hospital on the night shift, three nights a week.')).toBe(
      'I work as a nurse at Mercy Hospital on…',
    )
  })

  test('a word that ends at the limit stays whole', () => {
    expect(excerptOf(`${'word '.repeat(7)}words and more`)).toBe(`${'word '.repeat(7)}words…`)
  })

  test('words with no space keep the first 40 characters', () => {
    expect(excerptOf('W'.repeat(500))).toBe(`${'W'.repeat(40)}…`)
  })

  test('a character outside the first plane counts once and is not cut in two', () => {
    expect(excerptOf('\u{1F642}'.repeat(41))).toBe(`${'\u{1F642}'.repeat(40)}…`)
  })
})
