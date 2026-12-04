# Life details go to the model provider

A model reads a Session with no context about the life of the person. It does not know that "Mercy" is a workplace, or that "the 6 AM" is a train. A User now keeps Life details, one fact each, and Cleanup and Summaries read them as context. [The life details spec](../specs/life-details.md) gives the rules.

## Decisions

- **Each Life detail goes to the model provider.** The operator ruled that this is the choice of the User and the Admin. The User writes each fact to give it to the model, and the Admin chose the provider. The page says so (LD-17). The details of a Person still never go to a model provider, because a User writes them for their own use.
- **A Life detail is one fact, not one free-text document.** A proposal then adds, changes, or removes one fact. The User reviews a list of small changes, and two proposals never conflict on one block of text.
- **AI proposes, and the User accepts.** This is the rule of Suggestions and People proposals. A wrong reading of one Session cannot change the context of each later Cleanup.
- **Cleanup proposes changes from a Session in the first release.** A Session that says "my first day at the new job" makes a `Change` proposal. The operator asked for it in the first release.
- **A Life detail is not a Person.** A name in a Life detail is words. The directory of People has one owner.

## Considered options

- **One free-text profile.** We did not choose this option. A proposal would be a change to the whole text, which is hard to review and to apply when two Sessions propose changes.
- **Fixed fields, such as workplace and home town.** We did not choose this option. A life does not fit a fixed set of fields, and the model reads sentences well.
- **Keep Life details on the Server and out of the prompt.** We did not choose this option. The facts have no use if the model cannot read them.

## Consequences

- Each Cleanup and Summary call is longer by the size of the Life details. LD-3 limits a User to 100 Life details.
- The `OnDevice` Cleanup engine of iOS cannot read Life details until the iOS client reads them from the Sync feed (LD-22).
