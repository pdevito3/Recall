import { describe, expect, it } from 'vitest'
import { directivesIn, inlineConfigProblems } from './inline-config.mjs'

describe('lint/inline-config.mjs', () => {
  it.each([
    '/* eslint-disable */',
    '/* oxlint-disable */',
    '/* oxlint-disable recall/no-then */',
    '// oxlint-disable-next-line react/exhaustive-deps -- runs once',
    '// eslint-disable-next-line react-hooks/set-state-in-effect',
    '/* eslint react/set-state-in-effect: 0 */',
    '/* eslint-env browser */',
    '/* global grecaptcha */',
    '/* oxlint-enable */',
  ])('finds %s', (comment) => {
    expect(directivesIn(`${comment}\nexport const a = 1\n`)).toEqual([{ line: 1, comment }])
  })

  it('finds a directive at the end of a line, in JSX, and at the end of the file', () => {
    const code = "export const a = 1 // oxlint-disable-line\nexport const B = () => (\n  <div>\n    {/* oxlint-disable-next-line */}\n    <span />\n  </div>\n)\n/* eslint-enable */\n"

    expect(directivesIn(code).map(({ line }) => line)).toEqual([1, 4, 8])
  })

  it('skips prose and a directive inside a string', () => {
    const code = "// ESLint and oxlint read this file.\n// The global store holds nothing.\nexport const a = '// oxlint-disable-next-line'\nexport const b = `/* eslint-disable */`\n"

    expect(directivesIn(code)).toEqual([])
  })

  it('finds no directive in the files that pnpm lint reads', () => {
    expect(inlineConfigProblems()).toEqual([])
  })
})
