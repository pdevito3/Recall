# Spec: takes

## 1. Scope

The Takes style of the iOS editor draws a margin beside each Passage of Raw. A Passage from a Take shows a microphone, the start time of the Take, and its length. A typed Passage shows a keyboard and the time of the typing. An unmarked Passage shows no margin.

This spec covers the Take, the passage map that the Server keeps for the current Raw Draft, the Passages that the Server sends, and what the iOS client sends and draws. [ADR 0029](../adr/0029-a-passage-map-beside-raw-keeps-the-take-of-each-word.md) gives the reasons and the options. No slice has built a rule of this spec, so each rule is `(later)`.

The spec leaves out the web editor. The web edits and saves Raw as before, and the Server keeps the map from those saves and from the chunks of each Recording. A margin on the web is an open decision. The spec also leaves out a play of the audio of a Take from its margin.

## 2. Entities and states

| Entity | Root of | Fields that a user sets | States |
|---|---|---|---|
| `Session` | `Take`, and the existing children | None for the map. The Server writes it. | None |
| `Take` | | None. A client or a Recording writes it. | None |

A `Take` has a client take ID, which is unique in its Session, a start time or none, and a length in ms or none.

The passage map is a value object of the `Session`. It is a list of runs. Each run is a count of words and one mark: a Take ID, typed at an instant, or unmarked. It describes the current Raw Draft only.

A `Passage` is not stored. The Server derives it from the Draft and the map at each read. A Passage has the index of its first top-level block, a count of blocks, a kind (`Take`, `Typed`, or `Unmarked`), the Take ID or the typed time, and `holdsOtherWords`.

## 3. Rules

