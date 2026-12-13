# Model providers

A Cleanup sends the words of a Session to a model provider. The address of the provider comes from an Admin, and the answer comes from a service that the app does not control. This page gives the rules that hold for each call. Each rule has a test in `ProviderLimitTests`, `ProviderTextAndAddressTests`, or `ModelProviderClientTests`.

## The active provider

A connect does not change which provider a Cleanup uses. A provider is active only when a person chooses it and it has a model.

- A new provider has no `ActivatedOn`. Connect it, test it, pick a model, and then choose **Make active**.
- A choice of a provider with no model gets 422.
- A provider that loses its model stops being active, and a person must choose it again.
- The newest choice of a tenant is the active provider. If that provider is deleted, the choice before it is active again.
- With no active provider, a Cleanup start gets 422, the page says why, and its button stays off.
- Each try of a run reads the active provider again. If an Admin deletes the active provider while a run waits to try again, the next try sends the words to the provider that was active before it. The Cleanup card reads the active provider every 2 s while a run lasts and names it, so the person sees where the words go. A person who closed the page does not see the change.

## The provider that makes text

A provider can also turn the audio of a Recording into text. The choice is apart from the active provider of a Cleanup, so an Admin can send words to one provider and audio to another.

- Only a kind that takes audio can make text. `OpenAiCompatible` takes audio through `POST {base}/audio/transcriptions`. Anthropic and Bedrock take no audio, and a choice of either gets 422. Bedrock has no route of transcriptions: Converse is a chat, and its speech model Nova Sonic speaks only over a two-way stream that a Bedrock API key cannot open ([API keys reference](https://docs.aws.amazon.com/bedrock/latest/userguide/api-keys-reference.html), read on 13 December 2026).
- An Admin chooses a provider and a model with `PUT /api/v1/transcription-engine`. A body with no provider sends no audio out. The newest choice of a tenant holds, and a choice clears the others.
- Each person who owns a journal reads `GET /api/v1/transcription-engine`, which names the engine and the reason for a person: a provider is chosen, no provider takes audio, or none is chosen. The page `/transcription-engine` shows it.
- A Recording takes the engine of the tenant at its finish. A cloud job reads the chosen provider again at each claim. With no choice, the Recording goes to the local engine and no audio leaves the server.

The client sends each part as a WAV file of 16 kHz mono PCM, with `response_format=json`, and reads `{"text": ...}`. A part holds at most 2 minutes and at most 25,000,000 bytes, and no part is shorter than 1 s when the audio is longer. These facts were read on 7 November 2026:

| Provider | Route | Formats | Limit of a file | Source |
|---|---|---|---|---|
| OpenAI | `POST /v1/audio/transcriptions` | flac, mp3, mp4, mpeg, mpga, m4a, ogg, wav, webm | 25 MB | [Speech to text](https://developers.openai.com/api/docs/guides/speech-to-text), [Create transcription](https://developers.openai.com/api/reference/resources/audio/subresources/transcriptions/methods/create) |
| Groq | `POST /openai/v1/audio/transcriptions` | flac, mp3, mp4, mpeg, mpga, m4a, ogg, wav, webm | 25 MB on the free tier, 100 MB on the dev tier | [Speech to text](https://console.groq.com/docs/speech-to-text) |
| Anthropic | none | The Messages API has no audio block | | [Messages](https://platform.claude.com/docs/en/api/messages) |
| Gemini | Not in its OpenAI layer, which documents audio only as `input_audio` in a chat | | 20 MB inline | [Audio](https://aistudio.google.com/docs/audio), [OpenAI compatibility](https://aistudio.google.com/docs/openai) |

No page says whether a MB is 10^6 or 2^20 bytes, so the smaller one holds. A part of 16 kHz mono PCM of 25,000,000 bytes is about 13 minutes, and that is too long for some models, so a part also has a limit of time:

| Model | Output limit | Sign of a cut answer | Source |
|---|---|---|---|
| `gpt-4o-transcribe`, `gpt-4o-mini-transcribe`, `gpt-4o-transcribe-diarize` | 2,000 tokens, 16,000 context | `usage` with `type: "tokens"` and `output_tokens` | [gpt-4o-transcribe](https://developers.openai.com/api/docs/models/gpt-4o-transcribe), [gpt-4o-mini-transcribe](https://developers.openai.com/api/docs/models/gpt-4o-mini-transcribe), [gpt-4o-transcribe-diarize](https://developers.openai.com/api/docs/models/gpt-4o-transcribe-diarize), [Create transcription](https://developers.openai.com/api/reference/resources/audio/subresources/transcriptions/methods/create) |
| `whisper-1`, `gpt-transcribe` | Not stated | `usage` with `type: "duration"` only | [whisper-1](https://developers.openai.com/api/docs/models/whisper-1), [gpt-transcribe](https://developers.openai.com/api/docs/models/gpt-transcribe) |
| Groq `whisper-large-v3`, `whisper-large-v3-turbo` | None. The models table shows `-` | None documented. A file under 0.01 s is refused, and each call bills at least 10 s | [Speech to text](https://console.groq.com/docs/speech-to-text), [Models](https://console.groq.com/docs/models) |

Fast speech is about 250 words a minute, about 350 tokens a minute in English, and can be twice that in other languages. So a part of 2 minutes needs at most about 1,400 tokens, inside the limit of 2,000. No page says what a model does at its limit. An answer whose `usage` has `type: "tokens"` and at least 2,000 `output_tokens` counts as cut: none of its words is saved, the part goes again at half its length, and the rest of the run keeps that length. A cut part under 4 s fails the Recording with `ProviderBadAnswer`, and its audio stays. A text that is short for its audio is no sign, because a part can hold silence. OpenAI refuses a file under 0.1 s, so the window of a cut ends 1 s before the end of the audio. WAV is the one format that each of them takes, and the server already decodes each Recording to it, so a part never needs a second conversion. OpenAI marks `whisper-1` and the `gpt-4o` transcribe models as deprecated, with a shutdown on 26 February 2027 ([deprecations](https://developers.openai.com/api/docs/deprecations)), so the model is a field that an Admin types and not a fixed value.

Each part also carries the known words of the owner of the Recording in the `prompt` field, as `TranscriptionVocabulary` builds it (REC-32): the terms of the person's Corrections, with no mishearing, as a comma-separated list. These facts were read on 19 November 2026:

| Source | What it says of `prompt` |
|---|---|
| OpenAI [Create transcription](https://developers.openai.com/api/reference/resources/audio/subresources/transcriptions/methods/create) | "An optional text to guide the model's style or continue a previous audio segment." "This field is not supported when using `gpt-4o-transcribe-diarize`." "The prompt should match the audio language." No length is stated. |
| OpenAI [Speech to text](https://developers.openai.com/api/docs/guides/speech-to-text) | "Use a prompt to improve recognition of names, acronyms, formatting, or recording-specific vocabulary." Under Improving reliability, the prompt can "pass a dictionary of the correct spellings", shown as a comma-separated list such as "ZyntriQix, Digique Plus, CynapseFive". "For `whisper-1`, prompts have a 224-token limit". `gpt-transcribe` refuses a request whose `prompt` "exceeds the model's length limit", with no number given. `gpt-transcribe` also takes a `keywords` list, which Recall does not send. |
| Groq [Speech to text](https://console.groq.com/docs/speech-to-text) | "Prompt to guide the model's style or specify how to spell unfamiliar words. (limited to 224 tokens)". Best practice: "Steer the model's output by denoting proper spellings". |

So the list stops at 224 UTF-8 bytes. A token of a byte-level tokenizer holds at least one byte, so this is never more than 224 tokens, in any language, and a long list cannot fail a call. The terms whose Corrections were saved last (`LastModifiedOn`) go first, because a word that a person added or changed lately is the likeliest to come up. A term that does not fit is left out, and an older shorter one can still go. The terms that go are sorted by their spelling, so the same terms give the same prompt. The client sends no `prompt` to a model whose name holds `transcribe-diarize`, by the reference, and none when the person has no Corrections. When a provider refuses a part that has a `prompt` with a 400 or a 422, the engine sends the part again with none, and the rest of the run goes with none. The span event `recordings.transcribe.prompt_dropped` marks that, with the status in `http.response.status_code`. Any other refusal, such as a 401 for a wrong key or a 413, is no fault of the prompt, so it fails the Recording as before and the part goes once. The span of `BeginTranscription` has `app.recording.known_word_count`, `app.recording.prompt_word_count`, and `app.recording.prompt_bytes`, and never the terms. The local engine takes no hint.

The reference says that the prompt should match the language of the audio. So a list of English terms on audio in another language can pull the text toward English. This is a known limit.

## Amazon Bedrock

The kind `Bedrock` calls `POST {base}/model/{modelId}/converse-stream`. These facts were read on 13 December 2026:

| Fact | Source |
|---|---|
| Chat Completions, the OpenAI-compatible API of Bedrock, takes no Claude and no Nova model. Converse takes each chat model of Bedrock, Claude, Nova, Llama, Mistral, Qwen, and the OpenAI models too. So Bedrock is a kind of its own and not an address of `OpenAiCompatible`. | [API compatibility](https://docs.aws.amazon.com/bedrock/latest/userguide/models-api-compatibility.html) |
| A Bedrock API key goes as `Authorization: Bearer`. A short-term key lasts at most 12 hours, so only a long-term key can be stored. SigV4 with IAM access keys is not supported. A policy that denies `bedrock:CallWithBearerToken` refuses each call. | [API keys](https://docs.aws.amazon.com/bedrock/latest/userguide/api-keys.html) |
| The runtime does not serve `GET /models`. The model list comes from `ListFoundationModels` and `ListInferenceProfiles` of the control plane of the region. | [Get list of models](https://docs.aws.amazon.com/bedrock/latest/userguide/models-get-info.html) |
| `maxTokens` defaults to the largest value of the model, so the request sends none. | [InferenceConfiguration](https://docs.aws.amazon.com/bedrock/latest/APIReference/API_runtime_InferenceConfiguration.html) |

- The base URL is the runtime of a region, `https://bedrock-runtime.{region}.amazonaws.com`. The page fills it from the region. The control plane is the same host with `bedrock` in place of `bedrock-runtime`. A host of another form, such as a proxy, serves both under its own base.
- The model list holds each text model that runs on demand and each system inference profile of a text model. A new Claude model runs only through a profile such as `us.anthropic...`. An embedding model gives no words, so it is left out. The pages of profiles stop at the page limit of the Anthropic list.
- A model ID can be an ARN, so it goes as one escaped segment of the path.
- The answer is the AWS event stream (`application/vnd.amazon.eventstream`): binary frames with their lengths, headers, a JSON payload, and CRCs. `ProviderReadGuard` holds it to the limit of a stream, and `BedrockClient` holds each frame to the limit of one line of a stream and reads its text as strict UTF-8. A frame whose lengths do not fit is `BadOutput`. The CRCs go unread, because TLS already guards each byte.
- Only `end_turn` holds a whole answer: `max_tokens` is a cut answer, and `guardrail_intervened` and `content_filtered` left words out. A text delta counts as a word, and a `reasoningContent` delta counts as a thought. An exception frame after the 200, such as `throttlingException`, is `Unavailable`, and its words are not shown. A stream cut inside a frame is `Unavailable`.
- An error shows its `message` (or `Message`) only when the answer has the header `x-amzn-ErrorType`, because a body of only a `message` is common to many services.
- The span has `gen_ai.provider.name` `aws.bedrock`, and the counts come from the `metadata` event.

## Limits of a call

`ProviderLimits` holds each value. Each read on each adapter goes through `ProviderReadGuard`, which is a handler of the HTTP client. So the limits also hold for the stream of the Anthropic SDK, the model list, and each error body.

| Limit | Value | Why |
|---|---|---|
| Connect | 10 s | A host that answers on a network answers in this time. A person waits for the test button. |
| No progress on a read, also for the headers | 3 min | A local model can load and read a long prompt before its first byte. Anthropic sends `ping` events during a stream. A hung call ends here. |
| No words in a stream | 10 min | Only a word or a thought of the model counts. A `ping`, a space, or an empty delta does not. A model can think before it writes, and Anthropic sends only pings during a thinking block when the thoughts are not shown, so the limit must be longer than a long thought. No API reference gives an upper bound: Anthropic asks for a stream for a request that can take over 10 minutes, and OpenAI says that a reasoning model can take several minutes. Then a provider that sends only pings holds a slot of the queue for 10 min, and the run ends as `ProviderUnavailable` with no new try. |
| A whole call for words, and all tries of one run | 40 min | The longest answer is 64 000 tokens. At 30 tokens each second, this is about 36 min. A wait before the first claim does not count. A wait between tries and a stop of the server do count, so a run that passes the limit in a long stop ends with no new call, and a person can run it again. |
| A call for the model list | 30 s | A person waits for it, and no model runs. |
| A call for the changes of an update of the Life details | 90 s | A person waits on the page for it. Its answer is short: at most 10 changes of at most 500 characters, about 1 500 tokens, which take about 50 s at 30 tokens each second. The prompt holds at most 100 Life details and 4 000 characters of words, so the read before the first byte is short too. A local model that needs the 3 min of the first byte to load ends here with a 422 that tells the person to send the update again, and the words stay in the field. |
| A body that is not a stream | 16 MiB | A list of models or an error is far smaller. The read ends when the bytes pass the limit. |
| A stream | 64 MiB | 250 000 tokens with an envelope of up to 250 bytes for each. |
| One line of a stream | 4 MiB | The text of one event goes to memory as a whole. |
| The words of an answer | 2 x the limit of a Draft | The longest answer that can give a Draft, with an escape for each character. |
| Pages of the Anthropic model list | 10 pages of 1000, and 2000 models | `has_more` comes from the provider, so a list that never ends must stop. |
| No progress on a read of an audio part, also for the headers | 10 min | A provider reads the whole part before its first byte. A part of 2 minutes takes far less than this on each provider above. A hung call ends here. |
| A whole call for one audio part | 15 min | A part that took longer is a hung call. The job tries again from the last saved part. |

A hung provider ends a run in about 19 minutes: 6 tries of 3 minutes, and 62 s of waits between them. A provider that sends only pings ends a run in 10 minutes. A stream that sends words can run for the full 40 minutes.

Sources for the limit of no words, read on 7 November 2026: [Anthropic streaming](https://platform.claude.com/docs/en/build-with-claude/streaming), [Anthropic extended thinking](https://platform.claude.com/docs/en/build-with-claude/thinking), [Anthropic errors](https://platform.claude.com/docs/en/api/errors), and [OpenAI background mode](https://developers.openai.com/api/docs/guides/background).

## What a failure means

| Fault | Kind | What the run does |
|---|---|---|
| No answer, a cut connection, a read with no progress, a status of 408, 409, 429, or 5xx | `Unavailable` | Tries again, up to 6 calls. Then `ProviderUnavailable`. |
| Another status | `Refused` | Ends at once as `ProviderRefused`. |
| Invalid JSON, an HTML body with status 200, a bad charset, a body or a stream over its limit, an empty stream, a cut answer (`max_tokens` or `length`), a refusal | `BadOutput` | Ends at once as `BadModelOutput`. The same bytes come again on a retry. |
| A refused address | `Refused` | Ends at once as `ProviderRefused`. |
| Bytes that are not UTF-8 in a body with a 2xx status, on a stream or in a whole body | `BadOutput` | Ends at once as `BadModelOutput`, so no `U+FFFD` takes the place of a word. A model list with such bytes is a failure and not an empty list. |
| A stream with status 200 that closes with no event | `BadOutput` | Ends at once as `BadModelOutput` after 1 call, on each kind. |
| No word for the limit above | `NoWords` | Ends at once as `ProviderUnavailable`, with no new try. |

An audio part follows the same kinds, with the problems of a Recording. `Unavailable` leaves the Recording Received with `ProviderUnavailable`, and the job tries again after 1, 5, 10, and 15 minutes. So the 5 tries span 31 minutes, and an outage of half an hour fails no Recording. After 5 tries with no saved part it fails with `ProviderUnavailable`. A hung call still ends at its limit of 15 min, and it counts as one of the 5 tries. `Refused` fails it with `ProviderRefused`, and `BadOutput` with `ProviderBadAnswer`. A key that the server cannot read fails it with `ProviderKeyUnreadable`, and no audio goes out. In each case the audio stays.

## Telemetry of a call

`ProviderCall.RunAsync` runs each call in one client span on the OpenTelemetry gen_ai conventions. The span ends after the last byte of a stream, so its duration is the time of the whole answer. The HTTP spans of the call are its children.

| Signal | Content |
|---|---|
| Span name | `{operation} {model}`, for example `chat claude-sonnet-4-5`. The operation is `chat` for a Cleanup or a Summary, `transcription` for an audio part, and `list_models` for the test button |
| `gen_ai.operation.name`, `gen_ai.provider.name`, `gen_ai.request.model` | The operation, `anthropic`, `openai`, or `aws.bedrock` (the API that the client speaks, also for a compatible server), and the model |
| `server.address`, `server.port` | The host of the base URL |
| `gen_ai.usage.input_tokens`, `gen_ai.usage.output_tokens` | The counts of an answer, when the provider sends them. Anthropic sends them on each stream. A compatible server sends them only when it puts `usage` in its answer |
| `error.type` | The kind of the failure (`Refused`, `Unavailable`, `BadOutput`, `NoWords`), with the `Error` status. No value means an answer. A stop of the run gives `System.OperationCanceledException` and no `Error` status |
| `http.response.status_code` | The status of a refused or unavailable answer |
| `gen_ai.client.operation.duration` | A histogram in seconds, with the same operation, provider, model, and `error.type` |
| `gen_ai.client.token.usage` | A histogram of the counts, tagged with `gen_ai.token.type` `input` or `output` |

The kind is the closed set of `ProviderFailureKind`. No span, tag, event, or metric holds a prompt, an answer, or the text of a failure, because a provider can repeat the words of a person in any of them. A fault that no rule of `ProviderCall.FailureFor` knows is a fault of the server: it still ends as `BadOutput`, and it also writes one `Error` log, an `exception` event, and one count of `app.errors`, each with the exception type and its frames only.

## The cost of an answer

An answer is Markdown, and the server turns it into the stored document. The time and the memory of Markdig grow faster than the length for some forms, so `MarkdownCost` checks each text before the conversion, on each path: the answer of a model provider, the result of a device, and each other caller of `MarkdownToProseMirror`.

| Bound | Value | Why |
|---|---|---|
| The length of an answer | The limit of a Draft | A longer text cannot be a Draft. The run ends as `BadModelOutput`, and a device result gets 422. |
| Marks: line ends, the backtick, and the signs `\|`, `*`, `_`, `~`, `=`, `+`, `[`, `]`, `<`, `&`, `#`, `!`, and `\` | 33 333, the limit of a Draft / 30 | Each mark can make a node, and each node takes at least 30 characters of the stored form. So a text with more marks cannot fit in a Draft. A table of 990 000 pipes took 1 GB before this bound. |
| The work of links: for each block between blank lines, the count of `](` and `]:` times the length of the block | 500 000 000 | Markdig reads to the end of the block for each open link, so `[a](` repeated takes time that grows with the square of the length: 371 s for 1 M characters. One unit took about 1.5 ns, so the bound is under 1 s. |
| Marks nested in marks | 64 levels | A deeper tree ended the process with a stack overflow, which no `catch` can stop. |
| Blocks of one line: the signs `>`, `-`, `+`, `*`, `1.`, and `1)` that open a quote or a list item at its start, and half of its indent and of the indent after each `>`, again after each `\|` and each `+`, because a cell of a grid table holds blocks and a cell that goes on over a border has `+` at its edges. Each `+` also counts one, because it can open a list item. A line ends where Markdig ends it: the server first changes each `\r\n` and each lone `\r` to `\n`, for the bound and for the parse. A property test checks on 50 000 generated texts that the count is never under the nesting that Markdig makes | 64 | Markdig reads the rest of the line again for each new list item, and the indent again for each item that goes on. So `- ` repeated 300 000 times took 10 s, and lines that each go 32 items deeper took 12 s. A thematic break and indented code open no block, so they do not count. Only a new list item can start indented code: after a `>`, a list item of an earlier line can take the indent, so `> - a` and then `>     ` with `- ` repeated 300 000 times took 6 s when the bound stopped at that indent. The JSON writer refuses a depth over 64, and each block takes two levels, so a line in more than 32 blocks was stored as the source before this bound too. With the bound, each such form takes under 30 ms. |

On the release image with a limit of 1 GiB, each text that passes the bounds and is the worst of its form was stored, one at a time and four at the same time: 11 000 open links, 33 000 signs of emphasis, and a table of 8 300 rows. The peak was 604 MB, and the slowest took 8.2 s from the request to the answer. With a limit of 512 MiB, one at a time was stored, but four tables at the same time stopped the process with exit 137. So `docs/install.md` asks for 1 GiB.

A text over a bound is stored as the source: each line is a paragraph of plain text, and no word is lost. A conversion that throws `OutOfMemoryException`, a parse error, or a time-out of a regular expression also stores the source, with no new try. The rule of the words then compares the shown words with the source, and a form that would change them stays as the source too. A pair of emphasis signs between two letters, as in `a~~b~~c` or `2*3*4`, would join two words, so the conversion keeps those signs as text and the rest of the answer keeps its form.

The test button always answers with 200 and with one of these kinds. A person can also stop a run: see [The Cleanup job](background-jobs.md#the-cleanup-job).

## Addresses

A private address stays allowed, because a local model on a home network is a real use. `ProviderAddressRule` refuses:

| Rule | Addresses | Why |
|---|---|---|
| Link-local | `169.254.0.0/16`, `fe80::/10` | This range holds the metadata address of most clouds. |
| Named metadata addresses | `fd00:ec2::254`, `fd20:ce::254`, `100.100.100.200`, `168.63.129.16`, `192.0.0.192` | These cloud services are outside the link-local range. |
| Loopback, in a container | `127.0.0.0/8`, `::1`, `localhost` | In a container, a loopback address is the app itself, and a local model is on another address. Outside a container, for example in development, loopback stays allowed. |
| This network | `0.0.0.0/8`, `::` | On Linux, this reaches the app itself. |
| Multicast, reserved, broadcast | `224.0.0.0` and above, `ff00::/8` | No model provider is on these. |
| An IPv6 form of a refused IPv4 address | IPv4-mapped, IPv4-translated (`::ffff:0:0/96`), IPv4-compatible, NAT64 (`64:ff9b::/96`), 6to4 (`2002::/16`) | A stack or a router turns these into the IPv4 address. |
| Local-use NAT64 | `64:ff9b:1::/48` | Each site picks where the IPv4 address sits in this prefix, so no check can read it. |

Two checks apply each rule:

1. A save refuses an address that a person types as a literal.
2. `ConnectCallback` of the HTTP handler resolves the name, checks each address, and connects the socket to an address that passed. So a name cannot move to a refused address after a check. A connection that the pool keeps was checked when it opened.

The HTTP client follows no redirect and uses no proxy, so a provider cannot send a call to another address.

## What a person sees

The test button shows the words of a provider only when the body has the error format of that kind:

- `Anthropic`: `{"type":"error","error":{"type":"...","message":"..."}}`.
- `OpenAiCompatible`: `{"error":{"message":"...", ...}}` with a `type` or a `code` in `error`. This kind also takes the Anthropic form `{"type":"error",...}`, because some servers of this kind send it.
- `Bedrock`: `{"message":"..."}` or `{"Message":"..."}`, only with the header `x-amzn-ErrorType`.

The app sends no `anthropic-workspace-id` header. A key of a workspace works, because the key holds its workspace. An Admin cannot choose another workspace for a key.

Any other body gets the status and a fixed text. So the page of an internal service does not reach the person. Each message loses each hidden character, and each form of the key: as it is, in any case, base64, base64url, hex, URL-encoded, HTML-encoded, and each cut of 8 characters or more. A failed run stores only a closed code.

A run that ends as `BadModelOutput` tells the person that the model provider sent an answer that the app cannot use, that most often the model is too small for the work, and that an Admin can pick a stronger model or test the connection. The text says "most often" because each `BadOutput` fault in [What a failure means](#what-a-failure-means) ends as `BadModelOutput`, and a page of a proxy, a cut answer, or an empty stream is not the fault of the model. A Cleaned text that grows past the limit of a Draft also ends as `BadModelOutput`. The app does not try again with other settings and does not ask for a JSON mode. A Cleanup keeps Raw and Cleaned. On the web, a person with the permission to manage the model providers gets a link to the Model providers page. While the SPA checks that permission, it shows the text without its last sentence.

## A result and the words of the person

A result follows the save rule of a Draft ([SES-5](../specs/sessions.md)). A run takes the number of the Cleaned Draft at its start as its base (`Session.CleanupBaseCleanedRevision`). A device result sends the number of the Cleaned Draft that it read, as `baseCleanedRevision`. If Cleaned is still at that number, the result replaces Cleaned, and the words before it stay as a Revision. So an edit made before the run starts is replaced on purpose, and the page says so before the run. If Cleaned moved after the base, by a hand edit, a rename, or a tag, Cleaned stays. The result is a Revision that waits, `waitingCleanupRevision` of the Session names it, and the page says that the result waits in History. `POST /sessions/{id}/cleanup/waiting/apply` puts it in Cleaned from the number of the current Draft only. An older number, a result that no longer waits, or a use while a new Cleanup runs gets 409. The Synopsis, the suggestions, and the proposals of the result apply in both cases.

## What an Admin can still learn

An Admin can type any address that the rules allow, so the test button is still a small probe of the network of the server:

- If a port is open, closed, or silent, from the fixed text and the time that the answer takes.
- The HTTP status of a service on that port.
- The `error.message` of a service whose body has the error format above.
- The model IDs of a service whose body has the shape of a model list. An ID with a hidden character or bad bytes is not offered. An ID or a display name that holds a form of the key is not offered. A key of fewer than 8 characters, such as a placeholder for a local server, hides no ID, because it is no secret and its letters are in most IDs.
- The services of the server of the app itself. Loopback is refused in a container, but the private address of the container or of its host on the network reaches the app and each port that the host opens. So an Admin can probe the app through its own hostname. This is the same reach that an Admin has from a shell on the network.

An Admin cannot learn the body of any other answer, and cannot make the app follow a redirect.

## The mismatch with the fakes

`tests/Recall.FakeModelProvider` checks what the three real APIs check, but it is not the real API. Its model list ignores `after_id` and the page size, and its model objects hold fewer fields than the real ones. Its route of transcriptions checks the multipart form, the `file` and `model` fields, a `prompt` sent to a model whose name holds `transcribe-diarize`, or to any model with `RefusePrompt`, the limit of 25,000,000 bytes, a file under 0.1 s, and `response_format`, and it answers with the part number and the seconds that it heard. It keeps the `prompt` of each part in `AudioPrompts`. With `AudioOutputTokens` it speaks 6 tokens a second, bills tokens, and cuts the text of a part that needs more, as `gpt-4o-transcribe` does at 2,000 tokens. It does not hear words. Its Bedrock routes, under `/bedrock`, serve the control plane and the runtime at one base, write real frames of the event stream with their CRCs, refuse a model that runs only through a profile, and refuse a field that Converse does not know. A change to the adapters must also read the current API reference.
