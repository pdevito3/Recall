import { builtinModules } from 'node:module'

import { selectorRule } from './selector-rule.js'

const builtins = new Set(builtinModules)
const groups = ['a Node module', 'a package', 'an `@/` import', 'a relative import']
const groupOf = (source) => {
  if (source.startsWith('node:') || builtins.has(source.split('/')[0]))
    return 0
  if (source.startsWith('.'))
    return 3
  return source.startsWith('@/') || source.startsWith('@tests/') ? 2 : 1
}

const isSideEffectImport = (node) => node.specifiers.length === 0

const importOrderRule = {
  meta: {
    type: 'suggestion',
    schema: [],
    messages: { order: 'Put the import of `{{source}}` ({{group}}) before the import of `{{before}}` ({{beforeGroup}}). The order is Node modules, packages, `@/` imports, then relative imports.' },
  },
  create(context) {
    let last = null
    return {
      ImportDeclaration(node) {
        if (isSideEffectImport(node))
          return
        const group = groupOf(node.source.value)
        if (last && group < last.group)
          context.report({ node, messageId: 'order', data: { source: node.source.value, group: groups[group], before: last.source, beforeGroup: groups[last.group] } })
        else
          last = { group, source: node.source.value }
      },
    }
  },
}

const codeToWordsMessage = 'Do not make words from a code (docs/messages.md, rule 1). Name a time zone with timeZoneLabel(zone) from @/lib/zoned-time. Give another code a property or a map with its words.'
export const codeToWordsRules = [
  {
    selector: "CallExpression[callee.property.name=/^replace(All)?$/]:matches([arguments.0.value='_'], [arguments.0.regex.pattern=/_/]):matches([arguments.1.value=' '], [arguments.1.quasis.0.value.cooked=' '][arguments.1.expressions.length=0])",
    message: codeToWordsMessage,
  },
  {
    selector: "CallExpression[callee.property.name='join'][arguments.0.value=' '][callee.object.callee.property.name='split'][callee.object.arguments.0.value='_']",
    message: codeToWordsMessage,
  },
]

export const browserZoneRules = [
  {
    selector: 'CallExpression[callee.property.name=/^toLocale(Date|Time)?String$/]',
    message: 'This uses the zone of the browser. Use formatInstant (a time of a place) or formatDate (a date with no time) from @/lib/zoned-time. For a number, use Intl.NumberFormat.',
  },
  {
    selector: "MemberExpression[object.name='Intl'][property.name='DateTimeFormat']",
    message: 'Use formatInstant (a time of a place) or formatDate (a date with no time) from @/lib/zoned-time. They set the zone.',
  },
  {
    selector: 'CallExpression[arguments.length=0][callee.property.name=/^get(FullYear|Month|Date|Day|Hours|Minutes|Seconds|TimezoneOffset)$/]',
    message: 'This reads the date or the time in the zone of the browser. Use wallClockAt(instant, zone) or todayAt(zone, now) from @/lib/zoned-time.',
  },
  {
    selector: 'CallExpression[callee.property.name=/^set(FullYear|Month|Date|Hours|Minutes|Seconds)$/]',
    message: 'This sets the date or the time in the zone of the browser. Use instantAt(wallClock, zone) from @/lib/zoned-time.',
  },
  {
    selector: "NewExpression[callee.name='Date'][arguments.length>1]",
    message: 'This makes a time in the zone of the browser. Use new CalendarDate(...) for a date, or instantAt(wallClock, zone) from @/lib/zoned-time for a time of a place.',
  },
  {
    selector: "ImportDeclaration[source.value='@internationalized/date'] > ImportSpecifier[imported.name=/^(getLocalTimeZone|today|now|DateFormatter)$/]",
    message: 'Use todayAt(zone, now) and browserTimeZone() from @/lib/zoned-time, and its formatters. Take the zone of the place, not of the browser.',
  },
  {
    selector: "ImportDeclaration[source.value=/^(react-aria|@react-aria\\u002Fi18n)(\\u002F|$)/] > ImportSpecifier[imported.name=/^(useDateFormatter|DateFormatter)$/]",
    message: 'The React Aria date formatter formats in the zone of the browser unless it is given one. Use formatInstant (a time of a place) or formatDate (a date with no time) from @/lib/zoned-time.',
  },
  {
    selector: 'ImportDeclaration[source.value=/^date-fns/]',
    message: 'date-fns formats in the zone of the browser. Use @/lib/zoned-time.',
  },
]

