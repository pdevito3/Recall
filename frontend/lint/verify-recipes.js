import { selectorRule } from './selector-rule.js'

// .agents/skills/verify-recall/SKILL.md, "Recipe rules" and "Selector rules". Each rule stops a recipe that passes one
// time and fails on the next run, on the next day, or on a slow machine. A recipe makes "now" for the API with
// new Date().toISOString(), which is an instant and correct, so the date rule refuses only a day of the machine clock.
export const recipeRules = [
  {
    selector: "CallExpression[callee.property.name='waitForTimeout'], CallExpression[callee.name='setTimeout']",
    message: 'Do not wait a fixed time. Wait for a named ready state with expect(...): a heading, a row, a response, or a button that is enabled again.',
  },
  {
    selector: 'AwaitExpression > CallExpression[callee.property.name=/^waitFor(Response|Request|Event)$/]',
    message: 'This wait starts after the action before it, so it misses an answer that came first. Arm the wait before the action: `const answer = page.waitForResponse(...)`, then the action, then `await answer`.',
  },
  {
    selector: "CallExpression[callee.property.name='screenshot'] Property[key.name='fullPage'][value.value=true]",
    message: 'Do not call page.screenshot({ fullPage: true }). It keeps the window layout, so the fixed sidebar shows in the middle of the image. Call capture(name) of browse.mjs.',
  },
  {
    selector: "CallExpression[callee.property.name=/^(first|last|nth)$/]:matches([callee.object.callee.property.name='locator'][callee.object.arguments.0.value=/\\btr\\b/], [callee.object.callee.property.name='getByRole'][callee.object.arguments.0.value=/^(row|option)$/])",
    message: 'Do not find a row or an option by its place. Other rows can come before it. Find it by a search, a filter, or an ID that the recipe made, such as getByRole("row").filter({ hasText: id }).',
  },
  {
    selector: "CallExpression[callee.property.name='locator'] > Literal.arguments:first-child[value=/(^|[\\s>+~,])[.#]|xpath=/]",
    message: 'Do not find an element by a CSS class, an ID, or an XPath. Use getByRole with the accessible name from the ARIA snapshot. If the element has no role, use a data-slot handle such as [data-slot="card"].',
  },
  {
    selector: "Literal[value=/data-testid/], CallExpression[callee.property.name='getByTestId']",
    message: 'Do not find an element by data-testid. Use getByRole with the accessible name from the ARIA snapshot.',
  },
  {
    selector: 'Literal[value=/^(Admin User|Test User)$/]',
    message: 'Do not write the name of a user. Compare the screen with the name that login() gives: `const { name } = await login()`.',
  },
  {
    selector: "CallExpression[callee.property.name=/^(slice|substring|split)$/][callee.object.callee.property.name='toISOString'], CallExpression[arguments.length=0][callee.property.name=/^get(FullYear|Month|Date|Day)$/]",
    message: 'Do not take today from the clock of the machine. Take it in the time zone of the data, or book data for a fixed day.',
  },
  {
    selector: "CallExpression[callee.property.name=/^toLocale(Date|Time)?String$/]:not(:has(Property[key.name='timeZone']))",
    message: 'This formats in the zone of the machine. Give the timeZone of the data in the options.',
  },
]

export default {
  meta: { name: 'verify-recipes' },
  rules: { 'recipe-rules': selectorRule(recipeRules) },
}
