import { spawnSync } from 'node:child_process'
import { mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join, relative } from 'node:path'

const frontend = join(import.meta.dirname, '..')
const repo = join(frontend, '..')

export const sampleRules = {
  'typescript/consistent-type-definitions': ['error', 'interface'],
  'no-nested-ternary': 'error',
  'recall/code-style': 'error',
  'recall/no-then': 'error',
  'recall/no-words-from-code': 'error',
  'server-state/no-permission-check': 'error',
  'server-state/dto-types': 'error',
}

const fence = /^\s*```(ts|tsx|typescript)\s*$/

export function samplesOf(text) {
  const lines = text.split('\n')
  const samples = []
  for (let at = 0; at < lines.length; at++) {
    const open = fence.exec(lines[at])
    if (!open)
      continue
    const close = lines.findIndex((line, index) => index > at && /^\s*```\s*$/.test(line))
    const end = close === -1 ? lines.length : close
    const isSkipped = at > 0 && lines[at - 1].trim() === '<!-- oxlint-skip -->'
    if (!isSkipped)
      samples.push({ line: at + 2, extension: open[1] === 'tsx' ? 'tsx' : 'ts', code: lines.slice(at + 1, end).join('\n') })
    at = end
  }
  return samples
}

const markdownFilesIn = (folder) => readdirSync(folder, { recursive: true }).filter((name) => name.endsWith('.md')).map((name) => join(folder, name))

export function lintSamples(files) {
  const root = mkdtempSync(join(tmpdir(), 'recall-skill-samples-'))
  try {
    const sources = []
    for (const file of files) {
      for (const sample of samplesOf(readFileSync(file, 'utf8'))) {
        const name = `sample-${sources.length}.${sample.extension}`
        mkdirSync(join(root, 'src'), { recursive: true })
        writeFileSync(join(root, 'src', name), `${sample.code}\n`)
        sources.push({ name, file, line: sample.line })
      }
    }
    if (sources.length === 0)
      return []
    writeFileSync(join(root, '.oxlintrc.json'), JSON.stringify({
      plugins: ['eslint', 'typescript', 'react'],
      jsPlugins: [join(frontend, 'lint/recall.js'), join(frontend, 'lint/server-state.js')],
      categories: { correctness: 'off' },
      rules: sampleRules,
    }))
    const run = spawnSync(join(frontend, 'node_modules/.bin/oxlint'), ['--format', 'json', 'src'], { cwd: root, encoding: 'utf8' })
    if (run.status > 1 || !run.stdout)
      throw new Error(run.stdout + run.stderr)
    return JSON.parse(run.stdout).diagnostics.map((diagnostic) => {
      const source = sources.find(({ name }) => diagnostic.filename.split('/').pop() === name)
      const { line, column } = diagnostic.labels[0].span
      return `${relative(repo, source.file)}:${source.line + line - 1}:${column}: ${diagnostic.code ?? 'parse'}: ${diagnostic.message}`
    })
  } finally {
    rmSync(root, { recursive: true, force: true })
  }
}

if (import.meta.main) {
  const problems = lintSamples(markdownFilesIn(join(repo, '.agents/skills')))
  for (const problem of problems)
    console.error(problem)
  process.exitCode = problems.length === 0 ? 0 : 1
}