| ID | Rule | Enforced by | Backstop |
|---|---|---|---|
| TAKE-1 (later) | A word of Raw is a run of characters with no whitespace in the text nodes of the document, also when the run crosses two text nodes with different marks. The marks of a text, such as bold, strike, or a link, are not part of the word. A mention is one word, and its key is its Person ID. A hard break and the end of a block separate two words. | `RawWords.Of` | |
| TAKE-2 (later) | Each word of the current Raw Draft has one mark: a Take, typed at an instant, or unmarked. The Session stores the marks as the passage map, in the same row and the same save as the Draft. A Revision holds no map. | `Session`, `PassageMap` | |
| TAKE-3 (later) | Each change of the Raw Draft moves the map in the same save: a save that wins, a chunk, a rename, and a Person delete. A word diff of the old Draft and the new Draft finds the words that the change keeps, in order, and each kept word keeps its mark. So a new paragraph, a join of two paragraphs, a list, and a change of marks keep the marks of the words. | `PassageMap.Move`, `Session.SaveRaw`, `Session.TryAppendTranscript`, `Session.RenamePerson`, `Session.UnlinkPerson` | |
| TAKE-4 (later) | A new word of a chunk takes the Take of its Recording. A new word of a save takes the Take of a claim that holds it (TAKE-7). Each other new word is typed, at the `savedAt` of the save. So a changed word, a pasted word, and a word that the mic of the keyboard dictated are typed. | `PassageMap.Move` | |
| TAKE-5 (later) | A rename and a delete of a Person change no mark. Each word of the label that a delete leaves takes the mark of the mention. | `Session.RenamePerson`, `Session.UnlinkPerson` | |
| TAKE-6 (later) | A save that does not win changes no map: a `Lost` save, an `Unchanged` save, and a replay (SES-8). The merge of a client after `Lost` is a new save from the current Draft, so TAKE-3 moves the map then. A cut and a paste in two saves, an undo after a save, and a save of the words of an older Revision bring words back as typed. | `Session.SaveRaw` | |
| TAKE-7 (later) | A save of Raw can claim words for Takes of a phone engine, in `takes`. Each claim has a client take ID and the words of the Take that the save adds, joined as they joined Raw. The Server matches the words of each claim, in order, against the new words of the change, by the longest common subsequence. Each matched word takes the Take. A claimed word that the change does not hold is ignored. A claim never refuses a save. A claim of a Take that the Session does not hold adds that Take with no start time and no length. No log, span, audit value, or job row gets a word of a claim (SES-19). | `SaveRawDraft`, `PassageMap.Move` | |
| TAKE-8 (later) | The Server trims the common start and the common end of the two Drafts before the diff, so a chunk at the end costs no diff. A diff costs at most 2,000,000 cells, the limit of the web merge. Past the limit, each word between the common start and the common end is a new word. A save never fails because of the map, and no word goes. | `PassageMap.Move` | |
| TAKE-9 (later) | `PUT /sessions/{id}/takes/{takeId}` adds a Take to the Session, or updates it, with its start time and its length. The start time names its offset (SES-2) and is not in the future. A length is 0 to 4 hours, the limit of a Recording. A start time or a length that the Take holds does not change, so a repeat changes nothing, and a later call can add the length. A call with another start time or another length than the Take holds gives 409 and changes nothing. A deleted Session gives 404. | `PutTake`, `Take.Record` | Unique index on `takes.session_id, client_take_id` |
| TAKE-10 (later) | The create of a Recording names its Take. The client recording ID is the take ID, and the create can send `startedAt`. The create adds the Take to the Session of the Recording, or finds it. With no `startedAt`, the start is the time of the create on the Server. A Take with no length takes the length of the audio of its Recording. A delete of a Recording or of its audio keeps the Take, because its words stay in Raw. | `AddRecording`, `Recording.TakeChunk` | |
| TAKE-11 (later) | The Server groups the top-level blocks of the current Raw Draft into Passages. A block takes the mark that the most of its words have. At a tie, it takes the mark of the first of those words in the block. A block with no words takes the mark of the block before it, and a first block with no words takes the mark of the block after it. Next blocks with the same Take, next typed blocks, and next unmarked blocks are one Passage. A typed Passage gives the earliest instant of its typed words. A Take Passage gives `holdsOtherWords` when one of its words has another mark. A Take that two Passages hold gives its start and its length in each. A text that is not a good ProseMirror document (SES-29) has no Passages. | `Passages.Of` | |
| TAKE-12 (later) | The read of a Session and the sync feed carry the Takes of the Session and the Passages of the current Raw Draft, with the number of the Draft that the Passages describe. A save answer of Raw that is not `Lost` carries them too. | `SessionMapper`, `GetSyncChangePage`, `SessionMapper.ToSaveResult` | |
| TAKE-13 (later) | An entry from before the map has each word unmarked. The upgrade writes no mark, and the Server does not rebuild marks from Recordings or Revisions. The accept of an Import batch makes each word of Raw unmarked. | The migration, `AcceptImportBatch` | |
| TAKE-14 (later) | Cleanup reads no map and changes none, because it does not change Raw (SES-20). Cleaned has no map and no Passages. A Summary, a Synopsis, search, and an export do not read the map. | `Session.CompleteCleanup` | |
| TAKE-15 (later) | A delete of a Session removes its Takes and its map, and leaves only the tombstone of SES-12. A delete of a User or a tenant removes them as SES-13 gives. The map and the Takes are journal data, so the audit log holds no value of them, the same as each word of the journal ([ADR 0020](../adr/0020-journal-rules-in-the-database.md)). | `DeleteSession`, `AuditModel` | Foreign key cascade |

## 4. Permissions

None. Only the owner of a journal reads or changes its Takes (SES-14), and the journal of a User needs no permission.

## 5. Endpoints and tools

| Feature | HTTP | MCP tool | Permission |
|---|---|---|---|
| `PutTake` | `PUT /api/v1/sessions/{id}/takes/{takeId}` | None | The journal owner |
| `SaveRawDraft` | `PUT /api/v1/sessions/{id}/draft`, with the new optional field `takes` (TAKE-7) | None | The journal owner |
| `AddRecording` | `POST /api/v1/sessions/{id}/recordings`, with the new optional field `startedAt` (TAKE-10) | None | The journal owner |
| `GetSession`, `GetSyncChangePage` | The existing routes, with the new fields `takes`, `rawPassages`, and `rawPassagesRevision` (TAKE-12) | None | The journal owner |

An MCP client reads and writes the words of a Session. It records no Take, so it needs no tool.

## 6. Messages

| Rule | Status | Message |
|---|---|---|
| TAKE-9 | 422 | The start of a take cannot be in the future. |
| TAKE-9 | 422 | The length of a take must be from 0 to 4 hours. |
| TAKE-9 | 409 | This take already has another start time or length. |
| TAKE-9 | 404 | This entry does not exist. |

