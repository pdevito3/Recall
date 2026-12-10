# Corrections

A person keeps the words that dictation gets wrong at `/corrections`: each term, the ways dictation mishears it, and whether Cleanup replaces each mishearing every time. A term with no mishearings is a known word, and the section `Known words` above the list holds it as a pill. The iPhone app edits the same Corrections, and each device shows the changes of the other.

## Sub-features

- `known words` shows each Correction with no mishearings as a pill in the list `Your known words`, in one field with the input `Known words` (placeholder `Add a word and press Enter`). Enter saves the trimmed word with no mishearings and `hardReplace` false, clears the input, and keeps the focus in it. A word that is already a Correction, in any case, sends nothing and shows `“<term>” is already a known word.` or `“<term>” is already in your corrections below. Edit it there.` A refusal of the Server shows its message under the field, or `The word was not saved. Try again.` when it has none. The button `Remove <term>` of a pill deletes it with no confirm and puts the focus in the input. Cleanup gets each known word alone.
- `list` shows `Your corrections` under `Misheard words`: each term with mishearings, with the line `Heard as <mishearings>` and `Always replaced` when the flag is on. A known word is not in it.
- `empty` shows `You have no misheard words yet. Add a word that dictation gets wrong.`.
- `search` finds a term or a mishearing with no regard to case or accents. The search is in the URL. No match shows `No misheard word has “<search>” in its term or its mishearings.`.
- `add` opens the dialog `Add a correction` from `Add correction`, with `Term`, `Mishearings` (one on each line, at least one that differs from the term in more than case), and `Always replace`. `Save correction` closes it and shows the toast `Correction saved`.
- `edit` opens `Edit <term>` from the button `Edit <term>` with the saved values. An edit can clear the mishearings: the save makes the term a known word, shows the toast `“<term>” is now a known word.`, and puts the focus on the heading. A save after a save on another device shows `This correction changed after you opened it.` and `Load the latest`.
- `delete` asks `Delete <term>?` from the button `Delete <term>`. `Delete correction` removes it, shows the toast `Correction deleted`, and puts the focus on the heading.

## How to get to it (user POV)

- Choose `Corrections` in the sidebar.
- Open `/corrections`, or `/corrections?search=<text>`.

## Driving it with browse.mjs

Preconditions:

- `doctor.sh` exits with 0.
- The database has no tenant, so `login()` makes an Admin with no Corrections.

## Gotchas

- The sweep gives `canonicalTerm` a long value in each answer, so the recipe finds a row by the term of the answer, not by the typed term.
- The Server drops a blank mishearing, a mishearing equal to the term, and a repeat in another case. Compare the screen with the answer, not with the typed lines.