const wayOutMessage = 'Leave the app with leaveTheApp from @/domain/auth/apis/leave-the-app. A navigation or a reload here loses the words that only the memory of the tab holds (docs/frontend.md, section "Leaving the app").'
export const wayOutRules = [
  {
    selector: "MemberExpression[property.name=/^(reload|assign|replace)$/]:matches([object.name='location'], [object.property.name='location'])",
    message: wayOutMessage,
  },
  {
    selector: "AssignmentExpression > MemberExpression.left:matches([object.name='location'], [object.property.name='location'], [property.name='location'][object.name=/^(window|document|globalThis|self)$/])",
    message: wayOutMessage,
  },
  {
    selector: "AssignmentExpression > Identifier.left[name='location']",
    message: wayOutMessage,
  },
]
const loginPageMessage = 'Name a login page only in leave-the-app.ts, and leave with leaveTheApp (docs/frontend.md, section "Leaving the app").'
export const loginPageRules = [
  {
    selector: 'Literal[value=/^\\/auth\\/login/], TemplateElement[value.raw=/^\\/auth\\/login/]',
    message: loginPageMessage,
  },
]

// docs/frontend/code-style.md, sections "TypeScript", "React components", and "Files and imports".
export const codeStyleRules = [
  { selector: 'TSEnumDeclaration', message: 'Do not use an enum. Use a string union, and make a list of its options with `as const`.' },
  {
    selector: "ImportDeclaration[source.value='react'] > ImportSpecifier[imported.name='forwardRef'], MemberExpression[property.name='forwardRef']",
    message: 'React 19 passes ref as a prop. Take `ref` from the props, and do not use forwardRef.',
  },
]
export const thenRules = [{ selector: "CallExpression[callee.property.name='then']", message: 'Do not chain .then. Write an async function and await the promise.' }]
const kebabCaseName = /^[a-z0-9]+(-[a-z0-9]+)*(\.[a-z0-9]+(-[a-z0-9]+)*)*\.tsx?$/
// TanStack Router reads the parts of a route file name: $name or {$name} for a path param (with text before or after the
// braces), {-$name} for an optional param, $ or {$} for the rest of the path, _ for a pathless route, and __root for
// the root.
const routeWord = '[a-z0-9]+(-[a-z0-9]+)*'
const routeParam = '\\$[a-z_][a-zA-Z0-9_]*'
const bracedParam = `(${routeWord}-?)?\\{(-?${routeParam}|\\$)\\}(-?${routeWord})?`
const routeSegment = `-?(\\$|${routeParam}|${bracedParam}|(_{1,2})?${routeWord})_?(\\[\\.\\]${routeWord})*`
const routeFileName = new RegExp(`^${routeSegment}(\\.${routeSegment})*\\.tsx?$`)
export const kebabCaseMessage = 'Name the file in kebab case, such as `user-card.tsx`: lowercase words joined by a dash.'
const kebabCaseFileRule = {
  meta: { type: 'problem', schema: [] },
  create(context) {
    const path = context.filename.replaceAll('\\', '/')
    const name = path.slice(path.lastIndexOf('/') + 1)
    return {
      Program(node) {
        if (!(/(^|\/)src\/routes\//.test(path) ? routeFileName : kebabCaseName).test(name))
          context.report({ node, message: kebabCaseMessage })
      },
    }
  },
}
export const typeScriptFileMessage = 'Write SPA code in a .ts or .tsx file. Vite bundles each script file, but the lint rules read only .ts and .tsx.'
const typeScriptFileRule = {
  meta: { type: 'problem', schema: [] },
  create(context) {
    return {
      Program(node) {
        context.report({ node, message: typeScriptFileMessage })
      },
    }
  },
}
export const barrelRules = [{
  selector: 'ExportAllDeclaration, ExportNamedDeclaration[source]',
  message: 'Do not make a barrel file. Import from the file that has the code. An index.ts holds code or types of its own.',
}]

// docs/frontend.md, sections "Routes", "Links", and "Forms": search params, links, and form limits come from the contract.
export const searchParamRules = [{
  selector: ":matches(Property[key.name='validateSearch'], VariableDeclarator[id.name=/search(Schema|Params)$/i]) > CallExpression[callee.property.name='object'] > ObjectExpression.arguments:first-child > Property:not([value.callee.property.name='catch'][value.arguments.0.name='undefined'])",
  message: 'End each search param with .catch(undefined), so that a value that the contract refuses falls back to the default and the page still opens. Take the param schema from the contract, such as getUserListQueryPageNumberSchema.catch(undefined).',
}]
export const contractRules = [
  {
    selector: 'JSXAttribute[name.name=/^(to|href)$/] > JSXExpressionContainer > TemplateLiteral:not([quasis.0.value.raw=/^[a-z][a-z0-9+.-]*:/i])',
    message: 'Do not build the path as a string. TypeScript does not check it. Give the path of the route in `to` and its params in `params`: <Link to="/users/$id" params={{ id }}>.',
  },
  {
    selector: "CallExpression[callee.object.type='CallExpression'][callee.property.name='max'][arguments.0.type='Literal'], CallExpression[callee.object.type='CallExpression'][callee.property.name='min'][arguments.0.type='Literal']:not([arguments.0.value=1])",
    message: 'Do not copy a limit of the contract. Read it from the generated Zod schema with maxLengthOf, maximumOf, or minimumOf from @/lib/api-contract. The Server counts code points, but .max() counts UTF-16 units.',
  },
]

// docs/frontend/code-style.md, "Dates and times", and .agents/skills/writing-tests/SKILL.md: a date string is midnight
// UTC, and the UTC date is not the date of the place.
export const dateStringRules = [{
  selector: "NewExpression[callee.name='Date'][arguments.length=1][arguments.0.value=/^\\d{4}-\\d{2}-\\d{2}$/], CallExpression[callee.object.name='Date'][callee.property.name='parse'][arguments.0.value=/^\\d{4}-\\d{2}-\\d{2}$/]",
  message: 'A date string is midnight UTC, which is the day before in a browser west of UTC. Parse a date with no time with parseDate(value) from @internationalized/date, and show it with formatDate from @/lib/zoned-time.',
}]
export const testTodayRules = [
  {
    selector: "NewExpression[callee.name='Date'][arguments.length=0]",
    message: 'Do not take the time from the clock of the machine. Set it with vi.useFakeTimers({ toFake: [\'Date\'] }) and vi.setSystemTime, and make the time from local parts, such as new Date(2026, 7, 15, 12), or from an instant, such as new Date(\'2026-09-01T05:00:00Z\').',
  },
  {
    selector: "CallExpression[callee.property.name=/^(slice|substring)$/][callee.object.callee.property.name='toISOString']",
    message: 'Do not take a date from the UTC date. From 00:00 UTC to local midnight in the Americas, it is one day after the local date. Make the date from local parts, or use todayAt(zone, now) from @/lib/zoned-time.',
  },
]

// docs/frontend.md, section "Structure": the variants of components/ui live in *-variants.ts, and the hooks in use-*.ts.
export const variantRules = [{
  selector: "CallExpression[callee.name='cva']:not(CallExpression[callee.name='withMergedClasses'] > CallExpression.arguments)",
  message: 'Wrap the cva call in withMergedClasses from @/lib/utils. Then a direct call, such as buttonVariants({ variant: "outline" }), merges a base class and a variant class for the same CSS property.',
}]
// dialog-description.ts holds a hook and its context, and no component, so its hook stays in it.
export const variantImportRules = [{
  selector: "ImportDeclaration[source.value=/^@\\u002Fcomponents\\u002Fui\\u002F(?!use-)[^\\u002F]+$/]:not([source.value=/(-variants|\\u002Fdialog-description)$/]) > ImportSpecifier[imported.name=/(Variants$|^use[A-Z])/]",
  message: 'Import the variants from the *-variants.ts file and a hook from the use-*.ts file of the component, such as buttonVariants from @/components/ui/button-variants.',
}]

// .agents/skills/frontend-feature/SKILL.md: one encoder quotes the text of a QueryKit filter.
export const queryKitTextRules = [{
  selector: 'Literal[value=/@=\\*/], TemplateElement[value.raw=/@=\\*/]',
  message: 'Do not write a QueryKit contains filter by hand. A quote or a backslash in the text breaks it. Use containsText(field, text) from @/lib/querykit-text.',
}]

// .agents/skills/frontend-feature/SKILL.md: a table has a name, and a page does not move the focus when it opens.
export const tableLabelRules = [{
  selector: "JSXOpeningElement[name.name='Table']:not(:has(JSXAttribute[name.name=/^aria-label(ledby)?$/]))",
  message: 'Give the table a name with aria-label, such as <Table aria-label="People">. A screen reader reads the name when the user moves to the table.',
}]
export const autoFocusRules = [{
  selector: "JSXAttribute[name.name='autoFocus']:not(JSXElement[openingElement.name.name=/(Dialog|Drawer|Sheet|Popover)/] JSXAttribute):not([value.expression.type='Identifier'][value.expression.name='autoFocus'])",
  message: 'Do not move the focus when a page opens. The root layout moves the focus to the heading of the page, so a screen reader starts at the top. Use autoFocus only for a field in a dialog. After an action takes away the focused element, move the focus to a named target in the handler (docs/frontend/code-style.md, "UI components", rule 7).',
}]

export default {
  meta: { name: 'recall' },
  rules: {
    'import-order': importOrderRule,
    'no-browser-zone': selectorRule(browserZoneRules),
    'no-words-from-code': selectorRule(codeToWordsRules),
    'no-way-out': selectorRule(wayOutRules),
    'no-login-page': selectorRule(loginPageRules),
    'code-style': selectorRule(codeStyleRules),
    'no-then': selectorRule(thenRules),
    'no-barrel': selectorRule(barrelRules),
    'kebab-case-file': kebabCaseFileRule,
    'typescript-file': typeScriptFileRule,
    'search-params': selectorRule(searchParamRules),
    'contract-values': selectorRule(contractRules),
    'date-strings': selectorRule(dateStringRules),
    'test-today': selectorRule(testTodayRules),
    'variants': selectorRule(variantRules),
    'variant-imports': selectorRule(variantImportRules),
    'querykit-text': selectorRule(queryKitTextRules),
    'table-label': selectorRule(tableLabelRules),
    'no-autofocus': selectorRule(autoFocusRules),
  },
}
