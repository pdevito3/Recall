---
name: verify-recall
description: Launches the Recall stack (Aspire, Server, React SPA) in isolation, drives the web UI in a real Chromium as a user does, and saves screenshots, ARIA snapshots, traces, and network logs as proof. Use to prove that a change works in the real app, to reproduce a bug end to end before a fix, or to check a feature in the feature map.
---

# Verify Recall

The primary surface is the React SPA in a browser, through the Vite dev server, or through the Server with `--preview`. Login uses ZeroFactor, a mock OIDC provider in the stack. To test an interaction with a real IdP, start the stack with `--auth-provider <Name>`.

Other surfaces, not in the feature map yet:

- Swagger UI on the server at `<server https URL>/swagger`. The Playwright spec `frontend/e2e/auth-flows.spec.ts` drives it. This spec runs against the provider of the stack, usually Keycloak. To run it, start a stack with `AuthProvider=Keycloak` (not `launch.sh`), and run `pnpm test:e2e:stack` in `frontend`. See the "E2E tests" section of `docs/authentication.md`.
- The JSON API (`/api/v1/users`, `/api/v1/tenants`). It has no UI. Call it from a logged-in page with `fetch` and the `X-CSRF: 1` header.

Below, `$S` is `.agents/skills/verify-recall`. Set it with `S=.agents/skills/verify-recall` first. Run the scripts in `$S/scripts/` from the checkout root. Each script gives its use in its first lines: `launch.sh` starts the stack, `browse.mjs` runs one recipe, `run-twice.sh` runs each recipe two times, `sweep.sh` runs the sweep, and `cleanup.sh` stops the stack.

## Isolation

- Each checkout can run one stack for its AppHost path. If a stack runs for this checkout and this skill did not start it, `launch.sh` stops with an error. Do not drive that stack and do not stop it. It belongs to the user. Ask the user, or work in a git worktree.
- If you use `--auth-provider DuendeDemo`, the IdP is shared and public. Use only the demo users. Do not change data on it.

## Launch

Start the stack with `$S/scripts/launch.sh`. Add `--auth-provider DuendeDemo` to test a real IdP, or `--preview` to drive the production build. The command blocks until the stack is healthy. A cold start takes about 1 to 3 minutes, so give the command a timeout of 10 minutes. The stack is ready when the output ends with `launch: ready.` and the URLs.

If a resource fails to start or stops, `launch.sh` stops at once and prints the last log lines of that resource. If `launch.sh` fails, run `$S/scripts/cleanup.sh` before you try again. For more log lines, run `dotnet aspire logs <resource> -n 100 --apphost Recall.AppHost` (see the `aspire-cli` skill).

If a container fails with `bind source path does not exist` and the folder is on disk, git probably deleted and wrote the folder again, for example in a branch switch. Docker Desktop can keep an old view of the path for some minutes. Make sure that `docker run --rm -v <path>:/x alpine ls /x` lists the files. Then run `cleanup.sh` and `launch.sh` again.

## Doctor

Run the doctor first, and again each time something looks wrong. It is read-only.

```bash
$S/scripts/doctor.sh
```

## Drive

To prove a feature in the map, run its recipe with `node $S/scripts/browse.mjs $S/recipes/<feature>.mjs`. To prove the whole map, run `$S/scripts/run-twice.sh`. Run `run-twice.sh` on each recipe that you add or change. It ends with `run-twice: PASSED` only when each run passed.

To prove a new change, write a new recipe in the scratch folder of your run (for example `artifacts/verify/<RUN_ID>/recipes/my-change.mjs`).

Recipe rules. Each rule stops a recipe that passes one time and fails on the next run, on the next day, or on a slow machine:

- Find a row by a search, a filter, or an ID that the recipe made. Do not find it by its place on a page or in a sort order, because other rows can come before it.
- Make the data that the recipe needs. Do not expect seed rows, and do not expect a count of rows that the recipe did not make.
- After an action that changes a row, read the row again before the next edit. The response or a reload gives the new `version`.
- Take "today" from the time zone of the data, never from the clock of the machine. A recipe that needs a day books its own data for that day. It does not walk from today, because the seed data does not cover each day, and a time after local midnight may not have come yet at the place.
- Wait for a named ready state with `expect(...)`: a heading, a row, a response, or a button that is enabled again. Never wait a fixed time.
- Do not call `page.screenshot({ fullPage: true })` in a recipe. It keeps the window layout, so the fixed sidebar shows at the scroll offset, in the middle of the image. Call `capture(name)`. For an open dialog, sheet, drawer, popover, or menu, call `capture(name, { fullPage: false })`, because the resize for a full-page screenshot closes a Drawer.

Selector rules:

- Use `getByRole` with the accessible name. Copy the names from the ARIA snapshots (`*.aria.txt`) and from the feature files. Use CSS selectors only where the feature files name them.
- Scope a name that occurs twice. For example, `Add Filter` is a toolbar button and also the submit button of the filter dialog. Use `page.getByRole('dialog', ...)` for the second one.
- The ARIA snapshot joins the text of adjacent elements with spaces. `getByText` does not. If a `getByText` copied from a snapshot finds nothing, match the element with a pattern, or use a `data-slot` handle (`[data-slot="badge"]`, `[data-slot="card"]`).
- To get the API data that the page shows, use `page.waitForResponse` before the action that sends the request.
- To read the ARIA tree of a page that you do not know, call `capture('look')` and read the `.aria.txt` file. Then write the next step.

