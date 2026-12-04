---
name: test-entity-graph
description: Arranges test data with the entity graph builder in tests/Recall.SharedTestHelpers/EntityGraphs. Use when writing the Arrange step of a unit or integration test that needs domain entities, or when adding a new entity, input, and blueprint to the entity graph.
---

# Test Entity Graph

## Pick the right tool

| You need | Use |
|---|---|
| Entities that exist before the code under test runs | The entity graph |
| The request DTO for a command or an endpoint | The shape fakers in `Fakes/` (for example `FakeUserForCreationDto`) |
| The model for a direct domain factory test | The shape fakers in `Fakes/` (for example `FakeUserForCreation`) |

Do not send a create command (for example `AddUser.Command`) to arrange data. Use the entity graph. Send the command only when the command is the code under test.

## Arrange data in an integration test

1. Start the scenario with `testingServiceScope.StartGraph(out var seed)`.
2. Add entities with the `AddX` methods. Set only the values that the test asserts on.
3. Call `BuildAsync()`. Without this call, nothing goes to the database.

```csharp
var testingServiceScope = new TestingServiceScope();
await testingServiceScope.StartGraph(out _)
    .AddUser(out var user, u => u.Roles = ["Admin"])
    .BuildAsync();

var result = await testingServiceScope.SendAsync(new GetUser.Query(user.Id));
```

## Add a new entity to the entity graph

Do these steps after the entity, its creation model, and its EF configuration exist. The `backend-feature` skill makes those.

1. In `Fakes/[EntityName]/[EntityName]Rules.cs`, add one static method per faked value. Each method takes a `Faker` and returns the value.

   ```csharp
   public static class OrderRules
   {
       public static string Number(Faker f) => f.Random.AlphaNumeric(10);
   }
   ```

   A rule for a time zone picks it from a fixed list that has zones on both sides of UTC, for example `Pacific/Tongatapu` (UTC+13) and `America/Los_Angeles` (UTC-8). Then a test that takes today from the UTC date fails on most days, not only in the evening.

2. Make the shape fakers for the entity use the rules with method groups: `RuleFor(x => x.Number, OrderRules.Number)`.

3. In `Inputs.cs`, add an input class.

   ```csharp
   public sealed class OrderInput
   {
       public string? Id { get; set; }
       public string? Number { get; set; }
   }
   ```

   A test can set `Id` in a customizer. The ID must have the prefix of the entity.

4. In `Blueprints.cs`, add a blueprint. If the entity has no parent, use `Blueprint.FromInput`. If the entity belongs to a parent, use `Blueprint.ChildFromInput` and take the parent key from the parent. Add one `Derive` per input property, except `Id`. Pass `Id = input.Id` to the creation model. The input `Id` is null by default, so the entity makes the ID.

   ```csharp
   public static readonly ChildInputBlueprint<TestSeed, Tenant, OrderInput, Order> Order = Blueprint
       .ChildFromInput<TestSeed, Tenant, OrderInput, Order>(
           () => new(),
           (tenant, input, _) => Server.Domain.Orders.Order.Create(new OrderForCreation
           {
               Id = input.Id,
               TenantId = tenant.Id,
               Number = input.Number!,
           }))
       .Derive(i => i.Number, (_, _) => OrderRules.Number(Faker));
   ```

   The creation model needs a `string? Id` property. Its domain factory keeps the generated ID, or sets the given ID with `if (forCreation.Id is not null) entity.SetId(forCreation.Id);`. If the entity has child rows that copy its ID, the factory must create the children after it sets its ID. Make the shape faker set `Id` to null.

5. In `tests/Recall.UnitTests/EntityGraphs/`, add a test that the child gets the parent key from the anchor.

6. Run `dotnet build Recall.slnx`. Then run the unit tests and the integration tests.

Do not do these things:
