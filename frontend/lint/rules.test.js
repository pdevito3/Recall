import { spawnSync } from 'node:child_process'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { afterAll, beforeAll, describe, expect, it } from 'vitest'
import { builderImportMessage, cssSelectorMessage, locatorWaitMessage, selectorMessages, taskSelectorMessage, testOnlyMessage, toastCountMessage } from './playwright.js'
import { autoFocusRules, barrelRules, browserZoneRules, codeStyleRules, codeToWordsRules, contractRules, dateStringRules, kebabCaseMessage, loginPageRules, queryKitTextRules, searchParamRules, tableLabelRules, testTodayRules, thenRules, typeScriptFileMessage, variantImportRules, variantRules, wayOutRules } from './recall.js'
import { dtoTypeRules, fetchInEffectRules, generatedClientRules, permissionCheckRules, removeQueriesRules } from './server-state.js'
import { recipeRules } from './verify-recipes.js'

const frontend = join(import.meta.dirname, '..')

// Oxlint lints only files on disk, and each run loads the JS plugins, which takes about a second.
const cases = []
let diagnostics
const addCase = (code, path, config = 'app') => {
  const index = cases.push({ code, path, config }) - 1
  return () => diagnostics[index]
}
const messagesOf = (read) => read().map((diagnostic) => diagnostic.message)

// Oxlint reads options only from the root config, so the root of the run holds them.
const appConfig = JSON.parse(readFileSync(join(frontend, '.oxlintrc.json'), 'utf8').replace(/^\s*\/\/.*$/gm, ''))
const recipesConfig = JSON.parse(readFileSync(join(frontend, 'lint/recipes.oxlintrc.json'), 'utf8'))
const serverStateConfig = (path) => ({
  categories: { correctness: 'off' },
  jsPlugins: ['./lint/server-state.js'],
  rules: {
    'server-state/no-copied-state': 'error',
    'server-state/query-key-has-inputs': 'error',
    ...(path.endsWith('.keys.ts') && { 'server-state/key-has-each-param': 'error' }),
  },
})

const root = mkdtempSync(join(tmpdir(), 'recall-lint-'))
beforeAll(() => {
  cases.forEach(({ code, path, config }, index) => {
    const folder = join(root, String(index))
    mkdirSync(dirname(join(folder, path)), { recursive: true })
    writeFileSync(join(folder, path), code)
    symlinkSync(join(frontend, 'lint'), join(folder, 'lint'))
    if (config === 'app')
      writeFileSync(join(folder, '.oxlintrc.json'), JSON.stringify({ ...appConfig, options: undefined }))
    else if (config === 'recipes')
      writeFileSync(join(folder, '.oxlintrc.json'), JSON.stringify({ ...recipesConfig, jsPlugins: ['./lint/verify-recipes.js'], options: undefined }))
    else
      writeFileSync(join(folder, '.oxlintrc.json'), JSON.stringify(serverStateConfig(path)))
  })
  writeFileSync(join(root, '.oxlintrc.json'), JSON.stringify({ options: appConfig.options, categories: { correctness: 'off' } }))
  const run = spawnSync(join(frontend, 'node_modules/.bin/oxlint'), ['--format', 'json', '--ignore-pattern', '*/lint/**', '.'], { cwd: root, encoding: 'utf8' })
  if (run.status > 1)
    throw new Error(run.stdout + run.stderr)
  diagnostics = cases.map(() => [])
  for (const diagnostic of JSON.parse(run.stdout).diagnostics.toSorted((a, b) => a.labels[0].span.offset - b.labels[0].span.offset))
    diagnostics[Number(diagnostic.filename.split('/')[0])].push({ rule: (diagnostic.code ?? 'unused-disable-directive').replace(/^[\w-]+\((.*)\)$/, '$1'), message: diagnostic.message })
})
afterAll(() => rmSync(root, { recursive: true, force: true }))

describe('playwright/no-selector-string', () => {
  const app = selectorMessages.app
  it.each([
    ['page.click(\'#save\')', 'tests/support/fixtures.ts', [app]],
    ['page.fill(\'#name\', \'Ada\')', 'tests/features/a/a.tasks.ts', [app]],
    ['frame.$(\'#save\')', 'tests/features/a/a.tasks.ts', [app]],
    ['page.waitForSelector(\'#save\')', 'tests/features/a/a.tasks.ts', [app]],
    ['page.click(\'#save\')', 'e2e/support/login.ts', [selectorMessages.stack]],
    ['save.click()', 'tests/features/a/a.tasks.ts', []],
    ['save.click({ force: true })', 'tests/features/a/a.tasks.ts', []],
    ['name.fill(\'Ada\')', 'tests/features/a/a.tasks.ts', []],
    ['name.fill(\'Ada\', { timeout: 1000 })', 'tests/features/a/a.tasks.ts', []],
    ['page.mouse.click(5, 5)', 'tests/features/a/a.tasks.ts', []],
    ['page.keyboard.press(\'Enter\')', 'tests/features/a/a.tasks.ts', []],
  ].map(([call, path, expected]) => [call, path, addCase(`export const act = () => ${call}\n`, path), expected]))('reads %s in %s', (_, __, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })
})

describe('the rules of a test file', () => {
  it.each([
    ['test.only(\'a\', () => {})', 'tests/features/a/a.spec.ts', 'no-test-only', testOnlyMessage],
    ['test.describe.only(\'a\', () => {})', 'e2e/a.spec.ts', 'no-test-only', testOnlyMessage],
    ['rows.nth(2)', 'tests/features/a/a.locators.ts', 'no-position'],
    ['rows.first()', 'tests/features/a/a.locators.ts', 'no-position'],
    ['page.waitForTimeout(100)', 'tests/features/a/a.tasks.ts', 'no-wait-for-timeout'],
    ['page.getByRole(\'button\')', 'tests/features/a/a.spec.ts', 'spec-no-locator'],
    ['page.waitForResponse(\'**/api\')', 'tests/features/a/a.spec.ts', 'spec-no-wait'],
    ['setTimeout(done, 100)', 'tests/features/a/a.spec.ts', 'spec-no-timer'],
  ].map(([code, path, rule, message]) => [code, path, rule, addCase(`${code}\n`, path), message]))('reports %s in %s with %s', (_, __, rule, read, message) => {
    expect(read().map((d) => d.rule)).toEqual([rule])
    if (message)
      expect(messagesOf(read)).toEqual([message])
  })

  const spec = addCase("import { expect, test } from '@playwright/test'\nimport { Link } from 'react-aria-components'\nexport { expect, test, Link }\n", 'tests/features/a/a.spec.ts')
  const locators = addCase("import { expect, test } from '@playwright/test'\nexport const at = (page) => page.getByRole('button')\nexport { expect, test }\n", 'tests/features/a/a.locators.ts')

  it('takes test and expect from the fixtures, and still refuses a Link, in a spec', () => {
    expect(spec().map((d) => d.rule)).toEqual(['spec-no-playwright-test', 'spec-no-playwright-test', 'no-restricted-imports'])
  })

  it('lets a locators file find an element and import from @playwright/test', () => {
    expect(locators()).toEqual([])
  })

  it.each([
    "import * as pw from '@playwright/test'\nexport const a = pw",
    "export { expect } from '@playwright/test'",
    "export * from '@playwright/test'",
  ].map((code) => [code, addCase(`${code}\n`, 'tests/features/a/a.spec.ts')]))('refuses %j in a spec', (_, read) => {
    expect(read().map((d) => d.rule)).toEqual(['spec-no-playwright-test'])
  })
})

