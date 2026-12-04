# Background jobs

Work that does not fit in a request runs as a BackWave job. A job survives a crash and a restart, because its row is in the database of the app. `Recall.Server/Resources/Jobs/` holds the host setup and the one health job. `Recall.Server/Resources/Entrypoints/Jobs/` holds the dashboard and the job tools.

## Rules for a job

1. Write a job as a `[Job("wire-name", Queue = JobHosting.SystemQueue)]` method. The wire name stays the same for the life of the job, because a row in the database names it. When the [contract freeze](../backend.md#freeze-the-released-contracts) is on, a test fails on a removed wire name.
2. A payload holds IDs only. BackWave stores a payload as plain text, and the Owner can read a job row. The job reads the text from the database. `JobPayloadTests` refuses a job parameter that is a `string` with a name other than `id` or a name that does not end in `Id`, and each type that is not an ID.
3. A job has no caller. Open a scope with `IServiceScopeFactory.CreateSystemScope()`, because a plain scope sees no tenant, so the query filters hide each row. A job that works on a journal opens `CreateJournalScope(new JournalOwner(userId, tenantId))`, because a system scope sees no journal. `JournalScopeUseTests` allows this call only in the job folders of Sessions, Recordings, and Summaries.
4. A job can run more than one time. A crash after the work and before the commit of the job row runs the work again. Make the work idempotent.
5. A job honors its `CancellationToken`. The token ends at the moment the host begins to stop, so a job cannot use the stop to finish its work. The next 4.8 s are for the job to unwind and for BackWave to give back the leases. A job that has not stopped after that keeps its lease until the lease ends, and a later start runs it again.
6. Do not rely on an exception message. `JobFailureFilter` wraps each job, so BackWave records the type and the stack frames of a thrown exception, and no message and no inner exception. The job row, the job history, the span, the support bundle, and the dashboard get only this. `Telemetry.MarkFailed` obeys the same rule for each child span inside a job, such as a MediatR request or a SQL command. To show a text to the Owner, throw `JobSafeTextException` with a text that holds no user text. The filter does not cover three things. The span of the HTTP client holds the URL and the exception of the call, with the text of .NET, so a job puts no user text in a URL. `SqlSpanInterceptor` copies the SQL text into `db.query.text`, so a job sends each value as a parameter and puts no literal in its SQL. A log line is yours, so job code logs the type of an exception and not its message. `JobLogTests` fails on job code that passes an exception or its message to a log, and it allows a `JobFailureException` that keeps the stack frames.
7. Each claim counts an attempt, also when the host stops during the job or the process dies. `[Retry(...)]` applies only to a job that throws. A lease that comes back, from a stop or from a lease that lapsed, obeys the retry policy of the worker group, and the default of this policy is 10 attempts. BackWave dead-letters such a job at attempt 10, whatever its `[Retry]` says, with the cause `Lease relinquished on attempt 10 (attempt ceiling reached)` or `Lease expired on attempt 10 (attempt ceiling reached)`. Measured on the health job with `[Retry(3, 2, 2)]`: after three stops during the job, it was scheduled again at attempt 3, and it went to the dead letters at the stop on attempt 10. A kill at attempt 3 ran the job again about 70 s later as attempt 4, and a kill at attempt 10 sent it to the dead letters about 60 s after the next start. So if a person can give a job that makes the server process exit, such as an out-of-memory stop or a native crash, this job gets 10 attempts, and the server restarts up to 10 times. The gap between two attempts is the lease of 60 s plus the backoff of the policy, which grows from about 70 s at attempt 3 to about 6 minutes at attempt 9, so the 10 attempts take about 22 minutes. The Owner requeues a dead-letter job at `/backwave/failures`.
8. Keep the default of 10 attempts, with a backoff to 5 minutes, for a job that can run longer than a restart interval. R9 and R11 use this default for a transcription job or a long model call, and they save their progress, so that each attempt continues the work. Set `[Retry(maxAttempts, backoffSeconds...)]` only for a short job where the default does not fit. The one exception is the cloud transcription job, which sets longer waits to outlast an outage of a provider. `[Retry]` changes only the wait after a throw, so a lease that comes back still obeys the default.

## Enqueue a job

To write rows and enqueue a job as one unit, use `AppDbContext.SaveAndEnqueueAsync`. It runs the handlers of the domain events first, then it opens one transaction for the changes, the audit entries, and the enqueue. The callback gets a `JobEnqueuer` that is bound to that transaction:

<!-- code: tests/Recall.IntegrationTests/Jobs/SaveAndEnqueueTests.cs -->
```csharp
await db.SaveAndEnqueueAsync(async (jobs, ct) =>
    jobId = await jobs.EnqueueAsync(new SystemHealth(), DateTimeOffset.UtcNow.AddDays(1), ct));
```

If the save, the enqueue, or the commit fails, neither the rows nor the job stay. The context then refuses each later save, as after each failed save. `SaveChangesAsync` still refuses a transaction that you opened.

A worker sees a job that this path committed at its next poll, not at once, because the commit of a caller wakes no worker.

Inside the callback, do no BackWave work other than the enqueuer. A BackWave call with its own connection waits for the write lock that this save holds, so each other save waits for up to 30 s. Only the code in `Resources/Jobs/` takes a `BackWaveClient`. `JobClientUseTests` fails on a field or a parameter of that type in other code, and it cannot see a call of `GetRequiredService<BackWaveClient>()`. The first use of the store migrates the job tables on its own connection, so `SaveAndEnqueueAsync` makes the store ready before it opens its transaction.

If the job store has a fault, `SaveAndEnqueueAsync` throws before it saves, and the rows do not stay. A feature that must keep the text of a person when the jobs are off saves the text first with `SaveChangesAsync`, then enqueues in a second save. A Cleanup keeps no text in its request, so it uses the transactional path. R11 makes this choice for its audio.

## The host

| Setting | Value | Why |
|---|---|---|
| Store | The SQLite file of the app, tables `backwave_*`, `AutoMigrate` on, busy timeout 30 s | One file holds the rows and the jobs, so one transaction holds both. The busy timeout is the one that the app connections use. |
| Worker groups | `system`, on the queue `system`. `cleanup`, on the queues `cleanup-0` to `cleanup-7`, with `PoolSize = 24`, for each call to a model provider: a Cleanup and a cloud transcription. `transcription`, on the queue `transcription`, with `PoolSize = 1`. `summaries`, on the queues `summaries-0` to `summaries-3`, with `PoolSize = 4` and a limit of 1 job in each queue | A model can hang for minutes, so a Cleanup has its own group and does not delay a system job. One transcription runs at a time, because it needs more than 1 GB, and a long transcription does not delay a Cleanup. A tenant puts each Summary job in the queue of its hash, and a queue runs one job at a time. So two runs of one Summary never call a provider at the same time, a tenant with a slow provider holds one Summary worker at most, and a nightly refresh does not delay a Cleanup. |
| Cleanup queues | 8 queues, each with a limit of 3 jobs at once. The group shares its claims equally over the queues (`DispatchPolicy.Weighted`). A start reads the Cleanups that have not ended, in the turn of the writer line. A tenant with such a Cleanup keeps its queue. Another tenant takes the queue with the fewest Cleanups that have not ended, and the queue of its hash on a tie (`CleanupQueues.Pick`). So it takes a free queue while one is free, and when each queue is in use, a queue with a free slot before the queue of a hung tenant | A tenant with a hung provider holds 3 of 24 workers. The pool has room for each queue at its limit, so a queue that is full takes no worker from another queue. Two tenants share a queue only when more than 8 tenants have Cleanups that have not ended. When the pick took the hash queue at that point, a new tenant on the release image waited behind a hung tenant with 14 of 24 workers free. With a hash only, a pair of tenants shared a queue 1 time in 8, and on the release image a run of the second tenant waited 9.9 min behind a hung provider of the first. The read is part of a start and not of a claim, so the limits and the claims do not change. A limit of 2 was too small: on the release image, a burst of 100 Cleanups in one tenant had a p95 of 2161 ms from the enqueue to the stored text, over the limit of 2 s. At a limit of 3, the p95 of five such bursts was 980 to 1420 ms, and 1047 to 1513 ms with the read before the pick. `QueueLimits` writes each limit at the start, before a worker group can claim, and only when it is not in place. So a limit that the Owner changes on the dashboard goes back at the next start. |
| `Jobs__PollSeconds` | 1 | A transactional enqueue waits for one poll, and a person waits for a Cleanup to begin. On the release image, with a click at a random moment, the first provider call came 485 to 578 ms (p50) and 975 to 988 ms (p95) after the start at 1 s, and 2808 ms and 4825 ms at 5 s. A click just after another run ends waits for about one whole poll, 950 to 970 ms (p50) at 1 s. An idle poll writes nothing: at 1 s, 5 s, and 30 s, an idle server wrote no byte to the database, the WAL, or the `-shm` file in 15 minutes. |
| `MaintenanceInterval` | 5 s, the BackWave default | The sweep that ends a lapsed lease writes nothing when no lease has lapsed. |
| `LeaseDuration` | 60 s, the BackWave default | The job of a killed process runs again after its lease ends, the next sweep, its retry backoff, and the next poll. For the health job that took about 70 s. After a clean stop it runs at the next start. |
| `HostOptions.ServicesStopConcurrently` | true | The web host waits for each open request. With a stop in series, the workers would stop after that and could give back no job. |
| `HostOptions.ShutdownTimeout` | 8 s | `docker stop` kills the process after 10 s. The telemetry files flush after the host stops. |
| `ShutdownBudget` | 6 s | BackWave clamps it to 4/5 of the host timeout. The token of a job ends when the stop begins. The budget does not give a job more time to work. It gives a job about 4.8 s to unwind, and BackWave the rest to give back the leases. |
| `KeepSucceeded` | 14 days | The dashboard shows a finished job for as long as a dead-letter job. |

`/health` includes `JobHostHealthCheck`, which reads memory only. A store fault that is not transient, such as a full disk, a lost table, or a schema that the adapter refuses, stops the jobs until the next start. BackWave has no call that restarts a worker group: `WorkerGroupService` is internal and a halt has no clear path. The journal stays up. `/health` answers 503 with a body that says the jobs stopped and names the worker group and the type of the fault, and the server logs one line at the level `Fatal` that says to restart. See [The background jobs stopped](../troubleshooting.md#the-background-jobs-stopped). A lock or a fault at the start does not stop the boot, because `JobHostWatch` uses the store behind the start of the host. A skew in the version number is not a fault: BackWave migrates a lower version or a text, and it logs a warning for a higher version. A skew that the migration cannot fix is a fault, and the test `a_fault_in_the_job_store_at_the_boot...` gives one.

The host enqueues one `system-health` job at each start. A recurring schedule would write to the disk at each run and wake the disk of a NAS. `Jobs__HealthJob__HoldSeconds` keeps the job in its run, and `Jobs__HealthJob__FailOnPurpose` makes it fail, so a check of the host can kill a process during a job or fill the dead-letter list. These two settings work only in `Development` and in the test environments. `Jobs__RunWorkers=false` gives a test host no worker. It also works only in these environments.

BackWave starts a span for each poll. `QuietSpanFilter` drops the span of each poll whose claim finished, so an idle server writes no span to `telemetry/`. A poll whose claim throws has no `backwave.claimed_count` tag and keeps its span. The BackWave metrics add about 2 KB to each metric export, which runs each hour with or without BackWave.

## Telemetry of a job

Each attempt of a job is a BackWave span named `process <queue>`, with the job ID in `messaging.message.id`. See [telemetry](../telemetry.md#background-jobs).

- The request that enqueues a job puts the job ID in `app.job_id` on its span, and adds a `job.enqueued` event with `app.job_id` for each job. A span that enqueues more than one job keeps the last ID in the tag, so search the events for the other jobs. An event stays on the span when its enqueue rolls back, for example when a save loses a race and runs again, so a `job.enqueued` event can name a job that the store does not have. `StartCleanup` adds `app.cleanup_run_id`, and `GenerateSummary` adds `app.summary_run_id`. So a search for the job ID finds the request and the job.
- The job span gets the IDs of its entities when the job starts: `app.session_id` and `app.cleanup_run_id` for a Cleanup, `app.summary_id` and `app.summary_run_id` for a Summary run, `app.user_id` for a nightly refresh, and `app.recording_id` for a transcription.
- Each call to a model provider is a child span of the job span, named `chat <model>` or `transcription <model>`. See [model providers](model-providers.md#telemetry-of-a-call).
- A failed attempt and a failed run of a Cleanup, a Summary, or a transcription each log one line at `Warning`. The kind of the failure and the HTTP status are separate properties (`ProviderFailureKind`, `ProviderStatusCode`, `CleanupFailure`, `Problem`). A good attempt logs at `Information`.
- `app.cleanups.ended`, `app.summaries.ended`, and `app.transcriptions.ended` count each run that ends, tagged with its outcome: `Completed` or the closed reason. A transcription also has `app.recording.engine`.
- An exception that the job did not plan for, so not `JobSafeTextException`, gives one `Error` line from `JobFailureFilter` with `JobId`, `JobName`, `Attempt`, and the type and frames of the exception, and one count of `app.errors`. When a span inside the job already counted the exception, the filter does not count it again.
- A hosted service, such as `AuthSweepService`, `RecordingSweep`, `CleanupJobWatch`, `SummaryJobWatch`, `SummaryScheduleSync`, `KeyRingWatch`, or `QueueLimits`, starts a root trace only for a run that does work or fails. An idle tick writes no span and no line. A watch that fails at each tick logs one `Warning` for the streak, and one `Information` line when it works again. A job whose run `CleanupJobWatch` or `SummaryJobWatch` cannot end gives one trace, one `Warning` with the exception, and one count of `app.errors`. The tries after it send no telemetry until the end works or the fault is of a new type, which gives a new trace, `Warning`, and count. Two fault types that take turns thus give a trace at each tick, and the trace of a fault in a streak has no child spans.

## The dashboard

The dashboard is at `/backwave`. `JobDashboard` lets only the Owner see it or act in it. It reads the Owner through `IOwnerGuard`, the rule that the support bundle uses. A page that is refused is a 403 with a short page that has a link to sign in, so a person whose cookie ended can get back. The session cookie is SameSite=Strict, so the redirect after a click at a provider on another site comes with no cookie. That refusal reloads once after 1 s, and the reload sends the cookie. A browser sends `Sec-Fetch-Site` only on https or on localhost, so on plain http a person reloads the page by hand. A write action by a person who is not the Owner gets the same page, with no reload. A write action with a bad antiforgery token is a 400 with an empty body from BackWave. A refused live request is a 403 with an empty body, because a script reads it and no person does.

BackWave checks the permission only at the start of a request, and a live page holds one request open. `JobDashboard.LiveStreamLimit` ends this request after 30 s, and at once when the host stops. The browser then opens a new request, and this checks the Owner again. So a person who lost the role or signed out gets no new job data after at most 30 s. The open page shows no notice, and the job data that it already shows stays on the screen until the person leaves the page or acts on it. A stop of the host does not wait for a live page.

`UseJobDashboardAnswerHeaders` sets the headers of each answer under `/backwave`, for each role and each cookie state, and for a fault: `X-Frame-Options: DENY`, `Cache-Control: no-store`, also on the live stream, and a CSP with `frame-ancestors 'none'`. Thus another app on the same site cannot frame the dashboard and get a click on an action. The session cookie does not stop this, because `SameSite=Strict` lets a same-site frame send it. The page of the dashboard needs `'unsafe-inline'` for scripts and styles, because BackWave writes them inline. This is the only path with this exception: the SPA and the refusal page keep their stricter policies.

If the dashboard throws, for example because a job table is lost, `JobDashboardFaultPage` answers a 500 with a plain page, and not a problem document. It answers each fault under `/backwave`, so the page does not say that the jobs stopped. It says to open `/health`, and to do the steps of [The background jobs stopped](../troubleshooting.md#the-background-jobs-stopped) if `/health` says so. It holds no text of the exception. The log keeps the exception.

`AddBackWaveDashboardMetrics()` adds the throughput panel of the overview. It keeps a bounded buffer in memory and writes nothing to the disk.

A browser that opens the page sends no `X-CSRF` header, so `AppSessionHandler` accepts a session cookie on this path with no header. The session cookie is `SameSite=Strict`, and BackWave checks an antiforgery token on each write.

## The job tools

`JobMcp` serves the MCP server of BackWave Pro at `/backwave-mcp`. It is a separate server from the journal tools at `/mcp`, with its own server info and its own tools. Only the Owner can use it.

To connect Claude Code:

1. In the SPA, go to Settings > Personal access tokens, and choose New token.
2. Select Use the job tools. Only the Owner sees this option. Copy the token.
3. Run this command, with the token in `RECALL_PAT`:

```bash
claude mcp add --transport http backwave https://<host>/backwave-mcp --header "Authorization: Bearer $RECALL_PAT"
```

The Owner can:

- Read the jobs, their history and dependencies, the queues and their depths, the schedules, the workflows, the failures, the dead letters of the observers, and the BackWave audit records.
- Requeue a job with `requeue_job`. BackWave records the user ID of the Owner as the actor.

The Owner cannot:

- Cancel a job or a workflow, pause or resume a queue, set a concurrency limit, or trigger a schedule. These tools are not in `tools/list`, and a call gets a tool error. Use the dashboard for these actions.
- Read the payload or the output of a job. `get_job_payload` and `get_job_output` are not in `tools/list`, because a payload can hold journal text.

The path takes a bearer credential only: a personal access token with the job tools, or a native session of the Owner. A session cookie gets 401, also with `X-CSRF: 1`. A request with no credential gets 401 with a `Bearer` challenge. `JobOwnerCheck` runs the Owner check on each request, so a token whose person stops being the Owner sees no tool on its next request. A token without the job tools, a token of a person who is not the Owner, and each other caller see no tool and run none. The rules are PAT-21 in [the spec of personal access tokens](../specs/personal-access-tokens.md).

## The license

BackWave is under the PolyForm Shield License 1.0.0, which needs each copy to carry the terms and the Required Notice. `Recall.Server/ThirdPartyNotices/BackWave/LICENSE.md` is the file of the package, byte for byte. `dotnet publish` copies it to `ThirdPartyNotices/BackWave/LICENSE.md` in its output, so the image has it at `/app/ThirdPartyNotices/BackWave/LICENSE.md`. BackWave.Pro, which serves the job tools, is under its own license. `Recall.Server/ThirdPartyNotices/BackWave.Pro/LICENSE-PRO.md` is the file of that package, byte for byte, and the image has it at `/app/ThirdPartyNotices/BackWave.Pro/LICENSE-PRO.md`. Replace both files when the version of BackWave changes.

## The Cleanup job

`CleanupJob` is the job of a Cleanup. Its payload holds four IDs: the Session, its owner, its tenant, and the run. It reads the words at each claim with `CreateJournalScope`, which is the only way to read a Session with no signed-in owner.

`CleanupAttempt` decides each step, and it reads no state outside its arguments:

- A job whose run is not the current run of the Session does nothing. So a second claim after a result, or a job of an older run, stores nothing and calls no model provider.
- A model provider that refuses, or an answer that the app cannot use, ends the run at once. The job then ends as a success, because a new claim cannot change the answer.
- A model provider that is unavailable throws `JobSafeTextException`, which holds only safe text, and the job tries again by rule 7.
- A call has the limits of [model providers](model-providers.md#limits-of-a-call). A hung provider ends a run in about 19 minutes. All tries of one run share a limit of 40 minutes, counted from the first claim, so a wait in the queue does not count.
- A person can stop a run with `POST /sessions/{id}/cleanup/stop`. The route commits `CleanupFailure.Stopped` first, and then `RunningCleanups` ends the call. A result that comes after this changes nothing, because the run is no longer the current run. Raw and Cleaned stay as they are, and a new run can start. `RunningCleanups` is in memory, because one process serves the page and runs the jobs. After a restart no call runs, and the stored state makes the next claim do nothing.
- `CleanupAttempt.MaxProviderCalls` is 6. Claim 7 ends the run as `Interrupted` with no call. A job that makes the server exit counts one attempt at each claim, by rule 7, so this limit also ends a job that kills each worker, before the group limit of 10.

`CleanupJobWatch` handles a job that stops with no result, such as one on the dead-letter list. It reads the job store each 30 s and writes nothing unless it finds such a job. It ends such a run with `FailCleanupRun`. It does not use a BackWave transition observer, because `ClaimObserverDeliveriesAsync` runs an UPDATE at each claim, and so an idle server would write to the disk.

## The Summary jobs

`SummaryJobs` holds two jobs. Each job of a tenant goes to the queue `SummaryQueues.Of(tenantId)`, one of `summaries-0` to `summaries-3`, and `QueueLimits` sets a limit of 1 job in each queue. So the Summary jobs of one tenant run one at a time, and the first open of a Year in one tenant, one call for each Day, does not hold the Summaries of a tenant in another queue. Two tenants with the same hash share a queue, so one waits while the other runs. A Cleanup picks the least-used queue, because a hung Cleanup holds its queue for minutes. A Summary job ends sooner: a provider that refuses its key or gives no words fails each later run of the claim with no call, so a slow provider holds its queue for one call, not one call for each Day. If many tenants share an install, add queues or pick the least-used queue as `CleanupQueues.Pick` does.

- `summary-run` makes the Summary that a person opened with `POST /summaries/{period}/{date}/generate`. Its payload holds the Summary, its owner, its tenant, and the run.
- `summaries-refresh` is the nightly job of one User. Its payload holds the User and the tenant.

A Summary row stores only `Generating`, `Ready`, or `Failed`. `Stale` and `Missing` come from the sources at each read. The sources of a Day or a Week are its Sessions with words. A Month reads its Days, a Quarter its Months, and a Year its Quarters. Each Summary stores a fingerprint of its sources: a hash of the ID, the Journaling day, and the two Draft numbers of each Session, and up the chain the hash of each source fingerprint. An edit, a Person rename, a delete, and a move to another day each change the fingerprint, so no event hook marks a Summary stale.

- A request makes the row and the run, and enqueues the job in the same transaction. A period with no sources gets no row, and a row whose sources went away is removed.
- A delete of a Session removes, in the save of the delete, each Summary of the User that is not `Ready` from the sources that stay. Only such a fingerprint proves that the words did not read the deleted Session, because a move to another day or a change of the zone can have put it in any period. So the words of a deleted Session leave the database with the WAL scrub of the delete. The period shows `Missing`, and an open makes it again. A run that fails clears the words of the last ready run, so a `Failed` row holds no words. An edit leaves a `Stale` Summary with its old words until a run ends, because the Revisions of the Session keep the old words too.
- A job whose run is not the current run does nothing. A Summary that is `Ready` with the current fingerprint calls no provider.
- A roll-up first makes each of its source Summaries that is missing, stale, or failed, in the same claim. A source that fails ends the roll-up as `SourceFailed`. Each Summary that is done stays done, so a later claim continues the work.
- An answer that is empty or longer than 20,000 characters ends the run as `BadModelOutput`. A run never stores `Ready` with no words.
- A provider that refuses ends the run at once. A failure of the provider and not of one request (a 401, 403, or 404, an address that the app does not call, no words in time, or a provider that is down on the last claim) also ends each later run of the claim with no call. A 400, 413, or 422 is about one request, so the other runs still call. The nightly job runs a Summary that failed after the other work. A provider that is down makes the job throw `JobSafeTextException`, so BackWave tries again. Claim 6 ends the run as `ProviderUnavailable`, and a claim after 6 ends it as `Interrupted` with no call, before the group limit of 10 of rule 7.
- `SummaryJobWatch` reads the job store each 30 s, as `CleanupJobWatch` does. A Summary job in the dead letters, cancelled, or quarantined ends its runs as `Interrupted`. A run that a job began has the ID of the job in `run_job_id`, so the watch ends the runs of a refresh job too.

`SummarySchedules` keeps one schedule for each User, `summaries-refresh-<userId>`, with `UpsertRecurringAsync` at 03:00 in the time zone of the User, `noOverlap: true`, and `CatchUpPolicy.Coalesce`. An upsert moves the cursor of the schedule to now, so it writes only when the schedule is missing or its zone, cron, or wire name differs. A settings change writes it, and an open of a Summary writes it when it is missing. `SummaryScheduleSync` writes the schedule of each User at the start of a host that runs workers, and removes the schedule of a User that no longer exists.

The nightly job regenerates each Summary that is stale or failed, and makes the Day that ended in the zone of the User when that Day has sources. It does not make a Week, a Month, a Quarter, or a Year that no person opened. With no model provider, or with a key that the server cannot read, it logs the reason and changes nothing. The job still succeeds, so it gets the tag `skipped:NoModelProvider` or `skipped:KeyUnreadable`, and the Jobs page of the dashboard shows the reason next to the job.

## The cloud transcription job

`transcribe-recording-cloud` sends the audio of a Recording to the provider that an Admin chose for audio. Its payload holds the IDs of the Recording, its owner, and its tenant, as the local job does. The key, the audio, and the text stay out of it.

- It runs on the queues of the Cleanup group, on the queue that `CleanupQueues.Pick` gives the tenant. A hung provider of one tenant holds only that queue, and the work of another tenant goes to another queue. `CleanupQueues.UnfinishedAsync` counts the Cleanups and the cloud transcriptions of each tenant together.
- Each part that comes back is saved as a chunk with the sample pointer, so a lease return or a restart sends only the parts after the pointer.
- A provider that is unavailable leaves the Recording Received with `ProviderUnavailable` and throws `JobSafeTextException`, and the job tries again by its `[Retry(10, 60, 300, 600, 900)]`, so the 5 tries span 31 minutes and an outage of half an hour fails no Recording. The claim after the 5th try fails the Recording and calls no provider. `Recording.MaxAttemptsWithoutProgress` ends the tries before the ceiling of 10, as Failed with `ProviderUnavailable`.
- The local job stays on the `transcription` queue with its pool of 1. A job of one engine leaves a Recording of the other engine alone.
