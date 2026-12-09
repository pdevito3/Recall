# A passage map beside Raw keeps the Take of each word

Status: accepted

The Takes style of the iOS editor draws a margin beside each part of Raw. A part that a recording made shows a microphone, the start time, and the length of that recording. A typed part shows a keyboard and the time of the typing (prototype variant D, `d-takes-light.png`). Today nothing stores which words of Raw came from which recording. A Recording does not know where its words are after an edit, and a recording on a phone engine leaves no row on the Server.

So the Server keeps a **passage map** for the current Raw Draft, beside the text and not in it. The map gives each word of the Draft one mark: a Take, typed at an instant, or unmarked. Each change of the Draft moves the map in the same save, by a word diff of the old Draft and the new Draft. The Server groups the top-level blocks of the Draft into Passages and sends them with the Session. The words of Raw, its ProseMirror format, and the markdown of the phone do not change. [The takes spec](../specs/takes.md) gives the rules.

## Why a map beside the text works here

The Draft save rule ([ADR 0021](0021-a-draft-save-wins-only-from-the-current-draft.md)) makes the history of a Draft one line. Only a save from the current Draft wins. A chunk, a rename, and a Person delete each move the Draft inside the Session. So the Server sees each change as one old text and one new text, and a two-way word diff is enough. Two maps never merge. A save that loses changes no map, and the merge that a client makes after `Lost` is a new change from the current Draft.

Each write of the Raw Draft passes through one of three methods of `Session`: `SaveRaw`, the chunk append, and the mention rewrite of a rename or a Person delete. The map moves in those three places and nowhere else.

If Recall had kept Takes from the start, Raw would still be one document that the User owns and changes freely. The mark of a word is data about the words, as the anchor of a comment is. AI never changes Raw, and a mark inside Raw is text that a person can delete by accident and that each converter must carry.

## What a person sees after an edit

- A word keeps its mark while the diff finds it in the new Draft. A change of its marks, such as bold or strike, keeps the mark. A new paragraph, a join of two paragraphs, or a list around the word also keeps it.
- A word that the person changes, adds, pastes, or dictates with the mic of the keyboard is typed, at the save time of the save that brought it.
- A block takes the mark that most of its words have. So a Passage still shows its Take after the person fixes a few misheard words, and the margin says that the Passage holds other words. When typed words are the most, the margin shows the keyboard.
- A move by cut and paste is a delete and an add, so the moved words become typed. An undo or a restore of a Revision after a save also brings the words back as typed.
- An entry from before this change has no marks, so it shows no margin. The words of an Import accept are also unmarked. Recall does not rebuild marks from old Recordings, because a recording on a phone engine left no row, and the result would be partial.
- Cleaned and the Revisions show no margin.

## Considered options

| Option | Edits and merges | Web editor | Markdown round trip on iOS | Cleanup and Cleaned | Export and import | Cost |
|---|---|---|---|---|---|---|
| 1. A mark in the text, such as a `take` mark with an ID on each run of text | The editor keeps the mark on text typed inside a run. Both client merges compare words, and a marked word reads as other text. | A new mark extension | Markdown has no such mark. The current iOS codec opens each entry with an unknown mark read-only. The next build must show a token in the plain `TextEditor`, which a person can delete. | Strip the mark before the prompt | Strip the mark on export. Import makes none. | High in both repos |
| 2. An ID on each paragraph, as a node attr | Return and a join of two paragraphs copy or drop the attr by the rules of the editor. A Take that joins a typed paragraph has no ID of its own. | A new paragraph attr. The web merge then reads such a paragraph as a block that is not words. | As option 1: read-only on current builds, and a token per paragraph in the plain editor | Strip the attr | Strip the attr | High in both repos |
| 3. A passage map beside Raw, moved by a word diff at each change (chosen) | Exact for kept words. A move loses its mark. No map merge, by ADR 0021. | No change to edit or save | No change | No change | No change. An import is unmarked. | Medium: a diff and a map on the Server, a Take row, a claim in the iOS save, margins in the iOS editor |
| 4. Store the words of each Take and match them against Raw at each read | Fuzzy. A repeated phrase can match the wrong Take, and typed words get no time. | No change | No change | No change | No change | Medium, and a second copy of journal words to keep private and delete |
| 5. A block model: Raw is a list of blocks, each with its Take | Exact, also through a move | A block editor | A new round trip for each block | The prompt joins the blocks, and Cleaned stays one text | Joins the blocks | Very high. It changes the Draft save rule, both merges, both editors, Revisions, and sync. |
| 6. An ID for each character, as in a CRDT such as Yjs | Exact, also through a move and two writers | A CRDT binding | A CRDT on the phone | No change | No change | Very high. It replaces the Draft save rule and the sync of Raw. |
| 7. A list of the Takes of an entry, with no place in the text | Nothing to keep | A list | No change | No change | No change | Low. No margin is beside the words. |

We chose option 3. Options 1 and 2 put data in Raw that each editor, each merge, and each converter must carry, and the strict iOS codec makes each such entry read-only until a new build ships. Options 5 and 6 rebuild the journal to get exact moves, which a margin does not need. Option 4 gives worse answers for a similar cost. We rejected option 7, because it draws no margin beside the words, and the margin is the feature.

## Consequences

- A `Take` is a new child of the `Session`, keyed by the client take ID. A Take of the `server` engine is the Take of its Recording, and its client recording ID is the take ID. A Take of a phone engine reaches the Server through `PUT /api/v1/sessions/{id}/takes/{takeId}` and through a claim in the save of Raw.
- A claim holds the words of a Take that a save adds, so the Server can mark them. The Server splits the words itself, so no word rule must match in Swift, TypeScript, and C#. A claim never refuses a save.
- The phone joins the first words of a Take after a space today. A Take must start a new paragraph, so that a block does not mix a Take with the typed words before it.
- The iOS editor is a SwiftUI `TextEditor` over markdown. A margin beside each Passage needs the place of each paragraph on the screen, so the editor needs a text view that reports its layout. This is the largest cost of the iOS side, and each option has it.
- The diff runs inside each save of Raw. A trim of the common start and end makes a chunk at the end cheap. A cap on the cells of the diff, as in the web merge, bounds a large paste. Past the cap the changed middle is typed, and no word is lost.
- The map holds no words: counts of words, Take IDs, and instants. A claim holds words and follows SES-19.
- The web edits and saves as before. The Server marks the chunks of the web, so a Session that the web changed shows correct margins on the phone. The web draws no margin for now.
- No feature other than the margin reads the map today.
- The new iOS text view also removes two limits of the SwiftUI `TextEditor` on iOS 18: Raw paragraphs get a gap, and the live words of a recording can sit at the end of the last line.

## Decisions of the operator

- Option 3 ships. Option 7 does not come first.
- A Passage keeps its Take until typed words are the most of its words. If the Take went at the first typed word, the margin would go after each small fix.
- A Raw Revision keeps no map. A word that an undo or a restore brings back is typed. A map on each Revision costs a column on each Revision and a lookup in each save, for a small gain.
- The web editor draws no margin for now. The map stays correct with no change to the web, so web margins can come later.
- A tap on a margin plays no audio. The Server deletes the audio of a Recording 7 days after its text (REC-5), so a play control would stop working on older entries.