describe('the rules of the app', () => {
  it.each([
    'export const a = (_b) => 1',
    'const [_a, b] = [1, 2]\nexport { b }',
    'const _x = 1\nexport {}',
    'export const f = <_U,>() => 1',
  ].map((code) => [code, addCase(`${code}\n`, 'src/lib/probe.ts')]))('reports the unused name in %j', (_, read) => {
    expect(read().map((d) => d.rule)).toEqual(['no-unused-vars'])
  })

  const unusedDisable = addCase('// eslint-disable-next-line @typescript-eslint/no-explicit-any\nexport const a = 1\n', 'src/lib/probe.ts')
  it('reports a disable comment that disables nothing', () => {
    expect(unusedDisable().map((d) => d.rule)).toEqual(['unused-disable-directive'])
  })

  const route = addCase("import { createFileRoute } from '@tanstack/react-router'\nexport const Route = createFileRoute('/a')({ component: Page })\nfunction Page() { return null }\nexport const loadThing = () => 1\n", 'src/routes/a.tsx')
  it('lets a route file export Route next to its component, and refuses another export', () => {
    expect(route().map((d) => d.rule)).toEqual(['only-export-components'])
    expect(messagesOf(route)[0]).toMatch(/share constants or functions/)
  })
})

describe('recall/import-order', () => {
  it.each([
    ["import { a } from './a'\nimport { useState } from 'react'", ['import-order']],
    ["import { a } from './a'\nimport { b } from '@/lib/b'", ['import-order']],
    ["import { b } from '@/lib/b'\nimport { useState } from 'react'", ['import-order']],
    ["import { useState } from 'react'\nimport { join } from 'node:path'", ['import-order']],
    ["import { join } from 'node:path'\nimport { useState } from 'react'\nimport { b } from '@/lib/b'\nimport { c } from '@tests/c'\nimport { a } from '../a'\nimport { d } from './d'", []],
    ["import { a } from './a'\nimport 'react-day-picker/style.css'\nimport { b } from './b'", []],
  ].map(([imports, expected]) => [imports, addCase(imports, 'src/lib/probe.ts'), expected]))('reads %j', (_, read, expected) => {
    expect(read().map((d) => d.rule).filter((rule) => rule === 'import-order')).toEqual(expected)
  })
})

const serverState = (read) => read().map((d) => `${d.rule}: ${d.message.split(',')[0]}`)
const serverStateCase = (code, path = 'src/domain/records/record.tsx') => addCase(code, path, 'server-state')

describe('server-state/no-copied-state', () => {
  const props = [
    serverStateCase('function Name(props) { const [name] = useState(props.record.name) }'),
    serverStateCase("function Name({ record }) { const [name] = useState(record?.name ?? '') }"),
  ]
  it('reports state that copies a prop', () => {
    expect(serverState(props[0])).toEqual(['no-copied-state: This state copies the prop `props`'])
    expect(serverState(props[1])).toEqual(['no-copied-state: This state copies the prop `record`'])
  })

  const localConst = serverStateCase('function Name({ id }) { const { data } = useRecord(id); const record = data!; const [name] = useState(record.name) }')
  it('reports state that copies a query result, also through a local const', () => {
    expect(serverState(localConst)).toEqual(['no-copied-state: This state copies the result of `useRecord`'])
  })

  const firstValues = serverStateCase(`function Name({ defaultOpen, initialText, props, value }) {
      const [open] = useState(defaultOpen)
      const [text] = useState(props.initialText ?? initialText)
      const [date] = useState(() => parseDate(value))
      const [count] = useState(0)
      const [shown] = useState(count)
    }`)
  it('takes a prop that names a first value, a calculated first value, and the value of other state', () => {
    expect(serverState(firstValues)).toEqual([])
  })

  const synced = serverStateCase(`function Search({ search }) {
      const [shown, setShown] = useState(search)
      if (search !== shown) setShown(search)
    }`)
  const inEffect = serverStateCase(`function Search({ search }) {
      const [shown, setShown] = useState(search)
      useEffect(() => { setShown(search) }, [search])
    }`)
  it('takes state that the render sets again from its source, and reports state that an effect sets again', () => {
    expect(serverState(synced)).toEqual([])
    expect(serverState(inEffect)).toEqual(['no-copied-state: This state copies the prop `search`'])
  })

  const localFirstValue = serverStateCase("function Name({ id }) { const { data } = useRecord(id); const initialName = data?.name ?? ''; const [name] = useState(initialName) }")
  it('takes a first-value name only from a prop, not from a local copy of a query result', () => {
    expect(serverState(localFirstValue)).toEqual(['no-copied-state: This state copies the result of `useRecord`'])
  })

  it.each([
    ['function A1(props) { const [name] = useState(props.record.name) }', 'the prop `props`'],
    ['function A2({ name }) { const [n] = useState(name) }', 'the prop `name`'],
    ["function A3({ id }) { const { data } = useRoomQ(id); const [n] = useState(data?.name ?? '') }", 'the result of `useRoomQ`'],
    ['function A4({ name }) { const copy = name; const [n] = useState(() => copy) }', 'the prop `name`'],
    ['function A5({ name }) { const [n, setN] = useState(name); useEffect(() => setN(name), [name]) }', 'the prop `name`'],
    ['function useCopy(value) { const [copy] = useState(value); return copy }', 'the argument `value`'],
    ['function A6({ id }) { const query = useRoomQ(id); const [n] = useState(query.data?.name) }', 'the result of `useRoomQ`'],
    ['function A7({ id }) { const { data: initialRecord } = useRoomQ(id); const [r] = useState(initialRecord) }', 'the result of `useRoomQ`'],
    ['function A8({ id }) { const initialRecord = useRoomQ(id).data; const [r] = useState(initialRecord) }', 'the result of `useRoomQ`'],
  ].map(([code, source]) => [code, serverStateCase(code), source]))('reports the probe %s', (_, read, source) => {
    expect(serverState(read)).toEqual([`no-copied-state: This state copies ${source}`])
  })

  it.each([
    'function B1({ first, last }) { const full = `${first} ${last}`; return full }',
    'function B3({ items }) { const [prevItems, setPrevItems] = useState(items); const [selection, setSelection] = useState(null); if (items !== prevItems) { setPrevItems(items); setSelection(null) } }',
    'function B4({ value }) { const [text, setText] = useState(value); const [prev, setPrev] = useState(value); if (value !== prev) { setPrev(value); setText(value) } }',
    'function B5({ initialCount }) { const [c] = useState(initialCount) }',
    'function B6(props) { const [o] = useState(props.defaultOpen ?? false) }',
    `function useDebouncedValue(value, delay = 300) {
      const [debounced, setDebounced] = useState(value)
      useEffect(() => {
        const timer = setTimeout(() => setDebounced(value), delay)
        return () => clearTimeout(timer)
      }, [value, delay])
      return debounced
    }`,
    'function B7() { const isMobile = useIsMobile(); const [open] = useState(isMobile) }',
    "function B8({ id }) { const q = useQuery({ queryKey: ['x', id], queryFn: () => id }); const [ready] = useState(q.isSuccess) }",
    'function B9({ value }) { const [text, setText] = useState(value); const [prev, setPrev] = useState(value); if (value !== prev) { setPrev(value); setText(value.trim()) } }',
  ].map((code) => [code, serverStateCase(code)]))('takes the probe %s', (_, read) => {
    expect(serverState(read)).toEqual([])
  })

  const advice = [
    serverStateCase("function Name({ id }) { const { data } = useRecord(id); const [name] = useState(data?.name ?? '') }"),
    serverStateCase('function useCopy(value) { const [copy] = useState(value) }'),
    serverStateCase('function Name({ name }) { const [n] = useState(name) }'),
  ]
  it('names the prop only for a prop, and gives the rename advice only for a prop', () => {
    expect(messagesOf(advice[0])[0]).not.toMatch(/prop|initialX/)
    expect(messagesOf(advice[1])[0]).not.toMatch(/prop/)
    expect(messagesOf(advice[2])[0]).toMatch(/name the prop initialX or defaultX/)
  })
})

