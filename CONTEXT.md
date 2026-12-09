# Recall

A self-hosted journal. A person opens the phone, dictates, and the entry is captured with no friction. AI can make a polished copy of the words, and it never changes the words of the person.

## Language

A rule that ends in _(agent default)_ is a choice of an agent, not a ruling of the operator. The operator can change it.

### Journal

**Session**:
The root of the journal: one act of journaling by a User. A Session has no parent, and a Journaling day holds any number of Sessions. A bare "Session" always means this. The record of a login is always an Auth session.
_Avoid_: Entry (the Session is the entry)

**Journaling day**:
The calendar day of a Session in the time zone that its device used when the Session started. A Session stores absolute UTC and that zone. The Journaling day is a grouping that the app derives from the two, and it is not a record. A Session keeps its day when the User travels or changes the zone of the settings.
_Avoid_: Date, parent day

**Raw**:
The words that the User wrote or dictated. It is the source of truth that the User owns. The User can edit it at any time, and AI never changes it.
_Avoid_: Original, transcript

**Cleaned**:
The polished copy of Raw that Cleanup makes. The User can also edit it by hand. A new Cleanup replaces it, and the prior copy stays as a Revision. If the copy has edits by hand, Cleanup warns the User first.
_Avoid_: Edited, final, processed

**Passage**:
A run of the blocks of the current Raw whose words came the same way: from one Take, typed by the User, or unmarked. Words that the User pastes or dictates with the mic of the keyboard are typed. Unmarked words are from before Recall kept this, or from an import. The margin of the Takes style shows the Take, the time of the typing, or nothing. Cleaned and a Revision have no Passages.
_Avoid_: Part (a part of the audio of a cloud transcription), segment, block, provenance (who set a Topic)

**Draft**:
The current, autosaved working text of Raw or of Cleaned. A Draft changes, and a Revision does not.

**Revision**:
An append-only snapshot of Raw or of Cleaned, made at a save point. Each change to the text makes one, and that includes the change that a Person rename or a Person delete makes _(agent default)_. Revisions are history inside one Session, and search reads only the current state. The one exception to append-only: a transcript chunk replaces the Revision of the chunk just before it while that Revision is still the Draft, because the new chunk holds each of its words. So a Recording keeps one Revision of its text, not one for each chunk, and the numbers of the Revisions of Raw can have gaps _(agent default)_.
_Avoid_: Version (the concurrency token of a row), history entry

**Draft save rule**:
The rule for two saves of one Draft. A save wins only from the number of the current Draft. Each other save loses and stays as a Revision, so no words go away. A transcript chunk is not a save, and it moves the number, so a save from before the chunk loses.
_Avoid_: Last-write-wins, which is the older rule on the save time. Conflict, merge

**Stale**:
The state of a Session whose current Raw Draft is at a newer Revision than the Revision that the last successful Cleanup read. It has this one definition. An edit of Cleaned by hand and a save that lost do not make a Session stale. A Person rename also does not. If the rename makes a Raw Revision on a Session that is not stale, the Revision that the last Cleanup read moves to the new Revision. A stale Session stays stale. These three rules on a rename are one choice _(agent default)_.
_Avoid_: Dirty, outdated

**Client session ID**:
The ID that a client makes for a Session before it has a connection, so a replay of the create finds the same Session. It is unique for one User. It is not an OAuth client ID.

**Sync feed**:
The ordered list of each change in the journal of one User. A client pulls it from a cursor and gets each changed row once, in its newest state.
_Avoid_: Change log (the Audit log records who changed what)

**Tombstone**:
The line that the Sync feed keeps for a deleted row. It holds the IDs of the row and no words.
_Avoid_: Soft delete (the deleted words are gone)

### AI

**Cleanup**:
The work that reads Raw and makes Cleaned, the Synopsis, the Suggestions, and the People proposals. A person starts it at any time. On the `Server` engine, it continues after the client closes. A Session has no lifecycle, so Cleanup never completes a Session.
_Avoid_: Processing, evaluation

**Cleanup status**:
Where a Session stands with Cleanup: `NotRun`, `Running`, `Clean`, `Stale`, or `Failed`. `Stale` comes from the definition of Stale and is never stored.

