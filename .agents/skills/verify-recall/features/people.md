# People

A person keeps the People that entries tag at `/people`. Two People can share one name, such as two Janes. Each can hold an optional full name and notes that tell them apart, and a mention in an entry still shows only the name. When a Cleanup finds a name that two or more People have, it tags none of them, and the People proposal on the entry shows the details of each and lets the person choose. The proposal reads the People again each time the entry opens, so a second Person of the name that a person adds after the Cleanup is also a choice.

## Sub-features

- `list` shows `Your people`: each name, with the full name and the notes under it when the Person has them. Long notes show three lines.
- `add` adds a Person from the field `Add a person` and the button `Add`.
- `details` opens the dialog `Details of <name>` from the button `Edit the details of <name>`, with `Full name` and `Notes`. `Save details` closes it and shows the toast `Details saved`. A blank field clears the detail. A save after another save shows `This person changed after you opened it.` and `Load the latest`.
- `two of one name` on an entry: the proposal of a name that two or more People have now, also People added after the Cleanup, shows `<n> people have this name. Choose the person to tag.`, the list `People named <name>` with the details of each and a `Tag <full name>` button, `Add a new person`, and `Do not tag`. There is no plain `Tag <name>` button.
- `one of one name` on an entry: the proposal shows the details of the one match, `Tag`, `Add a new person`, and `Do not tag`.

## How to get to it (user POV)

- Choose `People` in the sidebar, or open `/people`.
- Open an entry with a People proposal at `/sessions/<id>`, the card `Cleanup`, section `People to tag`.

## Driving it with browse.mjs

Preconditions:

- `doctor.sh` exits with 0.
- The database has no tenant, so `login()` makes an Admin with no People.

## Gotchas

- Two People of one name have the same `Edit the details of Jane` button. Pick one with `.nth()` in the order of the list.
- A device result needs no model provider, so the recipe does not connect one.
- The sweep gives each name a long value, so the recipe reads each name and full name from an API answer, not from a literal such as `Jane`. It types the whole label after `@`, because a part of the label also gets an option to add a new person.