describe('server-state/query-key-has-inputs', () => {
  it.each([
    ['reports a value that the query function reads and the key does not have', `function useRecords(search, page) {
      return useQuery({ queryKey: RecordKeys.list({ search }), queryFn: ({ signal }) => getRecordList({ query: { search, pageNumber: page }, signal }) })
    }`, ['page']],
    ['takes a key with each value, a key from a local const, client options, and module constants', `const PAGE_SIZE = 10
    function useRecord(id, params, suppressErrorToast) {
      const key = RecordKeys.list(params)
      const detail = queryOptions({ queryKey: RecordKeys.detail(id ?? ''), queryFn: ({ signal }) => getRecord({ path: { id: id! }, signal, options: { suppressErrorToast } }) })
      const list = useQuery({ queryKey: key, queryFn: async ({ signal }) => getRecordList({ query: { search: params.search, pageSize: PAGE_SIZE }, signal }) })
      return { detail, list }
    }`, []],
    ['takes a local that the query function reads when the key has each value it comes from', `function useRecords(params) {
      const search = params.search.trim()
      return useQuery({ queryKey: RecordKeys.list(params), queryFn: () => getRecordList({ query: { search, pageNumber: params.page } }) })
    }`, []],
    ['reports a local that a hook makes from a value in the key', `function useRecords(search) {
      const debounced = useDebouncedValue(search)
      return useQuery({ queryKey: RecordKeys.list({ search }), queryFn: () => getRecordList({ query: { search: debounced } }) })
    }`, ['debounced']],
    ['takes a useMemo or useCallback local that comes only from values in the key', `function useRecords(search, id) {
      const filter = useMemo(() => build(search), [search])
      const load = useCallback(() => getRecord(id), [id])
      return [
        useQuery({ queryKey: RecordKeys.list({ search }), queryFn: () => getRecordList({ query: { filter } }) }),
        useQuery({ queryKey: RecordKeys.detail(id), queryFn: () => load() }),
      ]
    }`, []],
    ['reports a local that refers to itself, and does not overflow the stack', `function useRecord(id) {
      const node = { self: () => node.id, id }
      return useQuery({ queryKey: RecordKeys.detail(id), queryFn: () => getRecord(node) })
    }`, ['node']],
    ['reports a field that the query function reads when the key has another field of the same value', `function useRecords(params) {
      return useQuery({ queryKey: RecordKeys.list(params.search), queryFn: () => getRecordList({ query: { search: params.search, pageNumber: params.page } }) })
    }`, ['params.page']],
    ['reports a whole value that the query function reads when the key has only a field of it', `function useRecords(params) {
      return useQuery({ queryKey: [...RecordKeys.lists(), { search: params.search }], queryFn: () => getRecordList({ query: { ...params } }) })
    }`, ['params']],
    ['takes a field of a value when the key has the whole value or the same field', `function useRecords(params, filter) {
      return [
        useQuery({ queryKey: RecordKeys.list(params), queryFn: () => getRecordList({ query: { search: params.search.trim(), pageNumber: params.page } }) }),
        useQuery({ queryKey: ['records', filter.text, filter.page], queryFn: () => getRecordList({ query: { search: filter.text, pageNumber: filter.page } }) }),
      ]
    }`, []],
  ].map(([title, code, names]) => [title, serverStateCase(code), names]))('%s', (_, read, names) => {
    expect(serverState(read)).toEqual(names.map((name) => `query-key-has-inputs: The query function reads \`${name}\``))
  })

  it.each([
    ['useQuery({ queryKey: ["x", id], queryFn: () => get({ id, page }) })', ['page'], 'id, page'],
    ['useQuery({ queryKey: ["x", params], queryFn: () => get({ ...params, tenantId }) })', ['tenantId'], 'params, tenantId'],
    ['queryOptions({ queryKey: ["x", id], queryFn: () => get({ id, date }) })', ['date'], 'id, date'],
    ['useQuery({ queryKey: ["x", params], queryFn: ({ signal }) => get({ page: params.page, search: params.search, size: PAGE_SIZE, signal }) })', [], 'params'],
    ['useQuery({ queryKey: ["x", params], queryFn: () => get({ filter: toFilter(params.search) }) })', [], 'params'],
    ['useQuery({ queryKey: ["x", id], queryFn: () => get({ id, options: { suppressErrorToast: opts.suppress } }) })', [], 'id, opts'],
    ['useQuery({ queryKey: ["x", search.trim()], queryFn: () => get({ search: search.trim() }) })', [], 'search'],
    ['(() => { const pageSize = 25; const now = Date.now(); return useQuery({ queryKey: ["x", params], queryFn: () => get({ ...params, pageSize, now }) }) })()', ['now'], 'params'],
    ['useInfiniteQuery({ queryKey: ["x", search], queryFn: ({ pageParam, signal }) => get({ search, pageParam, signal }), initialPageParam: 1, getNextPageParam: () => 2 })', [], 'search'],
  ].map(([call, names, parameters]) => [call, serverStateCase(`const PAGE_SIZE = 10\nfunction useProbe(${parameters}) { return ${call} }`), names]))('checks the probe %s', (_, read, names) => {
    expect(serverState(read)).toEqual(names.map((name) => `query-key-has-inputs: The query function reads \`${name}\``))
  })
})

