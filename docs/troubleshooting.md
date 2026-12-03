# Troubleshooting

This page is for a person who runs Recall on their own machine, with no log service. The server keeps its logs and its telemetry in files beside its database, so you can read each failure there. For the file formats and the limits, see [Files](telemetry.md#files) in the telemetry doc.

In the image, the files are in these folders:

| Folder | Content |
|---|---|
| `/data/logs` | The logs, in `recall-<date>.jsonl` |
| `/data/telemetry` | The spans, in `traces-<date>.jsonl`, and the metrics, in `metrics-<date>.jsonl` |

In a process run, the folders are beside the database that `ConnectionStrings__appdb` names. The files have owner-only modes, so read them as the account that runs the server.

## Find a failed request

1. Find the log of the request. The server writes one log for each request, and a status of 500 or more has the level `Error`.

   ```bash
   grep '"@l":"Error"' /data/logs/recall-*.jsonl
   grep '"RequestPath":"/api/v1/users"' /data/logs/recall-*.jsonl
   ```

   Each line has the status in `StatusCode` and the trace id in `@tr`. A problem response from the server has the same trace id in its `traceId` field, between the two dashes after `00`.

   When a person sends the reference that the SPA shows with a server fault, that reference is the first 8 characters of the trace id. The Copy button gives the whole trace id. A search for the 8 characters finds the request:

   ```bash
   grep '"@tr":"<reference>' /data/logs/recall-*.jsonl
   ```

2. Find each log and each span of that trace.

   ```bash
   grep '"@tr":"<trace id>"' /data/logs/recall-*.jsonl
   grep '"traceId":"<trace id>"' /data/telemetry/traces-*.jsonl
   ```

   Each span line has `name`, `durationMs`, `status`, `parentSpanId`, and `tags`. The span with the `Error` status and with no failed child is the cause. A span keeps its data until the batch writes it, so a span of the last 5 seconds may not be there yet.

## The server stops at startup

The server writes the cause to its console, and not to a file, because the data folder may not take a file. Run `docker compose logs` to read the console of the image.

| The line | The cause | What to do |
|---|---|---|
| `The data directory <path> is not writable...` | The account of the server cannot write to the data folder, or the volume is read-only. | Mount the volume for writing, and give its owner to the account of the server. Then start the server again. |
| `The setting FileTelemetry:<name> is <value>, and its least value is <least>...` | A limit of the log and telemetry files is too small. | Correct the setting. Then start the server again. |
| `The setting FileTelemetry:<name> is <value>, and its largest value is <most>...` | A limit of the log and telemetry files is too large. | Correct the setting. Then start the server again. |
| `Failed to convert configuration value '<value>' at 'FileTelemetry:<name>'... Correct it, and start the server again.` | A limit of the log and telemetry files is not a whole number in the range of its type. | Correct the setting. Then start the server again. |
| `The setting FileTelemetry:<name> is missing. Correct it, and start the server again.` | The section `FileTelemetry` has only some of its settings. | Add the setting, or remove the whole section. Then start the server again. |

With no `FileTelemetry` section, the server starts, writes no log file and no telemetry file, and gives no warning. See [Files](telemetry.md#files).

## The file store hangs

The server keeps running when a write to the file store hangs. It logs `did not finish` at the level `Error`. The disk or the network share is the likely cause.

Check the disk. When the write finishes, the server logs `takes writes again`, and you do not need to restart it.

## The disk is full

The server keeps its logs and its telemetry to about 460 MiB, and a full disk does not stop a request by itself. The database and the file store still need room, so a save fails with an error at the caller. Do these steps:

1. Run `df -h /data` and `du -sh /data/*` to find what holds the space.
2. Make room on the volume. You can delete old files in `/data/logs` and `/data/telemetry` while the server runs. Do not delete `recall.db`, its `-wal` file, or the `keys` folder.
3. If `/health` answers 503 and says `The background jobs stopped`, restart the server. The journal does not need a restart, but no job of a stopped group runs until then. See [The background jobs stopped](#the-background-jobs-stopped).

## The key ring changed

`/health` answers with `Degraded` and says `The key ring changed` or `The key folder takes no write`. The model providers page shows these words while a saved key is unreadable or the folder takes no write. `/health` looks at the key ring when the server starts, so after you enter each key again, the page clears at once and `/health` clears at the next start. Until then the probe of the image fails, and `docker compose ps` shows `unhealthy`, but the journal still works. A restore with no saved key warns in `/health` at one start only, and there is no key to enter.

- `The key ring changed` means that the database holds values that this key ring cannot read. A restore without `/data/keys` causes this. Restore the `keys` folder from the same backup as the database, or enter each API key of a model provider and each client secret of a login provider again.
- `The key folder takes no write` means that the server cannot save a key ring in `/data/keys`. The server then makes a new ring at the next start, and each saved API key stops working. Make the folder writable, and restart the server.

## A Cleanup failed

The Session shows a closed reason, and the words of the model provider are not stored. Open the model providers page and press **Test**. It shows the message of the model provider, with the key removed. An Anthropic key that has no workspace needs a workspace ID, and Recall does not send one yet, so use a key of a workspace.

To find the run in the telemetry, search the logs for `Warning` lines with the ID of the Session in `SessionId`. The line names the kind of the failure and the HTTP status of the provider, and never the words of the provider. The span of `StartCleanup` has the job ID in `app.job_id`. The span of the job has the same ID in `messaging.message.id`, and its child span `chat <model>` has the failure kind in `error.type`.

A job that failed with an exception that the server did not plan for logs one line at the level `Error` that names the job ID, the job name, and the attempt. Send a support bundle with this line.

## The background jobs stopped

A store fault that is not transient, such as a full disk, stops the background jobs and leaves the journal up. `/health` answers 503, and its body starts with `Unhealthy` and says `The background jobs stopped`. The log has one line at the level `Fatal` with the same text. The job pages at `/backwave` can show `The job pages cannot open`. A person can still read and write in the journal. Text that waits for a job, such as a transcript, waits until the jobs run again.

The server cannot restart the jobs by itself. Do these steps:

1. Fix the cause. For a full disk, see [The disk is full](#the-disk-is-full).
2. Restart the server with `docker compose restart`. A job that was running runs again.
3. Open `/health`. It answers 200 when the jobs run.
4. If `/health` answers 503 again and names `SqliteException` or `InvalidOperationException`, the cause can be a disk that is still full, a damaged file, or a lost job table. Check the first two first. If the disk has room and `docker compose logs` does not show `database disk image is malformed`, do these steps. The image has no `sqlite3`, so the steps use a small container that opens the `/data` volume.
   1. Stop the server with `docker compose stop`.
   2. Find the name of the volume with `docker volume ls`. If `/data` is a folder of the host, use the path of this folder in place of the name.
   3. Run this command with the name of your volume. It copies `recall.db` and its side files to the folder `before-repair` in the volume, and then clears the version of the job tables.

      ```
      docker run --rm -v <volume>:/data alpine sh -c 'apk add --no-cache sqlite && mkdir /data/before-repair && cp /data/recall.db* /data/before-repair/ && sqlite3 /data/recall.db "DELETE FROM backwave_schema_version"'
      ```

   4. Start the server with `docker compose start`. BackWave makes each missing job table again and keeps the rows of the journal.
   5. If `/health` still answers 503, these steps cannot fix the cause, because BackWave does not change a job table that exists. The journal still runs. Keep the folder `before-repair`, and report the fault with a support bundle.

A restart during a long job costs one attempt of that job. A job that a stop or a crash interrupts goes to the dead letters at attempt 10. The Owner requeues it at `/backwave/failures`.

Do not delete the current file of a signal, which is the newest file of that signal, while the server runs. The server keeps it open, so its room stays in use. Each next line of that signal goes to the deleted file and is lost, with no warning, until the file rolls or the server starts again. To remove a current file, stop the server first.

A stop on a full disk exits with 0. If a file cannot write the lines that it still holds, the console shows `The file <path> did not close at the stop`, and those lines are lost. The console keeps each log. The database is not part of these files.

## A Recording has no text

Read `GET /api/v1/recordings/{id}`. The audio stays stored for each of these values of `problem`. The field `problemText` says the same thing in words. While the jobs that make text are stopped, `problemText` of a Recording that waits says that instead. See [The background jobs stopped](#the-background-jobs-stopped).

| `problem` | Cause | What to do |
|-----------|-------|------------|
| `WaitingForModel` | The speech model is not on the server, and the download has not finished | Give the server a network and free space in `/data`, or copy the model into `/data/models`. See [Install](install.md#transcribe-audio) |
| `EngineNotInstalled` | The image has no ffmpeg or no worker | Use the release image, then send `POST /api/v1/recordings/{id}/retry` |
| `DiskFull` | The disk of the server has no room for the decoded audio | Free some space in `/data`, then retry |
| `DiskRefused` | ffmpeg said that the disk is read-only or that it has no permission to write the decoded audio | Check that `/data` is writable by the user of the server, then retry |
| `OutOfMemory` | A signal stopped the engine, and the memory count of the container rose during the same try. The count is for the whole container, so another process can be the one that the system stopped | Give the container at least 2 GB, then retry |
| `EngineKilled` | A signal stopped the worker, and the memory count of the container shows no kill. This also shows when the server cannot read `/sys/fs/cgroup/memory.events` (cgroup v1) | Retry. If it stops again, look for what stops processes on the host, and check the memory of the host |
| `EngineCrashed`, `EngineStalled` | The worker or ffmpeg stopped with a fault that names no cause, or the worker gave no text for 10 minutes | Retry. If it fails again, send a support bundle |
| `TooManyAttempts` | The server restarted during each try | Find why the server restarts, then retry |
| `AudioUnreadable` | ffmpeg said that the audio has bad data, no audio stream, or a format with no decoder in the image | Download the audio, and check that it plays |
| `AudioMissing` | The audio file is not in `/data/files` | Restore the file from a backup, then retry |
| `TooLong` | The audio is longer than 4 hours | Split the audio, and upload each part |
| `TextTooLong` | The text does not fit in the Session. The text so far is saved | Download the audio to keep a copy |
| `NoWordsFound` | The worker heard no words | Listen to the audio to check, then retry |

## The log files stop

When a log or telemetry file cannot take a line, the console shows a warning with the text `A file sink failed`, and with the fields `File` and `Cause`. It shows one warning for each file in each 30 minutes. The console keeps each log during the fault, so `docker compose logs` stays complete, if Docker keeps its own logs on a volume with room. The file loses the lines of the fault.

- A write that fails on a full disk stops when the disk has room again. The next line goes to the file.
- A file that cannot open, for example at a roll or at the first line of a day, stays silent for up to 30 minutes from that failure. This is also true when the disk has room again before that time.

To get the files back at once, start the server again. The server keeps each file that it wrote before the fault.

## Send a support bundle

The support bundle is one zip with the log and telemetry files, the version, and the settings with the secrets hidden. It holds no journal text: a job records the type and the stack frames of a thrown exception and no message, unless the type states that its text is safe. Only the Owner can download it. The Owner is the oldest linked Admin of the oldest live tenant. When that Admin loses the role, the next oldest linked Admin becomes the Owner.

1. Sign in as the Owner.
2. Open the **About** page.
3. Select **Download Support Bundle**.

The zip has these entries:

| Entry | Content |
|---|---|
| `logs/` | Each log file that holds a line |
| `telemetry/` | Each trace file and metric file that holds a line |
| `version.json` | The version, the runtime, the operating system, the environment, and each file or folder that the server could not read |
| `settings.json` | The name of each setting that Recall reads. Only a value that cannot be a secret is shown, and each other value is `[redacted]` |

Another Admin gets the message `Only the Owner of this install can download the support bundle.`
