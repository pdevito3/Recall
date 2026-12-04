---
name: backend-feature
description: Scaffolds backend features including new domain entities, new properties on existing entities, and new business operations. Use when creating a new domain entity, extending an existing entity with new properties, or adding new business features/commands.
allowed-tools: Read, Glob, Grep, Write, Edit, Bash(dotnet:*, ls:*, mkdir:*, pnpm:*)
---

# Backend Feature

Three tasks:

1. A new entity: run `scripts/new-feature.cs`, then write the domain rules.
2. A new property on an entity that exists.
3. A new business operation on an entity that exists.

The files that the script writes are the reference for each pattern of a CRUD feature.

Read the rule doc of each area in `docs/backend/` before you change it.

## 1. New Entity

### Run the script

1. Ask the user for the properties and for the entrypoints of the entity: HTTP, MCP, or none.
2. Run the script from the root of the repo. Run it with no arguments to see the options.

   - `zoned-date` is a day at the place of the entity, such as a due date. The script adds the property `TimeZone`, an IANA ID that the add sets. To get the current day at the place, use `ZonedDate.TodayAt(TimeZone, now)`, not the date of the server.

### Write the domain rules

The script writes generic rules. Make them the rules of the domain:

1. In the entity, set each max length, minimum, and maximum. The script writes each message from the names of the entity and the property, for example `Please give the supply item a value for "Received on".` Rewrite a message when a user needs other words to understand it (`docs/messages.md`). Update the messages in the unit tests of the entity to match.
2. Check each `[Sensitive]` and `[NotSensitive]` mark (`docs/backend/audit-log.md`).
3. Make each value that a person names into a value object, such as `EmailAddress` (`docs/backend/domain-entities.md`).
4. Add the guards and the business methods. For a rule that two callers share, or a rule that reads more than one aggregate, use the decision shape (`docs/backend/features-and-cqrs.md#one-rule-set-for-two-callers`).
5. Make the rules in `SharedTestHelpers/Fakes/<Plural>/<Entity>Rules.cs` give realistic values.
6. For a `ref`, decide what the delete of the parent does with the entities that refer to it: refuse, delete them too, or clear the reference.
7. If a unique value, a second foreign key, or a child entity is necessary, change the configuration and add a migration (`docs/backend/entity-configurations.md`).
8. Regenerate and commit the API contract with the `api-contract` skill.
9. Run `dotnet build Recall.slnx` and `dotnet test --solution Recall.slnx`.

The script writes only a root that a tenant owns. For a child entity, an entity of all tenants, or a read model of a view, write the files by hand. Use the files of a generated feature as the pattern, and the checklist of `docs/backend/audit-log.md`.

## 2. New Property

- A new required parameter of an MCP tool that exists needs a new tool name. To keep the name, add an optional parameter with the default `null` after `CancellationToken` ("MCP versions" in `docs/backend/endpoints.md`).
- Give each new text value a rule in `<Entity>Rules` that fits the max length. Otherwise `AutoFaker` makes text that is too long, and unrelated tests fail at random.

## 3. New Operation

1. Choose where the rule lives. Use the decision shape when a second caller needs the same rules, or when a rule reads more than one aggregate. Otherwise, use a guard on the entity.
2. Add the method to the entity. Queue a domain event with a name in the past tense (`docs/backend/domain-events.md`).
3. Pick the concurrency tool from `docs/backend/concurrency.md`: a version, a run again (`IRunsAgainWhenRaced`), or a lock.
4. Write the command in `Features/<Action><Entity>/<Action><Entity>.cs`. Make the checks in the order of `docs/backend/features-and-cqrs.md#the-order-of-the-checks`. The first statement is the permission check with `IPermissionGuard`.
5. If the SPA shows a button for the action, add the action to the action value object of the entity, and call `GuardAllows` after the load (`docs/backend/domain-entities.md#allowed-actions`).
6. Add one adapter file for each entrypoint that the callers need (`docs/backend/endpoints.md`). The `[ToolAccess]` of an MCP tool matches the check of the handler.
7. Add the telemetry with the `feature-telemetry` skill.
8. Add the tests with the `writing-tests` skill.