describe('server-state/key-has-each-param', () => {
  const keysFile = 'src/domain/records/apis/record.keys.ts'
  const keysOf = (property) => `export const RecordKeys = {\n  all: ['records'] as const,\n  lists: () => [...RecordKeys.all, 'list'] as const,\n  ${property}\n}`
  const whole = (name) => `key-has-each-param: Put the parameter \`${name}\` in the key whole`
  const pattern = 'key-has-each-param: Take this parameter whole'

  it.each([
    ['a pattern in the signature that drops a field', 'list: ({ search }: RecordListParams) => [...RecordKeys.lists(), { search }] as const,', [pattern]],
    ['a pattern in the signature that keeps each field', 'list: ({ page, search }: RecordListParams) => [...RecordKeys.lists(), { page, search }] as const,', [pattern]],
    ['a pattern with an inline type', 'list: ({ search, page }: { search: string; page: number }) => [...RecordKeys.lists(), { search, page }] as const,', [pattern]],
    ['a pattern with a rest element', 'list: ({ search, ...rest }: RecordListParams) => [...RecordKeys.lists(), search, rest] as const,', [pattern]],
    ['a default value', 'list: (page = 1) => [...RecordKeys.lists(), page] as const,', [pattern]],
    ['a destructure in the body', 'list: (params: RecordListParams) => { const { search } = params; return [...RecordKeys.lists(), { search }] as const },', [whole('params')]],
    ['an alias in the body', 'list: (params: RecordListParams) => { const p = params; return [...RecordKeys.lists(), p.search] as const },', [whole('params')]],
    ['a field read', 'list: (params: RecordListParams) => [...RecordKeys.lists(), { search: params.search }] as const,', [whole('params')]],
    ['each field read', 'list: (params: RecordListParams) => [...RecordKeys.lists(), { page: params.page, search: params.search }] as const,', [whole('params')]],
    ['one field read twice', 'list: (params: RecordListParams) => [...RecordKeys.lists(), { search: params.search, page: params.search }] as const,', [whole('params')]],
    ['a method that reads a field', 'list(params: RecordListParams) { return [...RecordKeys.lists(), { search: params.search }] as const },', [whole('params')]],
    ['a spread into an object', 'list: (params: RecordListParams) => [...RecordKeys.lists(), { ...params }] as const,', [whole('params')]],
    ['a spread into the key', 'byIds: (ids: string[]) => [...RecordKeys.all, ...ids] as const,', [whole('ids')]],
    ['a parameter in an object', 'search: (search: string) => [...RecordKeys.lists(), { search }] as const,', [whole('search')]],
    ['a call on the parameter', 'day: (date: Date) => [...RecordKeys.all, date.toISOString()] as const,', [whole('date')]],
    ['the parameter given to a call', 'list: (params: RecordListParams) => listKey(params),', [whole('params')]],
    ['the whole parameter and a field of it', 'list: (params: RecordListParams) => [...RecordKeys.lists(), params, params.search] as const,', [whole('params')]],
    ['a parameter that the key does not use', 'detail: (id: string, tab: string) => [...RecordKeys.all, id] as const,', [whole('tab')]],
    ['a branch that returns a key with no parameter', 'list: (params: RecordListParams) => { if (flag) return [...RecordKeys.lists()] as const; return [...RecordKeys.lists(), params] as const },', [whole('params')]],
    ['a choice between two keys', 'list: (params: RecordListParams) => (flag ? [...RecordKeys.lists(), params] : [...RecordKeys.lists()]),', [whole('params')]],
  ].map(([title, property, expected]) => [title, serverStateCase(keysOf(property), keysFile), expected]))('reports %s', (_, read, expected) => {
    expect(serverState(read)).toEqual(expected)
  })

  const outside = serverStateCase(`${keysOf('list: (params: RecordListParams) => listKey(params),')}
export function listKey(params: RecordListParams) {
  return [...RecordKeys.lists(), { search: params.search }] as const
}`, keysFile)
  it('reports a function outside the object of the keys', () => {
    expect(serverState(outside)).toEqual([whole('params'), whole('params')])
  })

  const each = serverStateCase(keysOf(`list: (params: RecordListParams) => [...RecordKeys.lists(), params] as const,
  search: (search: string) => [...RecordKeys.lists(), 'search', search],
  page: (params: RecordListParams, page: number) => [...RecordKeys.lists(), params, page] satisfies readonly unknown[],
  details: () => [...RecordKeys.all, 'detail'] as const,
  detail(id: string) { return [...RecordKeys.all, 'detail', id] as const },
  named: function named(id: string) { return [...RecordKeys.all, id] as const },`), keysFile)
  it('takes each parameter whole as an item of the returned key', () => {
    expect(serverState(each)).toEqual([])
  })
})

describe('words made from a code', () => {
  it.each([
    "export const where = (zone) => zone.split('/').pop().replaceAll('_', ' ')",
    "export const where = (zone) => zone.replace(/_/g, ' ')",
    "export const where = (zone) => zone.replace('_', ' ')",
    "export const where = (zone) => zone.replaceAll('_', ` `)",
    "export const where = (zone) => zone.replace(/_+/g, ' ')",
    "export const where = (zone) => zone.split('_').join(' ')",
  ].map((code) => [code, addCase(code, 'src/zone.ts')]))('reports %s', (_, read) => {
    expect(messagesOf(read)).toEqual([codeToWordsRules[0].message])
  })

  it.each(['src/lib/zoned-time.ts', 'src/components/zone.tsx', 'src/examples/zone.tsx']
    .map((path) => [path, addCase("export const where = (zone: string) => zone.replaceAll('_', ' ')", path)]))('reports it in %s', (_, read) => {
    expect(messagesOf(read)).toEqual([codeToWordsRules[0].message])
  })

  const slug = addCase("export const slug = (text) => text.replaceAll(' ', '_')", 'src/zone.ts')
  it('accepts a replace that does not make words from a code', () => {
    expect(messagesOf(slug)).toEqual([])
  })
})

describe('the zone of the browser', () => {
  const code = 'export const hour = (stamp) => new Date(stamp).getHours()'
  it.each([
    ['src/components/clock.tsx', [browserZoneRules[2].message]],
    ['src/lib/zoned-time.ts', []],
    ['src/components/clock.test.tsx', []],
  ].map(([path, expected]) => [path, addCase(code, path), expected]))('reads a local hour in %s', (_, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })
})

