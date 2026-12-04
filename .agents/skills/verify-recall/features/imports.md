# Imports

An agent puts the entries of an old journal into an import batch over REST or MCP with a personal access token. The person reviews the batch at `/imports/<id>`: the entries show by day, in pages of whole days, each with its start time in its zone, its words, Moods, and Topics. The person edits the words or the time of an entry, rejects an entry or a whole day, and accepts the batch. The accept makes each kept entry a Session in the journal, and the page then shows the counts of the result. A discard drops the batch.

## Sub-features

The step names of `recipes/imports.mjs` give each sub-feature.

## How to get to it (user POV)

- Choose `Imports` in the sidebar, or open `/imports`. Choose the name of a batch.
- Open `/settings` for the setting.

## Driving it with browse.mjs

Preconditions:

- `doctor.sh` exits with 0.
- The database has no tenant, so `login()` makes an Admin with no batch.

## Gotchas

- The recipe reads the skill file from the checkout, so it compares the page with the file of the same commit. A stack in `--preview` serves the build of its launch, so launch it again after a change to the file.
- The sweep gives each batch name a long value, so the recipe reads the name from the list answer, not from a literal.
- The text of the `Time` field has Unicode isolate marks, so match it with a pattern such as `/7:45\W*AM/`.