**Cleanup engine**:
Where the model of a Cleanup runs: `Server`, or `OnDevice` on the iPhone of the User. The User picks a default engine and can override it for one run. The engine does not change what a Cleanup is or what it makes.
_Avoid_: Runner, provider

**Model provider**:
The AI service that an Admin connects for the app. The `Server` engine uses it.
_Avoid_: Bare "provider", which can also mean an Identity provider

**Transcription engine**:
What turns audio into Raw: the server, a cloud model, or a speech model on the device. A cloud model is an engine only for a provider that accepts audio. On 2026-11-06, the OpenAI and Gemini APIs accept audio, and the Anthropic Messages API does not. It is not a Cleanup engine.
_Avoid_: Recognizer, bare "engine"

**Recording**:
The audio of one upload to a Session, with its slices, its status, and the point up to which its text is in Raw. Audio that did not become text stays stored, and the Recording says why. It holds the audio of one Take.
_Avoid_: Clip, upload, audio file

**Take**:
One recording into one Session, from the press of Record to the stop, on any Transcription engine. It has a start time and a length, and its words join Raw. A Take on the server engine has a Recording. A Take on an engine of the phone has none.
_Avoid_: Clip, capture (the act of dictation on the phone), segment

**Synopsis**:
The short AI recap of one Session. A Summary covers a period, and a Synopsis does not. A Person rename does not change a Synopsis, so it can keep the old name _(agent default)_.
_Avoid_: Recap, abstract

**Correction**:
A term of one User, with its common mishearings, that fixes dictation mistakes in Cleaned. The cloud engine also gets each term, with no mishearing, as a hint when it hears the audio. By default it is a hint to the model, and a User can flag it to replace the words each time. A term with no mishearings is a known word. The model gets the term alone, and spells it right where the text holds a word that sounds like it and does not fit the context. It never changes Raw.
_Avoid_: Lexicon, vocabulary, dictionary

### Metadata

**Topic**:
A life-area tag on a Session, such as work or trips. Each User has their own Topics, and a Session can have many. A Topic is the only metadata with Provenance.

**Provenance**:
Who set a Topic: `UserSet` or `AiSuggested`. AI never replaces a `UserSet` Topic.
_Avoid_: Source, origin

**Mood**:
How the User felt: a known mood or the free text of the User. A Session can have many Moods, and a Mood has no Provenance.

**Activity**:
What the User physically did while journaling: a known activity or the free text of the User. A Session has exactly one, and only the User sets it. The value `None` means that the User did not say, and there is no other unset state. Life areas are Topics, and feelings are Moods.
_Avoid_: Unset, null activity

**Person**:
A record in the directory of one User. A mention in the text refers to the Person, and the People of a Session are the Persons that its Raw and its Cleaned mention. A rename changes the label of each mention and makes a Revision of each text that changes _(agent default)_. A delete turns each mention in the current Raw and Cleaned into its label as plain words, so no word of the User goes, and makes a Revision of each text that changes. The older Revisions keep their mentions, and a Synopsis and a Summary keep the name, because the name stays in the words. A client shows a mention whose Person is not in the directory as its label, with no link _(agent default)_. Two People can have one label. Their optional details, a full name and notes, tell them apart, and a mention shows only the label. The details never go to a model provider.
_Avoid_: Contact, person tag

**Suggestion**:
A Topic or a Mood that AI proposes, which the User accepts or rejects. It is not metadata until the User accepts it. A Person is never a Suggestion.

**People proposal**:
A name that Cleanup proposes as a mention of a Person, which the User approves or rejects one Person at a time. An approval adds the mention to Cleaned. A User can turn off this review, and then Cleanup adds the mentions itself, except for a name that two or more People have. Cleanup never picks one of them, so that name stays a People proposal until the User picks the Person or adds a new one.
_Avoid_: People suggestion

**Location**:
An optional single point (latitude and longitude) on a Session from its creation. The User opts in, and the default is off. The User can decline it for one Session.
_Avoid_: Place, address

### Life details