describe('the way out of the app', () => {
  const wayOut = wayOutRules[0].message

  it.each([
    'window.location.reload()',
    'location.reload()',
    'window.location.assign(to)',
    'window.location.replace(to)',
    'document.location.replace(to)',
    'window.location.href = to',
    'location.href = to',
    'window.location = to',
    'location = to',
  ].map((statement) => {
    const code = `export const go = (to) => { ${statement}; return to }`
    const paths = ['src/components/page-error.tsx', 'src/domain/sessions/a.test.ts', 'src/routes/a.test.tsx', 'src/lib/zoned-time.ts']
    return [statement, paths.map((path) => [path, addCase(code, path)])]
  }))('reports %s in the app, in a test, and in the zone helpers', (_, reads) => {
    for (const [path, read] of reads)
      expect(messagesOf(read), path).toEqual([wayOut])
  })

  const pages = "export const pages = ['/auth/login?signedOut=1', `/auth/login?returnUrl=${encodeURIComponent('/')}`]"
  const inApp = addCase(pages, 'src/domain/auth/apis/auth-actions.ts')
  const inTest = addCase(pages, 'src/domain/auth/apis/auth-actions.test.ts')
  it('reports a login page in the app, and not in a test', () => {
    expect(messagesOf(inApp)).toEqual([loginPageRules[0].message, loginPageRules[0].message])
    expect(messagesOf(inTest)).toEqual([])
  })

  const leave = addCase("export const go = (to) => { window.location.replace('/auth/login?signedOut=1' + to); return new Date().getHours() }", 'src/domain/auth/apis/leave-the-app.ts')
  it('takes each way out in leave-the-app.ts, and still checks it for the other rules', () => {
    expect(messagesOf(leave)).toEqual([expect.stringContaining('zone of the browser')])
  })

  const read = addCase('export const here = () => window.location.pathname.replace(/\\/$/, "") + window.location.href', 'src/components/a.tsx')
  it('takes a read of the location and a replace on a string', () => {
    expect(messagesOf(read)).toEqual([])
  })
})

describe('generated clients and DTO types', () => {
  const client = "import { getSession } from '@/api/generated/sessions/clients/get-session'\nexport const a = getSession\n"
  it.each([
    ['src/domain/sessions/components/a.tsx', [generatedClientRules[0].message]],
    ['src/components/a.tsx', [generatedClientRules[0].message]],
    ['src/domain/sessions/apis/get-a.ts', []],
    ['src/lib/a.ts', []],
    ['src/domain/sessions/components/a.test.tsx', []],
  ].map(([path, expected]) => [path, addCase(client, path), expected]))('reads a client import in %s', (_, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })

  const apiClient = addCase("import { apiClient } from '@/lib/api-client'\nexport const a = apiClient\n", 'src/routes/a.tsx')
  it('refuses the api client outside the apis hooks', () => {
    expect(messagesOf(apiClient)).toEqual([generatedClientRules[0].message])
  })

  it.each([
    ['export interface PersonDto { id: string }', 'src/domain/people/a.ts'],
    ['export type PersonDto = { id: string }', 'tests/support/builders/a.ts'],
  ].map(([code, path]) => [code, addCase(`${code}\n`, path)]))('refuses %j', (_, read) => {
    expect(messagesOf(read)).toEqual([dtoTypeRules[0].message])
  })
})

describe('playwright/spec-no-toast-count', () => {
  it.each([
    ['await expect(at.toasts).toHaveCount(2)', 'tests/features/a/a.spec.ts', [toastCountMessage]],
    ['await expect(at.at.toasts).toHaveCount(1)', 'tests/features/a/a.spec.ts', [toastCountMessage]],
    ['await expect(at.toast(\'Saved\')).toHaveCount(1)', 'tests/features/a/a.spec.ts', [toastCountMessage]],
    ['await expect(at.toasts).toHaveCount(0)', 'tests/features/a/a.spec.ts', []],
    ['expect(await at.toasts.count()).toBe(2)', 'tests/features/a/a.spec.ts', []],
    ['await expect(at.rows).toHaveCount(2)', 'tests/features/a/a.spec.ts', []],
    ['await expect(at.toasts).toHaveCount(2)', 'tests/features/a/a.tasks.ts', []],
  ].map(([code, path, expected]) => [code, path, addCase(`export const a = async (at) => { ${code} }\n`, path), expected]))('reads %s in %s', (_, __, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })
})

describe('selectors, waits, and builders in the tests', () => {
  it.each([
    ["page.locator('.card')", 'tests/features/a/a.locators.ts', [cssSelectorMessage]],
    ["page.locator('main input')", 'tests/features/a/a.locators.ts', [cssSelectorMessage]],
    ["page.locator('body')", 'tests/features/a/a.locators.ts', [cssSelectorMessage]],
    ["row.locator('..')", 'tests/features/a/a.locators.ts', [cssSelectorMessage]],
    ["row.locator('xpath=ancestor::label')", 'tests/support/a.ts', [cssSelectorMessage]],
    ['page.locator(`#${id}`)', 'tests/features/a/a.locators.ts', [cssSelectorMessage]],
    ["page.locator('[data-slot=\"sidebar\"][data-mobile=\"true\"]')", 'tests/features/a/a.locators.ts', []],
    ["nav.locator('[aria-current]')", 'tests/features/a/a.locators.ts', []],
    ["page.getByRole('button', { name: 'Save' }).click()", 'tests/features/a/a.tasks.ts', [taskSelectorMessage]],
    ["at.save.locator('[data-slot=\"x\"]')", 'tests/features/a/a.tasks.ts', [taskSelectorMessage]],
    ["page.waitForResponse('**/api')", 'tests/features/a/a.locators.ts', [locatorWaitMessage]],
    ["page.waitForResponse('**/api')", 'tests/features/a/a.tasks.ts', []],
  ].map(([code, path, expected]) => [code, path, addCase(`export const a = (page, row, nav, at, id) => [${code}, page, row, nav, at, id]\n`, path), expected]))('reads %s in %s', (_, __, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })

  it.each([
    ["import { expect as a } from '@playwright/test'", [builderImportMessage]],
    ["import { vi as a } from 'vitest'", [builderImportMessage]],
    ["import { test as a } from '@tests/support/fixtures'", [builderImportMessage]],
    ["import type { UserDto as a } from '@/api/generated/users/types/user-dto'", []],
  ].map(([code, expected]) => [code, addCase(`${code}\nexport type { a }\n`, 'tests/support/builders/a-builder.ts'), expected]))('reads %s in a builder', (_, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })
})