For interactive exploration, the Playwright MCP server in `.mcp.json` also works. Give it the `web` URL from `stack.json`. Put the final proof in a recipe, because only a recipe gives a repeatable result and saves the evidence in the run directory.

## Data

`browse.mjs` copies the database before each recipe and puts back the rows that the recipe wrote, also after a failure. To look at the rows after a recipe, give `--keep-data`.

A row that the restore put back has its old values again, also its `version`. The next recipe reads its rows from the page, so it gets that version.

The copy, the restore, and `data.changes` leave out the `backwave_*` tables, because the job server writes them on its own clock. A job row that a recipe queues stays after the restore, also when the restore removes its Session. Do not assert a count of job rows across runs.

The restore changes only rows. The server keeps a cache of the tenant of each user for up to 30 minutes. A login on a restored database makes a new user ID, so the next run reads no old answer from that cache. A recipe that keeps the same user with `--keep-data` and changes its tenant can still read an old answer. Run `dotnet aspire resource server restart --apphost Recall.AppHost` after such a recipe.

Do not drive the stack with the Playwright MCP server while a recipe runs, because the restore of the recipe deletes the rows that it did not write.

## Production build

A `--preview` stack serves the build of its launch and does not reload. After a frontend change, launch it again.

Before a release, and after a change to a shared component in `frontend/src/components/ui/`, launch with `--preview` and run `run-twice.sh`.

## Evidence

Proof standards:

- Drive the real user path: click the buttons and links that a user clicks. Do not set React state, call internal functions, or use test-only endpoints.
- Capture the action and the result. A recipe needs a capture before and after the change of state, not only the last screen.
- Prove side effects next to the visible result. Examples: the HTTP status and the JSON of the API response, the `recall` session cookie, the `ui-theme` value in `localStorage`.
- Compare the screen with the data. For example, each row of a list must show the values of its API row, not only the right count of rows.
- Read `console.log` and `network.log` after each run. These lines are normal: the 401 lines from the anonymous probes that a recipe makes on purpose, the 404 lines of `GET /api/v1/users/by-identifier/{sub}` for a user with no user record, and, with DuendeDemo, the iframe `sandbox` warning from the Duende pages. Report each other error, even if the recipe passed.
- Run the sweep on each recipe that your change touches. Then look at the screenshots with [ui-review.md](ui-review.md). Report each fault, even if it is not part of your change.
- Read each message on the screen: each alert, toast, field error, and dialog text. Report a message that breaks a rule of [docs/messages.md](../../../docs/messages.md), for example one that shows a code such as `manage_users`, an ID, or a 24-hour time next to a 12-hour field.
- Do not mock the app. ZeroFactor is a mock IdP, but it gives real OIDC tokens. The Server validates them as it validates the tokens of any other provider. The Duende demo IdP is the only external system.

## Sweep

Run `$S/scripts/sweep.sh <recipe.mjs>` on each recipe that your change touches. It prints `sweep: PASSED` or `sweep: FAILED`.

An overlay capture (`{ fullPage: false }`) gets only the window size of the recipe. Give the recipe the width that you want to check, for example 1280 px for a dialog, because at 320 px a dialog shows as a bottom sheet.

The sweep cannot tell whether a press or a focus shows the full text of an element that ends with an ellipsis. When it passes an ellipsis, press the element and look.

Add a key to `nameKeys` of `sweep.mjs` when a new field shows a name or a text that the user writes. A recipe that compares an API answer with a literal value that it sent fails under the sweep. In a recipe for the sweep, find a row by its ID and compare the screen with the API answer, not with the literal.

If the sweep reports `list grows past its max height`, give the React Aria `Popover` a `maxHeight`, not a `max-h-*` class.

The sweep checks the focus only at the end of each step. Make a step for each action that can move the focus.

## Provider lab

`$S/lab/lab.sh` starts real OIDC providers in containers, for a change that needs more than the mock IdP of the stack. It runs on macOS only.

1. Run `$S/lab/lab.sh up`. It starts the providers and waits for each one.
2. Run `$S/lab/lab.sh env`. It prints `export` lines for a Server on port 24000. A Caddy TLS proxy serves that Server at `https://recall.localhost:24443`. The output holds secrets, so do not save it in a file or in the repository.
3. For Pocket ID, which has no passwords, run `$S/lab/lab.sh pocket-login-url alice` to get a one-time login URL.

Keycloak has `alice` and `bob`, and Authelia has `alice`. Their password is `LAB_PASSWORD`. Stop the lab with `down` before you finish. Authelia needs the name `auth.recall.localhost`, and `recall.localhost` is a loopback name in Chromium.

## Cleanup

Stop the stack with `$S/scripts/cleanup.sh` before you finish, also after a failed attempt. It stops only the stack that `launch.sh` started.

Do not kill processes by name (`dotnet`, `node`, `vite`, `aspire`, `Recall.AppHost`). Other worktrees and the user run the same processes.

## Feature map

The feature map is in `features/`. Read `features/README.md` first. Each feature file gives the user entry points and the preconditions, and its recipe gives the steps and the observable proof. When a change touches a mapped feature, prove each entry point that the file lists. When you add a user-facing feature, add a feature file and a recipe for it.
