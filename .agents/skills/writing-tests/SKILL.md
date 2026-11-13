---
name: writing-tests
description: Picks the test suite for a change and writes the test there. Use when you add or change a test, when you ask which suite proves a behavior, or when you ask when to run `pnpm test:e2e` and when to run `pnpm test:e2e:stack`. Covers the Vitest unit and component tests, the Playwright functional suite against a mocked Server, the Playwright stack suite against a real IdP, and points to the .NET tests.
---

# Writing tests

Put a test in the lowest suite that can prove the behavior. A lower suite is faster, and its failure points closer to the cause.

## Pick the suite

| The behavior | Suite | Command |
|---|---|---|
| A pure rule or a shape, with no React and no network | Frontend unit | `pnpm test` |
| One component in a real browser | Frontend component | `pnpm test` |
| A page of the SPA: what the user sees and what the page sends to the Server | Functional | `pnpm test:e2e` |
| Login, logout, the session cookie, or the native token flow against a real IdP | Stack | `pnpm test:e2e:stack` |
| Who can call a Server endpoint: the 403 for a caller with no permission, and the 404 for a record of another tenant | .NET functional sweep, no new test | `dotnet test --solution Recall.slnx` |
| A domain rule, a handler, or a Server endpoint | .NET | `dotnet test --solution Recall.slnx` |
| Two requests that race on the same rows | .NET integration test with `PauseAtQuery` | `dotnet test --solution Recall.slnx` |

Run all frontend commands in `frontend/`.

Where the tests go:

- A frontend unit test is `*.test.ts` beside the code, or in `frontend/e2e/` for a rule of the stack runner.
- A component test is `*.test.tsx` beside the component.
- A functional test is in `frontend/tests/features/`.
- A stack test is in `frontend/e2e/`.
- A .NET test is in `tests/`. See `docs/backend.md`, section "Tests". For test data, use the `test-entity-graph` skill. For a race test, see `docs/backend.md#race-tests`.

## Access of a Server endpoint

`EndpointAccessSweepTests` calls each HTTP endpoint and MCP tool as callers with no permission and as callers of another tenant. Thus do not write the 403 test or the cross-tenant test of a route value `{id}` for each new endpoint. If the sweep fails, read its message and `EndpointAccessSweepTests`. If the handler has no permission check, add the check (see "Permission checks" in `docs/backend/features-and-cqrs.md`). If each member can use the endpoint with no permission, add it to `OpenToEachMember` in the sweep with the reason.

The sweep does not check a reference to a record in a request body, a query value, or another tool argument, for example `tenantId`. For such a reference, write a cross-tenant test in the tests of the feature.

The sweep checks the permission of each endpoint, not of each DTO field. For a field with data of another permission, write the test of rule 12 of DTOs in `docs/backend/dtos-and-mappings.md`.

## When to run each Playwright suite

`pnpm test:e2e` (functional):

- Run it after each change in `frontend/src`. It needs no stack. It builds the SPA first, and the full suite takes about 6 minutes on 4 cores, so run the spec files of the change first, for example `pnpm test:e2e tests/features/journal`.
- To run one of the two CI shards locally, add `--shard=1/2`.
- It mocks the Server. Thus it cannot find a fault in the Server or the IdP.

`pnpm test:e2e:stack` (stack):

- Run it after a change to the login of the Server, the AppHost, an auth provider, the token check of the Server, `frontend/vite.config.ts`, or the login code of the SPA.
- It needs a running stack. Start the stack and wait for `server` and `webfrontend` first. Use the `aspire-cli` skill.
- It tests the provider of the running stack only. For the full procedure and the variables, read the "E2E tests" section of `docs/authentication.md`.

Examples:

| Change | Run |
|---|---|
| A new column on a page, or a new filter | `pnpm test:e2e` |
| A new query hook or an error toast | `pnpm test` and `pnpm test:e2e` |
| A new auth provider, or a change to the cookie or the refresh of the Server | `pnpm test:e2e:stack` against that provider |
| A change to the `/api` proxy of the Vite dev server | Both Playwright suites |
| A new text field that a list filters with `@=*` | An integration test with `%`, `_`, `\`, and a quote at an end in the filter value, built with `QueryKitText.Quote`. See `docs/backend.md`, section "Tests" |

## Write a functional test

Read `docs/frontend/testing.md` before you write one. Then do these steps:

1. If the page uses a new response type, add a builder in `frontend/tests/support/builders/`. Take the type from `@/api/generated`.
2. If the page calls a new area of the API, add `frontend/tests/support/api/<area>-api.ts`. Name each method after the answer, for example `listReturns` or `createFails`.
3. In `frontend/tests/features/<feature>/`, add or extend three files: `*.locators.ts`, `*.tasks.ts`, and `*.spec.ts`.
4. Mock each call before the action that causes it. For each value that the page sends (a query parameter, a header, or a body field), read the request back with `api.last`.
5. If a test needs a signed-in user, add `test.use({ actor: as.user('Name') })`.
6. Run `pnpm test:e2e --repeat-each=10`. All runs must pass.
7. Make the test fail once on purpose. Remove the code that the test protects, and make sure that the test fails. Then put the code back.

Obey these rules:

- Each functional test runs in `Pacific/Pago_Pago` (UTC-11). A test tagged `@zone` also runs in `Pacific/Kiritimati` (UTC+14). Tag a test `@zone` only when it checks a date or a time that the page shows or sends.
- The functional suite runs on a production build. A test of what only a development build has, such as the router devtools or a console warning of the router, has the tag `@dev-server` and runs on the dev server.
- A test of a page with no place sets its clock with `instantIn(wallClock, browserZone())` from `@tests/support/clock`.
- A time of a place shows and reads in the zone of the place (`docs/frontend/code-style.md`, section "Dates and times"). Test it with a place in a zone far from the browser, at an instant at which the date of the place is not the browser date or the UTC date. See "Time zones" in `docs/frontend/testing.md`. `date-filter.test.tsx` and `calendar.test.tsx` check this rule for the controls.
- To prove that only N of an element show, read `count()` once. `toHaveCount` retries, and it can pass when an element closes.

## Write a stack test

1. Add the test to `frontend/e2e/auth-flows.spec.ts`.
2. If the feature exists only at some providers, read it from `capabilities` in `frontend/e2e/idps/<name>.json`. Skip the test when the provider does not have the feature, and test the fallback.
3. Start a stack with a provider that has the feature. Run `pnpm test:e2e:stack`.

## Write a component or unit test

- Render a component with `render` from `vitest-browser-react`. To hold a request, use `commands.holdRequests` from `vitest/browser`.
- A test that needs today sets the time with `vi.useFakeTimers({ toFake: ['Date'] })` and `vi.setSystemTime`, as `calendar.test.tsx` does. Make the time from local parts, for example `new Date(2026, 7, 15, 12)`, so that its date is the same in each time zone of the machine.
- See `docs/frontend.md`, section "Commands".

## Finish

Run these commands in `frontend/`. All must pass:

```bash
pnpm build
pnpm lint
pnpm test
pnpm test:e2e
```

If you changed the AppHost or the login code, also run `pnpm test:e2e:stack` against a running stack.

If the change adds a command that checks a rule over other rows, add a race test.

If a test proves a rule of a spec in `docs/specs/`, name the rule ID on the test: `[Property("Rule", "R-1")]` on a .NET test, or the tag `@R-1` on a frontend test. When a slice builds a rule, remove `(later)` from its row. See `docs/specs/TEMPLATE.md`, section "Rules".