describe('the TypeScript style of code-style.md', () => {
  const rulesOf = (read) => read().map((d) => d.rule)
  it.each([
    ["export enum Mode { A = 'a' }", 'code-style', codeStyleRules[0].message],
    ["import { forwardRef } from 'react'\nexport const a = forwardRef", 'code-style', codeStyleRules[1].message],
    ['export const a = (p: Promise<number>) => p.then((n) => n + 1)', 'no-then', thenRules[0].message],
    ['export interface A { a: number }\nexport type B = { a: number }', 'consistent-type-definitions'],
    ['export const a = (b: boolean, c: boolean) => (b ? 1 : c ? 2 : 3)', 'no-nested-ternary'],
    ["import { CalendarDate } from '@internationalized/date'\nexport const a = (d: CalendarDate) => d", 'consistent-type-imports'],
    ['const a = 1\nexport default a', 'no-default-export'],
  ].map(([code, rule, message]) => [code, rule, message, addCase(`${code}\n`, 'src/lib/probe.ts')]))('refuses %j with %s', (_, rule, message, read) => {
    expect(rulesOf(read)).toEqual([rule])
    if (message)
      expect(messagesOf(read)).toEqual([message])
  })

  const typeofImport = addCase("export type A = typeof import('./b')\n", 'src/lib/probe.test.ts')
  const zodCatch = addCase("import { z } from 'zod'\nexport const a = z.string().optional().catch(undefined)\n", 'src/lib/probe.ts')
  it('takes a typeof import in a test and the catch of a zod schema', () => {
    expect(rulesOf(typeofImport)).toEqual([])
    expect(rulesOf(zodCatch)).toEqual([])
  })

  const routeNames = ['__root.tsx', '_layout.tsx', 'users/$id.tsx', 'rooms/$roomId/beds/$bedId.tsx', 'files/$.tsx', 'posts.$id.tsx', 'users/$id.edit.tsx', '(admin)/user-list.tsx', 'posts_.$id.tsx', '$id_.tsx', '-components.tsx', '{-$lang}.tsx', 'posts[.]json.tsx', 'post-{$postId}.tsx', '{$id}-edit.tsx', 'files.{$}.tsx', '$user_id.tsx']
  const routes = routeNames.map((name) => [name, addCase('export const a = 1\n', `src/routes/${name}`)])
  const misnamed = ['src/components/UserCard.tsx', 'src/routes/UserList.tsx', 'src/routes/$Id.tsx'].map((path) => [path, addCase('export const a = 1\n', path)])
  const kebab = addCase('export const a = 1\n', 'src/components/user-card.tsx')
  it('takes the file names of TanStack Router and refuses a name that is not kebab case', () => {
    expect(routes.filter(([, read]) => read().length > 0).map(([name]) => name)).toEqual([])
    expect(misnamed.map(([, read]) => messagesOf(read))).toEqual(misnamed.map(() => [kebabCaseMessage]))
    expect(rulesOf(kebab)).toEqual([])
  })

  const barrel = addCase("export * from './a'\nexport { b } from './b'\n", 'src/domain/a/types/index.ts')
  const types = addCase('export interface A { a: number }\n', 'src/domain/a/types/index.ts')
  it('refuses a barrel index.ts, and takes an index.ts with types of its own', () => {
    expect(messagesOf(barrel)).toEqual([barrelRules[0].message, barrelRules[0].message])
    expect(rulesOf(types)).toEqual([])
  })
})

describe('server-state/no-permission-check', () => {
  it.each([
    ["export const a = (user) => user.permissions.includes('read_users')", [permissionCheckRules[0].message]],
    ["export const a = (permissions) => permissions.has('read_users')", [permissionCheckRules[0].message]],
    ["export const a = (user) => user.permissions.some((p) => p.startsWith('manage_'))", [permissionCheckRules[1].message]],
    ["export const a = (permissions) => permissions.some((p) => p === 'manage_users')", [permissionCheckRules[1].message]],
    ['export const a = (permissions) => permissions.every((p) => p !== `manage_users`)', [permissionCheckRules[1].message]],
    ['export const a = (permissions, removed) => permissions.filter((p) => p !== removed)', []],
    ['export const a = (permissions, removed) => permissions.find((p) => p === removed)', []],
    ["export const a = (permissions) => permissions.filter((p) => p.trim() !== '')", []],
    ["import { userDtoPermissionsEnum } from '@/api/generated/models/types/user-dto'\nexport const a = (user) => user.permissions.includes(userDtoPermissionsEnum.read_users)", [permissionCheckRules[0].message]],
    ["import { userDtoPermissionsEnum } from '@/api/generated/models/types/user-dto'\nexport const a = (user) => user.permissions.some((p) => p === userDtoPermissionsEnum.read_users)", [permissionCheckRules[1].message]],
    ["export const a = (userPermissions) => userPermissions.includes('read_users')", [permissionCheckRules[0].message]],
    ['export const a = (user) => user.permissions.includes(`read_users`)', [permissionCheckRules[0].message]],
    ["export const a = (user) => new Set(user.permissions).has('read_users')", [permissionCheckRules[0].message]],
    ['export const a = (user, permission) => user.permissions.includes(permission)', []],
    ["export const a = (user) => user.allowedActions.includes('Delete')", []],
  ].map(([code, expected]) => [code, addCase(`${code}\n`, 'src/components/app-sidebar.tsx'), expected]))('reads %s', (_, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })

  const membership = addCase("export const a = (user) => user.permissions.includes('read_users')\n", 'src/domain/membership/apis/get-membership.ts')
  it('refuses a permission check in the membership hooks, which have no allow list', () => {
    expect(messagesOf(membership)).toEqual([permissionCheckRules[0].message])
  })
})

describe('the rules of a verify recipe', () => {
  const [fixedWait, lateWait, fullPage, byPlace, byClass, testId, userName, machineDay, machineZone] = recipeRules.map((rule) => rule.message)
  it.each([
    ['await page.waitForTimeout(500)', [fixedWait]],
    ['await new Promise((resolve) => setTimeout(resolve, 100))', [fixedWait]],
    ['await page.click(); await page.waitForResponse((r) => r.ok())', [lateWait]],
    ['const answer = page.waitForResponse((r) => r.ok()); await page.click(); await answer', []],
    ['await page.screenshot({ path: name, fullPage: true })', [fullPage]],
    ["await page.locator('tbody tr').first().click()", [byPlace]],
    ["await page.getByRole('option').nth(2).click()", [byPlace]],
    ["await page.getByRole('row').filter({ hasText: id }).click()", []],
    ["await page.locator('.font-mono').click()", [byClass]],
    ["await page.locator('xpath=ancestor::label').click()", [byClass]],
    ['await page.locator(\'[data-slot="card"]\').click()', []],
    ['await page.locator(\'[data-testid="user-a"]\').click()', [testId]],
    ["await page.getByTestId('mic-status').click()", [testId]],
    ["await expect(page.getByText('Admin User')).toBeVisible()", [userName]],
    ['const today = new Date().toISOString().slice(0, 10)', [machineDay]],
    ['const day = new Date().getDate()', [machineDay]],
    ['const startedAt = new Date().toISOString()', []],
    ['const shown = when.toLocaleDateString()', [machineZone]],
    ["const shown = when.toLocaleDateString('en-US', { timeZone: zone })", []],
  ].map(([code, expected]) => [code, addCase(`export default async ({ page, expect, id, name, when, zone }) => { ${code}; return [expect, id, name, when, zone] }\n`, '.agents/skills/verify-recall/recipes/a.mjs', 'recipes'), expected]))('reads %s', (_, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })
})

