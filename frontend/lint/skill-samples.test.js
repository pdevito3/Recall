import { mkdtempSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { afterAll, describe, expect, it } from 'vitest'
import { lintSamples, samplesOf } from './skill-samples.mjs'

const folder = mkdtempSync(join(tmpdir(), 'recall-skill-md-'))
afterAll(() => rmSync(folder, { recursive: true, force: true }))

const skill = [
  '# A skill',
  '',
  '```tsx',
  'export const label = (a: boolean, b: boolean) => (a ? 1 : b ? 2 : 3)',
  'export const load = (p: Promise<number>) => p.then((n) => n + 1)',
  '```',
  '',
  '<!-- oxlint-skip -->',
  '```tsx',
  '<A />',
  '<B />',
  '```',
  '',
  '```ts',
  "export const canRead = (user: { permissions: string[] }) => user.permissions.includes('read_users')",
  '```',
  '',
  '```bash',
  'pnpm lint',
  '```',
].join('\n')

describe('the samples of the skills', () => {
  it('takes each ts and tsx block that has no skip mark, at the line of its code', () => {
    expect(samplesOf(skill).map(({ line, extension }) => [line, extension])).toEqual([[4, 'tsx'], [15, 'ts']])
  })

  it('takes a block with no closing fence to the end of the file', () => {
    expect(samplesOf('a\n```ts\nconst a = 1\n')).toEqual([{ line: 3, extension: 'ts', code: 'const a = 1\n' }])
  })

  it('reports each problem at its line in the Markdown', () => {
    const file = join(folder, 'SKILL.md')
    writeFileSync(file, skill)
    const problems = lintSamples([file]).map((problem) => problem.replace(/^.*SKILL\.md:/, '').replace(/: [^:]*$/, ''))
    expect(problems.toSorted()).toEqual(['15:61: server-state(no-permission-check)', '4:51: eslint(no-nested-ternary)', '5:45: recall(no-then)'].toSorted())
  })
})
