---
name: aspire-cli
description: Starts, stops, and drives the full stack with the Aspire CLI. Use to run the app (in a worktree, always isolated), to find the URLs of a running stack, to wait for a resource, to read console logs, or to restart or rebuild a resource. For OpenTelemetry logs, spans, and traces, use aspire-telemetry.
---

# Aspire CLI

## Isolation

An isolated run (`--isolated`) gives the stack its own copy of everything that can conflict:

| Item | Normal run | Isolated run |
|---|---|---|
| Ports of the dashboard, the server, Vite, and the auth containers | Fixed. See the port table in `README.md`. | Random |
| User secrets | The AppHost secrets | A copy, deleted at the end of the run |
| Data files (`recall.db`, `files/`) | `.data` of the checkout, or `RECALL_DATA_DIR` | A new temp directory, or `RECALL_DATA_DIR`. The data is empty at each start. |
| Postgres data of an auth provider with its own Postgres | A volume for each checkout path | No volume. The data is empty at each start. |

Thus a worktree run never shares a port or a database with another run. The Docker images, the NuGet and pnpm caches, and the Duende demo identity server stay shared.

An isolated run starts with an empty database. The server applies the migrations at startup. Make sure that the test data that you need is created by your steps, not by an earlier run. Aspire deletes the database volume when the stack stops.

For a Playwright run against an isolated stack, set `BASE_URL` to the `webfrontend` URL and `SERVER_URL` to the `server` https URL.

## Start

1. Select the run mode. In a git worktree, always use `--isolated`. In the main checkout, use `--isolated` when another stack runs at the same time.
2. Start the stack in the background from the checkout root:

   ```bash
   dotnet aspire start --isolated --non-interactive --apphost Recall.AppHost
   ```

3. Wait for the server.

   ```bash
   dotnet aspire wait server --apphost Recall.AppHost
   dotnet aspire wait webfrontend --apphost Recall.AppHost
   ```

4. Get the URLs. The app URL is the `webfrontend` URL. The dashboard URL is in the `dotnet aspire ps` output.

   ```bash
   dotnet aspire describe --apphost Recall.AppHost
   ```

The step is done when `dotnet aspire describe` shows each resource as running and healthy.

## Select the AppHost

Each command (except `ps`) selects the AppHost under the current directory. The worktrees are in `.claude/worktrees/`, under the main checkout. Thus, from the main checkout, a worktree stack is also under the current directory. With two candidates, a non-interactive command stops with an error.

Always add `--apphost Recall.AppHost` and run the command from the root of your checkout. The path then names exactly one stack.

## Code changes

| You changed | Do |
|---|---|
| Frontend code | Nothing. Vite reloads the page. |
| Server code | `dotnet aspire resource server rebuild --apphost Recall.AppHost` |
| `AppHost.cs` or another AppHost file | Stop the stack, then start it again |

## Stop

Stop your stack before you finish. The step is done when `dotnet aspire ps` does not show your AppHost path.

```bash
dotnet aspire stop --apphost Recall.AppHost
```

Stop only the stack of your checkout. Other stacks belong to other worktrees or to the user.