describe('the query and form rules of server-state.md', () => {
  const client = "import { useQuery } from '@tanstack/react-query'\nimport { useForm } from 'react-hook-form'\n\nimport { getSession } from '@/api/generated/sessions/clients/get-session'\n\nimport { SessionKeys } from './session.keys'\n"
  it.each([
    ['useQuery({ queryKey: SessionKeys.detail(id), queryFn: () => getSession({ path: { id } }) })', ['query-fn-passes-signal']],
    ['useQuery({ queryKey: SessionKeys.detail(id), queryFn: getSession })', ['query-fn-passes-signal']],
    ['useQuery({ queryKey: SessionKeys.detail(id), queryFn: ({ signal }) => getSession({ path: { id }, signal }) })', []],
    ["useQuery({ queryKey: ['sessions', id], queryFn: ({ signal }) => getSession({ path: { id }, signal }) })", ['query-rules']],
    ['useForm({ values: { id } })', ['query-rules']],
    ['useForm({ defaultValues: { id } })', []],
  ].map(([code, expected]) => [code, addCase(`${client}export const useA = (id) => ${code}\n`, 'src/domain/sessions/apis/get-a.ts'), expected]))('reads %s', (_, read, expected) => {
    expect(read().map((d) => d.rule).filter((rule) => rule !== 'no-unused-vars')).toEqual(expected)
  })
})

describe('server-state/no-remove-queries', () => {
  const code = 'export const onSuccess = (queryClient, key) => queryClient.removeQueries({ queryKey: key })\n'
  it.each([
    ['src/domain/people/apis/delete-person.ts', [removeQueriesRules[0].message]],
    ['src/domain/sessions/components/delete-session.tsx', []],
    ['src/lib/leave-deleted-record.ts', []],
    ['src/domain/people/apis/delete-person.test.ts', []],
  ].map(([path, expected]) => [path, addCase(code, path), expected]))('reads a removeQueries in %s', (_, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })
})

describe('search params, links, and form limits from the contract', () => {
  const search = "import { z } from 'zod'\nexport const listSearchSchema = z.object({ page: pageSchema.catch(undefined), search: z.string().max(searchMaxLength).optional()%s })\n"
  it.each([
    ['', 'src/routes/rooms/index.tsx', [searchParamRules[0].message]],
    ['.catch(undefined)', 'src/routes/rooms/index.tsx', []],
    ['', 'src/domain/rooms/components/a.tsx', []],
  ].map(([end, path, expected]) => [end, path, addCase(search.replace('%s', end), path), expected]))('reads a search param that ends in %j in %s', (_, __, read, expected) => {
    expect(messagesOf(read).filter((m) => m !== contractRules[1].message)).toEqual(expected)
  })

  it.each([
    ['export const A = ({ id }) => <Link to={`/rooms/${id}`}>Room</Link>', [contractRules[0].message]],
    ['export const A = ({ id }) => <Link to="/rooms/$id" params={{ id }}>Room</Link>', []],
    ['export const A = ({ email }) => <a href={`mailto:${email}`}>Mail</a>', []],
    ['export const A = ({ phone }) => <a href={`tel:${phone}`}>Call</a>', []],
    ['export const A = ({ site }) => <a href={`https://${site}/help`}>Help</a>', []],
    ['export const A = ({ code }) => <a href={`javascript:${code}`}>Run</a>', [contractRules[0].message]],
    ["export const A = ({ code }) => <a href={'javascript:' + code}>Run</a>", [contractRules[0].message]],
    ["export const A = ({ id }) => <Link to={'/rooms/' + id}>Room</Link>", [contractRules[0].message]],
    ["export const A = ({ email }) => <a href={'mailto:' + email}>Mail</a>", []],
    ["import { z } from 'zod'\nexport const name = z.string().max(100)", [contractRules[1].message]],
    ["import { z } from 'zod'\nexport const name = z.string().min(3)", [contractRules[1].message]],
    ["import { z } from 'zod'\nexport const name = z.string().min(1)", []],
    ["import { z } from 'zod'\nexport const name = z.string().max(nameMaxLength)", []],
  ].map(([code, expected]) => [code, addCase(`${code}\n`, 'src/domain/rooms/components/a.tsx'), expected]))('reads %j', (_, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })

  const contract = addCase("import { z } from 'zod'\nexport const name = z.string().max(100)\n", 'src/lib/api-contract.ts')
  const formik = addCase("import { useFormik } from 'formik'\nexport const a = useFormik\n", 'src/domain/rooms/components/a.tsx')
  it('takes a limit in api-contract.ts, and refuses a second form library', () => {
    expect(messagesOf(contract)).toEqual([])
    expect(formik().map((d) => d.rule)).toEqual(['no-restricted-imports'])
  })
})

describe('recall/date-strings and recall/test-today', () => {
  it.each([
    ["new Date('2026-03-14')", 'src/domain/rooms/components/a.tsx', [dateStringRules[0].message]],
    ["Date.parse('2026-03-14')", 'src/domain/rooms/components/a.tsx', [dateStringRules[0].message]],
    ["new Date('2026-03-14T08:00:00Z')", 'src/domain/rooms/components/a.tsx', []],
    ["new Date('2026-03-14')", 'src/lib/zoned-time.ts', []],
    ['new Date()', 'src/domain/rooms/components/a.tsx', []],
    ['new Date()', 'src/domain/rooms/components/a.test.tsx', [testTodayRules[0].message]],
    ['new Date(2026, 7, 15, 12).toISOString().slice(0, 10)', 'src/domain/rooms/components/a.test.tsx', [testTodayRules[1].message]],
    ['new Date(2026, 7, 15, 12)', 'src/domain/rooms/components/a.test.tsx', []],
  ].map(([code, path, expected]) => [code, path, addCase(`export const day = ${code}\n`, path), expected]))('reads %s in %s', (_, __, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })
})

describe('no global store and no second UI library', () => {
  it.each([
    "import { create } from 'zustand'",
    "import { atom } from 'jotai'",
    "import { configureStore } from '@reduxjs/toolkit'",
    "import { Button } from '@mui/material'",
    "import { Button } from 'antd'",
  ].map((code) => [code, addCase(`${code}\nexport const a = [${code.match(/\{ (\w+) \}/)[1]}]\n`, 'src/domain/rooms/components/a.tsx')]))('refuses %s', (_, read) => {
    expect(read().map((d) => d.rule)).toEqual(['no-restricted-imports'])
  })
})

