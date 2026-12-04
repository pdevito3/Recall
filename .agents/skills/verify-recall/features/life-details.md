# Life details

A User keeps Life details at `/life-details`: facts of their life, such as where they work and where they live. Cleanup and Summaries read them as context, so each one goes to the active model provider. An update that the User types, and each Cleanup, can propose a change. No Life detail changes before the User accepts a proposal. See `docs/specs/life-details.md`.

## Sub-features

- `invitation` shows, on the empty journal of a User with no Session and no Life detail, the line `Recall understands your entries better when it knows where you work, where you live, and who is close to you.` and the link `Tell Recall about your life` to `/life-details` (LD-18).
- `page` shows the heading `Life details` and a line that says that each fact goes to the model provider that an Admin connected (LD-17).
- `list` shows `Your life details` with `Add life detail`, and each fact with `Edit <fact>` and `Delete <fact>`. A fact or a proposal over 40 characters gives its buttons only its start up to a word, then `…` (`excerptOf`). The empty list shows `You have no life details yet. Add one, such as where you work or who you live with.`. The dialog `Add a life detail` or `Edit life detail` has the field `Life detail` and `Save life detail` (LD-4).
- `update` has the field `Tell Recall what changed` and `Propose changes`. The hint above the field says that an entry can also carry a change once the User runs Cleanup on it, and that a Cleanup on the iPhone proposes none (LD-21). The Server sends the words and each fact to the model provider. A failure shows its message under the field, and the words stay (LD-5, LD-6).
- `proposals` shows `Proposed changes`, each with its kind (`Add a life detail`, `Change a life detail`, `Remove a life detail`), `Now: <fact>` for a change or a remove, `New: <words>`, and its source: `From your entry of <day>` (a link to the entry) or `From an update`. `Accept …` opens a dialog in which the User can edit the words of an add or a change (LD-13). `Reject …` deletes the proposal (LD-11, LD-19).

## How to get to it (user POV)

- Choose `Life details` in the sidebar.
- Choose `Tell Recall about your life` on the empty journal.
- Open `/life-details`.

## Driving it with browse.mjs

Preconditions:

- `doctor.sh` exits with 0.
- The solution is built, so `tests/Recall.FakeModelProvider/bin/Debug/net10.0/Recall.FakeModelProvider.dll` exists. The recipe starts the fake on a free port with a new key in its environment, so no key is in a file or a capture.
- The database has no tenant, so `login()` makes an Admin with an empty journal.

- **Provider.** Connect the fake at `Model providers`, test it, pick its model, and choose `Make active`.
- **Invitation.** Open `/`. `GET /api/v1/life-details` has no detail, and the invitation shows. Choose it: the page `Life details` opens with the empty list.
- **Add.** Choose `Add life detail`, fill `Life detail`, and choose `Save life detail`. The `POST` gives 201, the row shows the text of the answer, and the fake counts no new call.
- **Update fails.** Set the fake to answer 500 through `POST /control`. Fill `Tell Recall what changed` and choose `Propose changes`. The `POST /api/v1/life-details/updates` gives 422, the message shows, and the words stay in the field.
- **Update.** Set the fake back, and choose `Propose changes` again. The answer has one `Add` with no source Session, the proposal shows `From an update`, the field is empty, and the list still has one fact.
- **Accept with an edit.** Choose `Accept the new life detail “<words>”`, change the words, and choose `Accept`. The body has the edited words, the 204 comes back, and the list shows the edited fact.
- **Cleanup.** Write an entry in `New entry` that says a fact changed, and choose `Done`. The invitation is gone. Open the entry. Set the fake `reply` to a Cleanup answer that keeps the words and has `lifeDetailChanges` (a change of fact 1 and an add). Choose `Run Cleanup` and wait for `Cleaned is current.`. `Your words` still holds the words.
- **Decide.** Choose `Life details` in the sidebar. The `GET` has the two proposals with the Session as source, and the change shows `Now: <old fact>` and a link to `/sessions/<id>`. Accept the change: the fact takes the new words. Reject the add: no proposal is left, and the list keeps two facts.
- **Phone.** At 390 px the page does not scroll sideways.
- **Proof.** Run `node $S/scripts/browse.mjs $S/recipes/life-details.mjs`. The captures `empty-journal-invitation`, `life-details-empty`, `life-detail-added`, `update-failed`, `update-proposed`, `update-accepted`, `entry`, `cleaned`, `cleanup-proposals`, `cleanup-decided`, and `life-details-phone` show each state. `LifeDetailCleanupTests` proves that the Cleanup prompt lists each fact by number, because a browser run cannot see the prompt.

## Gotchas

- The fake answers each call with `reply` while it is set, also an update. Set it just before `Run Cleanup`, and set the fake back after the Cleanup.
- The number of a fact in a Cleanup answer is its place in the list of the prompt, oldest first.
- An update calls the model provider in the request, so `Propose changes` can take some seconds. Wait for the response, not for a time.