**Life detail**:
One fact of the life of a User, in their words, such as "I work as a nurse at Mercy Hospital". Cleanup and Summaries read each Life detail as context, so each one goes to the model provider. Only the User adds, changes, or deletes one, by hand or by an accept. It is not a Person, and a name in it does not add to the directory of People.
_Avoid_: Profile (the name and the email of a User), memory, fact

**Life detail proposal**:
A change to the Life details that AI proposes: an add, a change, or a remove of one Life detail. Cleanup makes one from a Session, and an update makes one from the words that the User says on the Life details page. The User accepts or rejects it, and either one deletes it.
_Avoid_: Life detail suggestion (a Suggestion is a Topic or a Mood)

### Summaries

**Summary**:
An AI narrative of one User over one period: `Day`, `Week`, `Month`, `Quarter`, or `Year`. The User, the period, and the date are the key of a Summary. Summaries roll up as needed. A period with no sources has no Summary.
_Avoid_: Report, digest

**Roll-up**:
The sources of a Summary. Day and Week read Sessions, and each reads Cleaned when it is present and Raw when it is not. Month reads Day Summaries, Quarter reads Months, and Year reads Quarters. A Week can cross two Months, so it is outside that chain. _(agent default)_

**Stale summary**:
A Summary whose sources changed after it was made. A Person rename counts as a change, so that a Summary does not keep the old name _(agent default)_. The change goes up the chain to each Summary that reads it. A missing or stale Summary generates when a person opens its period, and a nightly job handles the stale periods _(agent default)_.

**Failed summary**:
A Summary whose last run gave no words. It shows a closed reason, such as no model provider, and never shows as ready with empty words. A person can open the period again to retry.

### Imports

**Import batch**:
A draft area that an agent fills with journal text from another app, such as "Notion 2019-2023". It is outside the journal: no timeline, Summary, Cleanup, or Sync feed sees it. A batch is Open until the accept, which makes a Session of each kept Import entry. The batch then stays as the mark of those Sessions. Recall does not parse a source. The agent does.
_Avoid_: Draft session, staging, upload

**Import entry**:
One entry of an Import batch, which the accept makes into one Session. It holds the layer of the agent (the Client session ID, the date and the position in the source day, a time from the text, a zone, Raw, the Moods, and the Topics) and the layer of the review (a reject, or an edit of the words or the time). It is not a Session, and it has no Revisions and no Tombstone.
_Avoid_: Draft session (an Import entry is not a Session)

**Import review**:
The check of an Import batch by its person before the accept. It is on by default. While it is on, only the person, in a browser, accepts a batch. When the person turns it off, the agent can accept its own batch.

### Identity

**User**:
A person with a login, and the owner of their journal data. Recall keeps one seeded tenant, so a tenant does not separate one person from another. All journal data belongs to exactly one User. A delete removes the journal and keeps the row of the User with its ID and its identifier, and with no name, email, or username.
_Avoid_: Account

**Role**:
A named set of permissions: `Admin`, `UserManager`, or `Auditor`. A User has any number of Roles. The permissions of each Role add up, and the overrides of the User go on top: an added permission that no Role gives, or a removed permission that a Role gives. An add of a Role gives back each removed permission of that Role. The journal of a User needs no permission, so no Role and no override can take it away.
_Avoid_: Group, permission set

**Admin**:
A User with the Role `Admin`, which gives each permission. An Admin manages users, app-wide settings, and system health. An Admin has no access to the journal of another User.
_Avoid_: Superuser

**Member**:
A User with no Role: full use of their own journal and no admin pages. An added permission can still give a Member one admin page.

**Owner**:
The person whose first login on a new install created its tenant. An Owner is an Admin. No row marks this place, so the server takes the oldest linked Admin of the oldest live tenant. When that Admin loses the role, the next oldest linked Admin becomes the Owner, and the former Owner gets a refusal. Control of the data directory can move this place to another identity.
_Avoid_: Root, superadmin, first user

**Privacy invariant**:
No User, an Admin included, can read the journal data of another User.

### Authentication

**Auth session**:
The record at the Server of one signed-in device, a browser or a native app, or of one personal access token that a person made for a script or an MCP client. A person can have several. It keeps working when the identity provider is down.
_Avoid_: Cookie session, user session, login, BFF session