describe('no derived state and no fetch in an effect', () => {
  const component = (body) => `import { useEffect, useState } from 'react'\nexport function Name({ first, last }: { first: string; last: string }) {\n  const [fullName, setFullName] = useState('')\n  ${body}\n  return <p>{fullName}</p>\n}\n`
  it.each([
    ["useEffect(() => setFullName(first + ' ' + last), [first, last])", ['set-state-in-effect']],
    ["useEffect(() => { void fetch('/api/v1/me') }, [])", [fetchInEffectRules[0].message]],
    ["const onClick = () => setFullName(first + ' ' + last)\n  void onClick", []],
  ].map(([body, expected]) => [body, addCase(component(body), 'src/domain/rooms/components/name.tsx'), expected]))('reads %s', (_, read, expected) => {
    expect(read().filter((d) => d.rule !== 'no-unused-vars').map((d) => (d.rule === 'set-state-in-effect' ? d.rule : d.message))).toEqual(expected)
  })
})

describe('recall/variants and recall/variant-imports', () => {
  const cva = "import { cva } from 'class-variance-authority'\nimport { withMergedClasses } from '@/lib/utils'\n"
  it.each([
    [`${cva}export const badgeVariants = cva('rounded')\nexport const keep = withMergedClasses\n`, 'src/components/ui/badge-variants.ts', [variantRules[0].message]],
    [`${cva}export const badgeVariants = withMergedClasses(cva('rounded'))\n`, 'src/components/ui/badge-variants.ts', []],
    [`${cva}const fieldVariants = cva('rounded')\nexport const keep = [withMergedClasses, fieldVariants]\n`, 'src/components/ui/field.tsx', []],
    ["import { buttonVariants } from '@/components/ui/button'\nexport const a = buttonVariants\n", 'src/domain/rooms/components/a.tsx', [variantImportRules[0].message]],
    ["import { useSidebar } from '@/components/ui/sidebar'\nexport const a = useSidebar\n", 'src/domain/rooms/components/a.tsx', [variantImportRules[0].message]],
    ["import { buttonVariants } from '@/components/ui/button-variants'\nexport const a = buttonVariants\n", 'src/domain/rooms/components/a.tsx', []],
    ["import { useSidebar } from '@/components/ui/use-sidebar'\nexport const a = useSidebar\n", 'src/domain/rooms/components/a.tsx', []],
    ["import { useDialogDescriptionId } from '@/components/ui/dialog-description'\nexport const a = useDialogDescriptionId\n", 'src/domain/rooms/components/a.tsx', []],
  ].map(([code, path, expected]) => [path, addCase(code, path), expected]))('reads a case in %s', (_, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })
})

describe('recall/querykit-text', () => {
  it.each([
    ['export const filter = (search) => `name @=* ${search}`', 'src/domain/people/apis/get-people.ts', [queryKitTextRules[0].message]],
    ["export const filter = 'name @=* \"Sam\"'", 'src/domain/people/apis/get-people.ts', [queryKitTextRules[0].message]],
    ["export const filter = (search) => containsText('name', search)", 'src/domain/people/apis/get-people.ts', []],
    ['export const filter = (search) => `name @=* ${search}`', 'src/lib/querykit-text.ts', []],
    ["export const operator = '@=*'", 'src/components/filter-builder/utils/operators.ts', []],
  ].map(([code, path, expected]) => [code, path, addCase(`${code}\n`, path), expected]))('reads %s in %s', (_, __, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })
})

describe('recall/table-label and recall/no-autofocus', () => {
  it.each([
    ['export const A = () => <Table><TableBody /></Table>', 'src/domain/people/components/people-list.tsx', [tableLabelRules[0].message]],
    ['export const A = () => <Table aria-label="People"><TableBody /></Table>', 'src/domain/people/components/people-list.tsx', []],
    ['export const A = () => <Table aria-labelledby="people-heading"><TableBody /></Table>', 'src/domain/people/components/people-list.tsx', []],
    ['export const A = (props) => <Table {...props} />', 'src/components/ui/data-table.tsx', []],
    ['export const A = () => <Input autoFocus />', 'src/routes/people/index.tsx', [autoFocusRules[0].message]],
    ['export const A = () => <Dialog><Input autoFocus /></Dialog>', 'src/routes/people/index.tsx', []],
    ['export const A = () => <Input autoFocus />', 'src/domain/people/components/a.tsx', [autoFocusRules[0].message]],
    ['export const A = ({ autoFocus }) => <Input autoFocus={autoFocus} />', 'src/components/filter-builder/controls/a.tsx', []],
    ['export const A = ({ isOpen }) => <Input autoFocus={isOpen} />', 'src/components/filter-builder/controls/a.tsx', [autoFocusRules[0].message]],
    ['export const A = () => <Popover><SearchField autoFocus /></Popover>', 'src/components/filter-builder/a.tsx', []],
    ['export const A = () => <Input autoFocus />', 'src/components/ui/a.tsx', []],
    ['export const A = () => <Table><TableBody /></Table>', 'src/routes/people/index.tsx', [tableLabelRules[0].message]],
  ].map(([code, path, expected]) => [code, path, addCase(`${code}\n`, path), expected]))('reads %s in %s', (_, __, read, expected) => {
    expect(messagesOf(read)).toEqual(expected)
  })
})

describe('files that the lint reads', () => {
  const effect = "import { useEffect, useState } from 'react'\nexport function useQuad(value: number) {\n  const [quad, setQuad] = useState(0)\n  useEffect(() => { setQuad(value * 4) }, [value])\n  return quad\n}\n"
  const folders = ['src/api/generated/users/clients', 'src/api/generated-v2/users/clients', 'src/api/generated-extra', 'src/api/generated-v2-extra', 'src/api/generated-vx'].map((folder) => [folder, addCase(effect, `${folder}/use-quad.ts`)])
  it('skips only the folders that Kubb writes', () => {
    expect(folders.filter(([, read]) => read().length === 0).map(([folder]) => folder)).toEqual(['src/api/generated/users/clients', 'src/api/generated-v2/users/clients'])
  })

  const scripts = ['js', 'jsx', 'mjs', 'cjs', 'mts', 'cts'].map((extension) => [extension, addCase(extension === 'cjs' ? 'module.exports = { quad: (value) => value * 4 }\n' : 'export const quad = (value) => value * 4\n', `src/lib/quad.${extension}`)])
  it('refuses each script file in src that is not .ts or .tsx', () => {
    expect(scripts.map(([, read]) => messagesOf(read))).toEqual(scripts.map(() => [typeScriptFileMessage]))
  })
})