The words of a margin are in section 9.

## 7. Time zones

| Value | Stored as | Shown in the zone of |
|---|---|---|
| The start time of a Take | UTC instant, from a time with an offset (SES-2) | The zone of the Session (SES-3) |
| The time of a typed Passage | The `savedAt` of the save, in UTC to the microsecond (SES-7) | The zone of the Session (SES-3) |
| The length of a Take | ms | None. It is a length. |

A margin gives the date with the time when the day of the time is not the Journaling day of the Session.

## 8. Open decisions

| Question | Who decides | Rules that wait |
|---|---|---|
| Is the cost of ADR 0029 worth the margin, or does the list of the Takes of an entry, with no place in the text (option 7 of the ADR), come first? | The operator | Each rule |
| After an edit, does a Take Passage keep its Take until typed words are the most, with a mark for the other words _(agent default)_, or does it lose its Take at the first typed word? | The operator | TAKE-11, TAKEIOS-5 |
| A cut and a paste in two saves, an undo after a save, and a restore of a Revision bring words back as typed (TAKE-6). Does each Raw Revision keep its map, so that a later save can find the mark of a word that comes back? This adds one column to each Raw Revision and a match against the old Revisions in each save. | The operator | TAKE-2, TAKE-6 |
| Does the web editor draw margins? The web needs no change to keep the map correct. | The operator | None yet |
| Does a tap on the margin of a Take play its audio? The Server keeps the audio of a Recording for 7 days after its text (REC-5), and a phone engine keeps its file on the phone. | The operator | None yet |

## 9. The iOS client

These rows are rules of the iOS client. Its tests live in the iOS repo, so this table has its own first column, and `SpecRuleTests` does not read it. When a slice of the iOS client builds a row, the row moves to `docs/specs/capture.md` of the iOS repo as a `CAP` rule, and it leaves this table.

| iOS ID | Rule | Enforced by |
|---|---|---|
| TAKEIOS-1 | A Take is one press of Record to the Stop into one entry. Its client take ID is the ID of its `audioRecording` row, its start time is the `startedAt` of the row, and its length is the length of the file at the close. | `AudioRecording` |
| TAKEIOS-2 | A Take starts a paragraph. Its first final words join Raw after a newline, unless Raw is empty or ends in a newline. Its later words join as CAP-5 gives, and a tap of New paragraph still breaks them. | `CaptureTranscript.draft`, `AudioRecording.received` |
| TAKEIOS-3 | For the `speechAnalyzer` and `parakeet` engines, the phone queues `PUT /sessions/{id}/takes/{takeId}` with the start time before the first save that claims words of the Take. After the close it queues the PUT again with the length. A move of the words to another Session sends the PUT to that Session. For the `server` engine, the phone sends `startedAt` on the create of the Recording and sends no PUT. | `CaptureController`, the Outbound queue |
| TAKEIOS-4 | Each Raw save claims, for each Take of a phone engine, the words of the Take that the save adds since its base, joined as `CaptureTranscript.draft` joined them. A Merge after `Lost` keeps the claims of the words that it carries. The claim waits in the Outbound queue with its save, so a kill keeps it. Words that the mic of the keyboard dictates have no claim. | `SessionEditorViewModel`, `OutboundOperation`, `DraftMerge` |
| TAKEIOS-5 | A Take Passage shows a microphone, the start time, and the length as `m:ss`. A Take with no start time shows the microphone only. A Passage with `holdsOtherWords` adds "Edited". A typed Passage shows a keyboard and its time. An unmarked Passage shows no margin. Each margin is one accessibility element, for example "Recorded at 7:42 PM, 1 minute 5 seconds" or "Typed at 7:45 PM". | The Takes editor |
| TAKEIOS-6 | The phone draws the Passages of the newest Draft that the Server described. While the phone holds words that no answer covers, a block that the person did not change keeps its margin. A new block with only the words of a Take on this phone shows that Take, and each other new block shows a keyboard and the time of the device. The next answer replaces the local margins. | The Takes editor |
| TAKEIOS-7 | Cleaned and a Revision show no margin. The live take (CAP-13) is not a Passage. Its words show in a Passage when they join Raw. At an accessibility text size, the margin goes above the words of its Passage, as the live take does. | The Takes editor, `LiveTake` |
