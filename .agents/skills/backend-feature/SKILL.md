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

   ```bash
   dotnet run scripts/new-feature.cs -- SupplyItem --entrypoints http,mcp \
     --fields "Name:text, Notes:text?, Code:text:public, Quantity:int, IsActive:bool, ReceivedOn:date, CountedAt:instant"
   dotnet run scripts/new-feature.cs -- Delivery --entrypoints http,mcp \
     --fields "Title:text, SupplyItem:ref, DueOn:zoned-date"
   ```

   - For a `zoned-date`, get the current day at the place with `ZonedDate.TodayAt(TimeZone, now)`, not with the date of the server.
   - For a `ref`, add the parent with the script first.

Before you push a change to `scripts/new-feature.cs` or to a `// new-feature:<slot>` marker, run `dotnet run scripts/ci/new-feature.cs`. It runs the steps of the `new-feature` CI job on a throwaway copy of the checkout, so it does not change your files.

### Write the domain rules

The script writes generic rules. Make them the rules of the domain:

1. In the entity, set each max length, minimum, and maximum. The script writes each message from the names of the entity and the property, for example `Please give the supply item a value for "Received on".` Rewrite a message when a user needs other words to understand it (`docs/messages.md`). Update the messages in the unit tests of the entity to match.
2. Check each `[Sensitive]` and `[NotSensitive]` mark (`docs/backend/audit-log.md`).
3. Make each value that a person names into a value object, such as `EmailAddress` (`docs/backend/domain-entities.md`).
4. Add the guards and the business methods. For a rule that two callers share, or a rule that reads more than one aggregate, use the decision shape (`docs/backend/features-and-cqrs.md#one-rule-set-for-two-callers`).
5. Make the rules in `SharedTestHelpers/Fakes/<Plural>/<Entity>Rules.cs` give realistic values.
6. For a `ref`, decide what the delete of the parent does with the entities that refer to it: refuse, delete them too, or clear the reference. Run its load and save in `RootLock.Tenant.RunExclusiveAsync` (`docs/backend/domain-events.md`, `docs/backend/concurrency.md`).
7. If a unique value, a second foreign key, or a child entity is necessary, change the configuration and add a migration (`docs/backend/entity-configurations.md`).
8. Regenerate and commit the API contract with the `api-contract` skill.
9. Run `dotnet build Recall.slnx` and `dotnet test --solution Recall.slnx`.

The script writes only a root that a tenant owns. For a child entity, an entity of all tenants, or a read model of a view, write the files by hand. Use the files of a generated feature as the pattern, and the checklist of `docs/backend/audit-log.md`.

## 2. New Property

Change each of these files:

| File | Change |
|------|--------|
| `<Entity>.cs` | The property with a private setter, its max length or range constants, and its check in `Validate<Entity>` |
| `Models/<Entity>ForCreation.cs`, `<Entity>ForUpdate.cs` | The property, if it is set at creation or if it can change |
| `Dtos/<Entity>Dto.cs`, `<Entity>ForCreationDto.cs`, `<Entity>ForUpdateDto.cs` | The property. A text value has `[SchemaMaxLength]` |
| `Mappings/<Entity>Mapper.cs` | A map for a value object |
| `Databases/EntityConfigurations/<Entity>Configuration.cs` | `HasMaxLength`, or `ComplexProperty` for a value object |
| Each MCP tool that makes a creation or an update DTO | A parameter for the property |
| The input and the blueprint in `SharedTestHelpers/EntityGraphs/` (`<Entity>Input.cs` and `<Entity>Blueprints.cs` for a scripted entity, else `Inputs.cs` and `Blueprints.cs`), and `<Entity>Rules` in `Fakes/` | The input property, the factory value, and a `Derive` for a required value |
| `StringColumnLengthTests` | Each new text column, in `CallerColumns`, `FixedOptionColumns`, or `ServerWrittenColumns` |

`AuditSensitivityTests` and `ModelSnapshotTests` also check a new property. `BlueprintColumnFitTests` checks only the hand-written blueprints, so give each new text value a rule in `<Entity>Rules` that fits the max length. Otherwise the shape fake makes a random string that knows neither the max length nor the domain rules, and unrelated tests fail.

Check a required text value with `ThrowWhenNullOrWhitespace` first. Check each text value with `ThrowWhenLongerThan` and `ThrowWhenHasCharacterNotStorable`. Put the checks of a nullable value in an `is not null` block.

Add a migration: `dotnet tool exec dotnet-ef@<version> --yes -- migrations add Add<Property>To<Entity> --project Recall.Server --startup-project Recall.Server --output-dir Databases/Migrations`. The version is the `Microsoft.EntityFrameworkCore.Design` version in `Directory.Packages.props`. Then regenerate and commit the API contract with the `api-contract` skill.

A new required parameter of an MCP tool that exists needs a new tool name. To keep the name, add an optional parameter with the default `null` after `CancellationToken` ("MCP versions" in `docs/backend/endpoints.md`).

## 3. New Operation

1. Choose where the rule lives. Use the decision shape when a second caller needs the same rules, or when a rule reads more than one aggregate. Otherwise, use a guard on the entity.
2. Add the method to the entity. Queue a domain event with a name in the past tense (`docs/backend/domain-events.md`).
3. Pick the concurrency tool from `docs/backend/concurrency.md`: a version, a run again (`IRunsAgainWhenRaced`), or a lock.
4. Write the command in `Features/<Action><Entity>/<Action><Entity>.cs`. Make the checks in the order of `docs/backend/features-and-cqrs.md#the-order-of-the-checks`.
5. If the SPA shows a button for the action, add the action to the action value object of the entity, and call `GuardAllows` after the load (`docs/backend/domain-entities.md#allowed-actions`).
6. Add one adapter file for each entrypoint that the callers need (`docs/backend/endpoints.md`). The `[ToolAccess]` of an MCP tool matches the check of the handler.
7. Add the telemetry with the `feature-telemetry` skill.
8. Add the tests with the `writing-tests` skill.
9. Regenerate and commit the API contract with the `api-contract` skill.

A new permission needs a `Permission.Names` constant, a `PermissionEnum` entry, a factory method, its name in `PermissionTests`, and a migration that gives it to the admins. The script writes these lines for a new entity. Use them as the pattern.
