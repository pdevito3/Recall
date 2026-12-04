# Spec: life details

## 1. Scope

A User tells Recall the facts of their life: where they work, where they live, their routines, and the people near them. Cleanup and Summaries read these facts as context, so that a name, a workplace, or a routine in a Session is clear to the model. A User adds and changes the facts on one page at any time. Cleanup can also propose a change when a Session says that a fact changed, such as a new job.

AI never changes a Life detail by itself. Each change that AI proposes waits for the User to accept it.

The Sync feed carries Life details and proposals (LD-20). This spec leaves out the iOS client, which a later unit adds (LD-22). It also leaves out a Person that comes from a Life detail. A name in a Life detail is words, and the directory of People does not change.

Each Life detail goes to the model provider that an Admin connects. The operator ruled that this is the choice of the User and the Admin, because the User chose to write the facts and the Admin chose the provider. The details of a Person stay private, as SES rules give.

## 2. Entities and states

| Entity | Root of | Fields that a user sets | States |
|---|---|---|---|
| `LifeDetail` | | text | None |
| `LifeDetailProposal` | | None. Cleanup or an update writes it. | Open. An accept or a reject deletes it. |

A `LifeDetailProposal` has one kind:

| Kind | Target | Text | What an accept does |
|---|---|---|---|
| `Add` | None | The new fact | Creates a `LifeDetail` |
| `Change` | One `LifeDetail` | The new words of the target | Replaces the text of the target |
| `Remove` | One `LifeDetail` | None | Deletes the target |

A proposal names its source: the Session that its Cleanup read, or none for an update on the Life details page.

## 3. Rules

| ID | Rule | Enforced by | Backstop |
|---|---|---|---|
| LD-1 | A Life detail and a Life detail proposal belong to one User. Only that User reads, changes, accepts, or rejects them, and a route of another User gives 404. | Each handler of the domain | `IJournalOwned` filter |
| LD-2 | The text of a Life detail is 1 to 500 characters after a trim. The text of an `Add` or a `Change` proposal obeys the same limit. | `LifeDetail`, `LifeDetailProposal` | Column length |
| LD-3 | A User has at most 100 Life details, so that the context of a model call stays small. An add or an accept past the limit gives 422 with a message that names the limit. _(agent default)_ | `AddLifeDetail`, `AcceptLifeDetailProposal` | |
| LD-4 | The User adds, edits, and deletes a Life detail on the Life details page with no model call. | `AddLifeDetail`, `UpdateLifeDetail`, `DeleteLifeDetail` | |
| LD-5 | An update is words that the User dictates or types on the Life details page to say what changed. The Server sends the words and each current Life detail to the model provider and stores the answer as Life detail proposals. No Life detail changes before an accept. The proposals are the whole job of an update, so an answer with no list of `lifeDetailChanges` gives 422 and stores nothing. | `ProposeLifeDetailUpdate`, `LifeDetailAnswer.Parse` | |
| LD-6 | With no model provider, an update gives a clear failure that tells the User to ask an Admin to connect one, and the words of the update stay in the field. | `ProposeLifeDetailUpdate`, the page | |
| LD-7 | Each Cleanup gets each current Life detail of the User as context. The prompt says that the facts are context, and that Cleaned keeps the meaning of Raw. | `CleanupPrompt` | |
| LD-8 | A Cleanup can propose an `Add`, a `Change`, or a `Remove` when its Session states a new fact or a change to a Life detail. Each proposal names the Session. The proposals are an extra of a Cleanup, so an answer with no `lifeDetailChanges`, or with a value that is not a list, completes the Cleanup with no new proposals and keeps the open proposals of its Session (LD-10). The Server logs a value that is not a list at `Warning`, with no words of the journal. The operator ruled this. | `CleanupPrompt`, `LifeDetailAnswer.CleanupReadingOf`, `CleanupJob`, `CleanupCompletion` | |
| LD-9 | A Cleanup or an update proposes nothing that is already true or already open: no `Add` whose text is the same as a Life detail or an open `Add`, no `Change` to the words that its target already has, no `Change` that an open `Change` already makes on its target with the same words, and no `Remove` of a target that an open `Remove` already names. One answer makes at most one `Change` or `Remove` for each target. An update replaces no proposal, so a `Change` with other words can stay open beside an earlier one on the same target. The text compare ignores case and the spaces at the ends. | `LifeDetailProposalPlan`, which `CleanupCompletion` and `ProposeLifeDetailUpdate` call | |
| LD-10 | A new Cleanup of a Session replaces the open proposals of that Session, so a Session never holds proposals from an old reading of its words. Only an answer with a list of `lifeDetailChanges` is a reading, and an empty list replaces the open proposals with none. A Cleanup result from a device (LD-22), or an answer with no list (LD-8), did not read the Life details, so it proposes nothing and keeps the open proposals of its Session. The operator ruled this. | `LifeDetailProposalPlan`, which `CleanupCompletion` calls. `RecordCleanupResult` and `LifeDetailAnswer.CleanupReadingOf` send `LifeDetailReading.NotRead`. | |
| LD-11 | An accept applies the proposal by its kind and deletes it in one save. A reject deletes it. | `AcceptLifeDetailProposal`, `RejectLifeDetailProposal` | |
| LD-12 | A delete of a Life detail deletes each proposal that targets it. A delete of a Session deletes each proposal that names it. | `DeleteLifeDetail`, `AcceptLifeDetailProposal`, `DeleteSession` | Foreign keys on the target and on the source Session, with no cascade, because a proposal is a root of its own in the audit log. A save that leaves a proposal fails, and the command runs again on the new rows. |
| LD-13 | The User can edit the text of an `Add` or a `Change` proposal before the accept. | `AcceptLifeDetailProposal` | |
| LD-14 | Each Summary run gets each current Life detail of the User as context. A change to a Life detail does not make a Summary stale. _(agent default)_ | `SummaryPrompt` | |
| LD-15 | Life details never change Raw. | `CleanupCompletion` | |
| LD-16 | The text of a Life detail and of a proposal is sensitive in the audit log. | `[Sensitive]` | `AuditSensitivityTests` |
| LD-17 | The Life details page says that the facts go to the model provider that an Admin connects. | The page | |
| LD-18 | A User with no Session and no Life detail sees, on the empty journal, an invitation to tell Recall about their life, with a link to the Life details page. | The journal page | |
| LD-19 | The Life details page shows the open proposals with their source Session, and the User can reach the page from the navigation at any time. | The page | |
| LD-20 | The Sync feed carries each Life detail and each open proposal in its newest state. A row that is gone leaves a tombstone with the entity type `LifeDetail` or `LifeDetailProposal`: a delete, an accept, a reject, a delete of LD-12, and a proposal that a new Cleanup replaces (LD-10). A change to the words of a target sends the Life detail and not the proposal, so a device reads the words of the target from its synced Life details. Each Life detail and proposal that existed before the feed gets a feed row, so a pull from the start gets it. | `GetSyncChangePage`, the migration `FeedLifeDetailsToSync` | Triggers on `life_details` and `life_detail_proposals` |
| LD-21 | The Life details page tells the User that a Session can also carry a change, that the User must run Cleanup on that Session for a proposal (LD-8), and that a Cleanup on a device proposes nothing (LD-10). | The page | |
| LD-22 (later) | The iOS client reads Life details and proposals from the Sync feed, and its `OnDevice` Cleanup engine reads the Life details as context. The first launch of the iOS build that reads Life details pulls the feed from the start, because earlier builds read past those rows. | | |