**IdP session**:
The user's signed-in state at the identity provider. It proves who a person is at login. Then it has no link to an auth session, so one can end and the other stays.
_Avoid_: SSO session, provider session

**Personal access token**:
A value that starts with `rcl_pat_`, which a person makes in the app and pastes once into a script or an MCP client. The client then calls the API and `/mcp` as that person, with only the permissions that both the person and the grant of the token hold. The grant and the journal access (none, read, or read and change) are fixed when the token is made. It is not the access token `rcl_at_` of a native auth session.
_Avoid_: API key, access token

**Identity provider**:
The external OpenID Connect server that proves who a person is at login, for example Keycloak.
An install has any number of them, or none yet.
_Avoid_: OP, IdP server

### Concurrency

**Version**:
An integer column of the row of an aggregate root. The save sets it to 1 on an add and adds 1 on each update. It is opaque, so compare it only for equality. A change to an owned child also gives the root a new version.
_Avoid_: Row version, ETag, revision

**Stale version**:
A change that the caller based on a version that is no longer current. The caller loads the record again and repeats the change.
_Avoid_: Concurrency conflict, already exists

**Run again**:
What the server does with a command that sends no version when another save changed its aggregate first. The command runs again on the new rows. See `IRunsAgainWhenRaced`.
_Avoid_: Retry, replay

**Concurrent change**:
A command with no version that lost the race on each run again. The caller can send the same request again.
_Avoid_: Stale version, timeout

### Agents

**First-party client**:
A client of this app: an auth session, or Swagger UI. A user who signs in through it acts with all of their own permissions.
_Avoid_: App client, main client

**Agent**:
An OAuth client other than the first-party client that a tenant lets act in the tenant, with a JWT from the provider at `Auth:Authority`. It is either a delegated agent or a machine agent. The API and `/mcp` take its token as a bearer token.
_Avoid_: Bot, integration, app

**Delegated agent**:
An agent that acts for a signed-in user of its tenant. It holds only the permissions that both the user and its grant have.
_Avoid_: Assistant, on-behalf-of client

**Machine agent**:
An agent that acts for itself in one tenant, with no user. It holds its grant. Only the operator binds a client to a tenant as a machine agent.
_Avoid_: Service account, machine client

**Grant**:
The permissions that a tenant gives an agent. It is the most that the agent can hold. Nobody can grant a permission that they do not hold.
_Avoid_: Scope, consent

**All-tenants client**:
An OAuth client that the operator trusts to read, or to manage, the data of all tenants, with a JWT from the provider at `Auth:Authority`. It acts for itself, with no user. It is the one caller of `POST /api/v1/users/initiate`.
_Avoid_: Admin client, super client

**Unknown client**:
An OAuth client that is not the first-party client, not an all-tenants client, and not an agent for the token. It sees no data and holds no permission.
_Avoid_: Unregistered agent, guest

### Decisions

**Decision shape**:
One load into a case record, one pure decision by an ordered list of rules, and one save. A rule set with two callers, or a rule that reads facts from more than one aggregate, uses it.
_Avoid_: Decision pattern, rule engine

**Case record**:
A record that holds each fact that one rule set reads. One loader fills it, and each caller of the rules uses that loader.
_Avoid_: Context, snapshot, request model

**Refusal**:
The answer of a rule that blocks a change. It is one kind of a closed set, with the request field and the message, and the handler maps each kind to an exception.
_Avoid_: Error code, failure reason

**Proof type**:
A type that only the decision makes, which the write method takes, so the write cannot run without the check.
_Avoid_: Token, ticket, witness

### Support

**Support bundle**:
The one zip that an Owner downloads to get help: the log and telemetry files, the version, and the settings with the secrets hidden. It holds no journal text.
_Avoid_: Diagnostics dump, debug archive

### Files

**File store**:
The folder on the local disk that keeps the bytes of files, such as audio. A write ends with an atomic rename, so a reader sees a whole file or no file while the root is one file system.
_Avoid_: Object storage, bucket, blob store

**File key**:
The relative path of one file or one folder in the file store. A value with a segment that climbs out of the root of the store cannot be a file key. All the files of a tenant are under the folder `tenants/{tenantId}`, and a tenant delete deletes that folder.
_Avoid_: Object key, storage key
