// docs/frontend/code-style.md, "Lint exceptions": a comment does not change the lint. Oxlint has no noInlineConfig
// option, and a disable comment also turns off a plugin rule that would report it, so this script reads the comments
// of each file that `pnpm lint` reads and fails on each lint directive.
import { globSync, readFileSync } from 'node:fs'
import { join, relative } from 'node:path'

import ts from 'typescript'

import { samplesOf } from './skill-samples.mjs'

const frontend = join(import.meta.dirname, '..')
const repo = join(frontend, '..')

export const inlineConfigMessage = 'A comment does not change the lint here. Correct the cause. If a file must break a rule, turn the rule off for that file in the overrides of its config, frontend/.oxlintrc.json or frontend/lint/recipes.oxlintrc.json, with a comment that gives the reason.'

const lineDirective = /^\s*(?:eslint|oxlint)(?:-[a-z-]+)?(?:\s|$)/
const blockDirective = /^\s*(?:(?:eslint|oxlint)(?:-[a-z-]+)?|globals?|exported)(?:\s|$)/

/** The lint directive comments of a TypeScript or JavaScript text, each with its line. */
export function directivesIn(text, fileName = 'file.tsx') {
  const source = ts.createSourceFile(fileName, text, ts.ScriptTarget.Latest, true, fileName.endsWith('x') ? ts.ScriptKind.TSX : ts.ScriptKind.TS)
  const seen = new Set()
  const found = []
  const read = (ranges) => {
    for (const range of ranges ?? []) {
      if (seen.has(range.pos))
        continue
      seen.add(range.pos)
      const isLine = range.kind === ts.SyntaxKind.SingleLineCommentTrivia
      const body = text.slice(range.pos + 2, isLine ? range.end : range.end - 2)
      if ((isLine ? lineDirective : blockDirective).test(body))
        found.push({ line: source.getLineAndCharacterOfPosition(range.pos).line + 1, comment: text.slice(range.pos, range.end) })
    }
  }
  const visit = (node) => {
    read(ts.getLeadingCommentRanges(text, node.pos))
    read(ts.getTrailingCommentRanges(text, node.end))
    if (node.kind === ts.SyntaxKind.JsxText)
      return
    for (const child of node.getChildren(source))
      visit(child)
  }
  visit(source)
  return found.toSorted((a, b) => a.line - b.line)
}

const scriptFiles = '**/*.{ts,tsx,js,jsx,mjs,cjs,mts,cts}'

/** Each problem as a line `path:line: message`, for the files that `pnpm lint` reads. */
export function inlineConfigProblems() {
  const problems = []
  const report = (path, line, comment) => problems.push(`${relative(repo, path)}:${line}: ${comment}\n  ${inlineConfigMessage}`)
  const frontendFiles = globSync(scriptFiles, {
    cwd: frontend,
    exclude: ['node_modules/**', 'dist/**', 'dist-*/**', 'src/api/generated/**', 'src/api/generated-v[0-9]/**', 'src/api/generated-v[0-9][0-9]/**', 'src/routeTree.gen.ts', 'lint/anti-slop/rules/**', 'lint/anti-slop/shared/**', 'test-results/**', 'playwright-report/**'],
  })
  for (const file of frontendFiles.map((name) => join(frontend, name))) {
    for (const { line, comment } of directivesIn(readFileSync(file, 'utf8'), file))
      report(file, line, comment)
  }
  const skills = join(repo, '.agents/skills')
  for (const file of globSync(scriptFiles, { cwd: skills }).map((name) => join(skills, name))) {
    for (const { line, comment } of directivesIn(readFileSync(file, 'utf8'), file))
      report(file, line, comment)
  }
  for (const file of globSync('**/*.md', { cwd: skills }).map((name) => join(skills, name))) {
    for (const sample of samplesOf(readFileSync(file, 'utf8'))) {
      for (const { line, comment } of directivesIn(sample.code, `sample.${sample.extension}`))
        report(file, sample.line + line - 1, comment)
    }
  }
  return problems
}

if (import.meta.main) {
  const problems = inlineConfigProblems()
  for (const problem of problems)
    console.error(problem)
  process.exitCode = problems.length === 0 ? 0 : 1
}
