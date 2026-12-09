# Multi-tenancy

The server keeps the data of each tenant separate.

## How it works

1. An entity gets its tenant in one of two ways. It implements `ITenantable`, so it has a `TenantId`. Or it has no `TenantId`, and its configuration calls `ApplyTenanting` with a navigation path to a `TenantId`.
2. `AppDbContext` adds a query filter to each entity that has a tenant. The filter compares the `TenantId` or the navigation path with the scope of the caller. `Tenant` gets the same filter on its `Id`. EF Core puts a query filter only on the root type of an inheritance hierarchy, and a derived type gets the filter of its root. Thus give the tenant to the root type. The model build fails when a derived type has a tenant of its own.
3. `TenantScopeProvider` finds the `TenantScope` of the current request. `AppDbContext` gets this scope once and keeps it. The filter reads the kept scope for each query. If code changes the caller of a live DI scope, for example a test, call `AppDbContext.RefreshTenantScope()`.
4. The context does not set the `TenantId` of a new entity. Set it when you create the entity.

## Make an entity multi-tenant

```csharp
public class MyEntity : BaseEntity, ITenantable
{
    public const string IdPrefix = "myent";

    public string TenantId { get; private set; } = default!;
    // ... other properties

    protected MyEntity() : base(IdPrefix) { } // For EF Core
}
```

In the entity configuration, give `TenantId` the same length and collation as an ID, and relate it to `Tenant`:

```csharp
builder.Property(e => e.TenantId)
    .IsRequired()
    .HasMaxLength(EntityId.MaxLength)
    .UseCollation(EntityId.Collation);

builder.HasOne<Tenant>()
    .WithMany()
    .HasForeignKey(e => e.TenantId)
    .OnDelete(DeleteBehavior.ClientNoAction);

builder.HasIndex(e => e.TenantId);
```

The foreign key to `tenants.id` must have the same collation as `tenants.id`.

## Make a child entity multi-tenant

A child entity can get its tenant through its owner. In the configuration of the child, give the path to the `TenantId` of the owner:

```csharp
builder.ApplyTenanting(line => line.Order.TenantId);
```

The filter then shows a row only if the owner is in the tenant of the caller. The path must go through navigation properties, so give the child a navigation to its owner. Make the foreign key to the owner `Cascade`. The audit log reads the tenant of a change from the aggregate root, and the `Cascade` foreign key makes the owner the root (see [audit-log.md](backend/audit-log.md)). An entity that implements `ITenantable` must be a root. `UserPermission` is an example. An entity with a nullable `Cascade` owner key is a root when the key is null, so it implements `ITenantable` (see [entity-configurations.md](backend/entity-configurations.md#trees)). The context adds the tenant filter when the model is complete, so a context that calls `ApplyTenanting` after the model of `AppDbContext` also gets the tenant filter. A child that gets its tenant this way cannot queue a domain event. The save throws a `NotSupportedException`. See [domain-events.md](backend/domain-events.md#handlers).

## Entities with no tenant filter

`TenantQueryFilterTests` checks the model of `AppDbContext`. Each entity must have the tenant filter, or be on a list in the test that gives the reason why it has no tenant filter. A new entity with no filter fails the test, so you must make a decision for it:

- If the entity holds the data of a tenant, implement `ITenantable` or call `ApplyTenanting`.
- If the entity has no tenant data, such as a login in flight, add it to the list in the test. Each audit entry has a tenant, so such an entity cannot be a `BaseEntity`. Make it a class with `[NotAudited(reason)]`, as `LoginAttempt` is.

An entity with a foreign key to an entity that has the tenant filter holds the data of that tenant. The test fails for such an entity if it has no tenant filter, also when it is on the list.

A query on an entity with no tenant filter shows the rows of all tenants.

## Tenant lookup

`ITenantIdProvider` finds the tenant from the user identifier. The lookup gives a tenant only if the user and the tenant exist and are not deleted. FusionCache keeps the result for 30 minutes. If the database is not available, the fail-safe cache keeps the last result for a maximum of 2 hours.

The provider keeps a missing user for 30 seconds, with no fail-safe. This stops a signed-in user with no user record from causing a database lookup for each query.

`AppDbContext.SaveChangesAsync` removes the stale cached results after the commit, before it returns. `TenantLookupInterceptor` does this step. You do not call the cache in a feature. The context finds the stale results in the change tracker:

- When a user is added, the context removes the cached result of its identifier. The new user sees their tenant on the next request.
- When a user is deleted, or its identifier or its tenant changes, the context removes the cached result of the old and the new identifier. The user loses access on the next request.
- When a tenant is deleted, the context removes the cached result of each user of the tenant. The users lose access on the next request.

When the context removes stale results, it adds a `tenant_lookup.removed` event to the current span. The `app.tenant_lookup.removed_count` tag has the number of identifiers. If the cache fails to remove a result, the context logs an error and the save still returns its result. The old result then stays until it expires.

A lookup can start before the save and finish after the removal. Each removal moves the identifier to a new cache key, so the late result goes to an old key that no request reads.

The Server writes `users` and `tenants` only through the save. A write from outside the Server, such as SQL in a migration, does not remove the cached results. If such a write adds a user, or changes the identifier, the tenant, or the deleted state of a user or a tenant, call `ITenantIdProvider.InvalidateCacheAsync` after the write, or wait until the results expire.

The cache is in the memory of each server instance. There is no distributed cache and no backplane. The removals and the "next request" behavior above are true for one server instance only. If you run more than one instance, the other instances keep the old result until it expires. For example, after a user is deleted through one instance, another instance can still give the deleted user and its tenant for the identifier. Until the result expires, that person reads on that instance the rows of the tenant that need no permission, each permission check gives 403, and the audit log names the deleted user. Add a backplane to FusionCache before you run more than one instance.

A `TenantScope` has one of three values. The filter makes the decision for each value. It does not depend on the data in the rows.

| Current caller | Scope | Rows that the filter shows |
|--------------|-------|----------------------------|
| System work in a system scope (see below) | `TenantScope.AllTenants` | The rows of all tenants |
| A client on one of the two allow-lists, whatever the `sub` of the token | `TenantScope.AllTenants` | The rows of all tenants |
| A user of a first-party client with a user record | `TenantScope.ForTenant(id)` | The rows of this user's tenant |
| A delegated agent (see [Agents](authentication.md#agents)) | `TenantScope.ForTenant(id)` | The rows of the tenant of its user |
| A machine agent | `TenantScope.ForTenant(id)` | The rows of the tenant of its agent record |
| A personal access token (see [Personal access tokens](authentication.md#personal-access-tokens)) | `TenantScope.ForTenant(id)` | The rows of the tenant of its user. Journal rows only with journal access in its grant (see [The journal of a person](#the-journal-of-a-person)) |
| A user of a first-party client with no user record | `TenantScope.NoTenant` | No rows |
| No HTTP request and no system scope | `TenantScope.NoTenant` | No rows |
| Any other caller (an unknown client, an anonymous request) | `TenantScope.NoTenant` | No rows |

`CallerIdentityResolver` decides the caller once for each DI scope. `TenantScopeProvider`, the permission guard, and `InitiateUserAndTenant` read the same answer. EF Core reads the tenant filter synchronously, so `CallerIdentityBehavior` resolves the caller before each MediatR handler. A query outside a MediatR request blocks a thread on the lookups if it is the first read in its scope.

## System work

Work with no HTTP request gets `TenantScope.NoTenant` by default. Examples are a hosted service, a background job, and fire-and-forget work that lost its request. This default fails closed.

If system work must see all tenants, it must opt in. Create the DI scope with `CreateSystemScope()`:

```csharp
await using var scope = scopeFactory.CreateSystemScope();
var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
```

The opt-in applies to this scope only. It does not flow into other scopes. A system scope gets `TenantScope.AllTenants`, even if the scope has a user.

These callers use a system scope:

- The integration test fixture, when it seeds the data.
- The functional test helpers in `TestBase`, which arrange and check data outside a request.
- The CSharpRepl `Send` and `InScope` helpers. `SendAs` uses a plain scope, so the filter uses the tenant of the user.
- The design-time `AppDbContextFactory` for the EF Core tools.

The migration hosted service does not use a system scope. Migrations do not read through the tenant filter.

## Domain event handlers

A domain event handler runs in the tenant of the `ITenantable` entity or the `Tenant` that queued the event. While the handler runs, the scope of the context is `TenantScope.ForTenant` of that tenant, so the filter shows the rows of this tenant only. This is also true when the caller has `TenantScope.AllTenants` or `TenantScope.NoTenant`. After the handler, the context uses the scope of the caller again. The handler of an event from an entity with no tenant runs in the scope of the save: the scope of the caller, or the scope of one tenant when the Server code runs the save in a narrowed scope of that tenant. See [domain-events.md](backend/domain-events.md#handlers).

## Row scope and capability

The scope tells which rows a caller sees. It does not tell what a caller can do. For an access decision, load the caller with `IPermissionGuard.GetCallerAsync` and use `Caller.ManagesAllTenants` or `Caller.RequireManagesAllTenants()`, not `TenantScope.IncludesAllTenants`.

`ManagesAllTenants` is true for a client in `ManageAllTenantsClientIds` and for system work in a system scope. It is false for all other callers, including a client in `ReadAllTenantsClientIds`.

## The journal of a person

A tenant is not the privacy boundary of a journal. A journal table also has the `JournalOwner` filter, so only its owner reads a row: an Admin of the tenant gets 404 for the Session of a member. To make a journal table, implement `IJournalOwned`, or call `ApplyJournalOwner` when the row has no owner column. The filter has no way to widen it, and `JournalRulesTests` fails on a call to `IgnoreQueryFilters` on a journal type.

A machine agent, an all-tenants client, a delegated agent, and a system scope have no journal owner. They get 403 where a route has no ID, and 404 where it has one. On `/mcp` they see no journal tool, and a call of one gets `permission_denied`, because each MCP tool of a journal domain has `ToolAccessKind.JournalRead` or `ToolAccessKind.JournalWrite`. A journal domain has no gRPC service. See the [journal spec](specs/sessions.md).

A personal access token has the journal of its person only with journal access Read or ReadWrite. With None it has no journal owner, as above. With Read, `JournalWriteRule` in the save refuses each tracked add, change, or delete of a journal row with 403, also a change that a domain event handler makes. A user delete removes the journal of that user in the database, outside the tracker, so a token with `manage_users` can still delete a user. The save sees only the tracker, and an empty save refuses nothing, so a handler with an effect outside its save, such as a file, a job, or a schedule, calls `dbContext.RequireJournalWriter()` before that effect. `JournalWriterEffectTests` fails on a handler that does not. A handler that takes `IPermissionGuard` acts on the data of others by a permission, so it is out of this rule. See the [personal access tokens spec](specs/personal-access-tokens.md).

## Add a user to a tenant

These rules stop a caller from joining a tenant that is not theirs:

- `POST /api/v1/users` needs the `manage_users` permission, and each permission of the roles of the new user (see [backend.md](backend.md#permissions)). The server puts the new user in the tenant of the caller. The request body does not need a tenant. A `tenantId` that is empty or has only spaces is the same as no `tenantId`.
- A caller with `TenantScope.AllTenants` has no tenant of its own, so it must send `tenantId` in the body. If the tenant does not exist, the request gets 422.
- If a user sends `tenantId`, it must be their own tenant. Other requests get 403.
- `POST /api/v1/users/initiate` creates a tenant and its first user. The caller must be able to manage all tenants. Other requests get 403, including a user of a first-party client. The first login of a person creates their user and tenant, as `docs/authentication.md` says.
- `POST /api/v1/users` and `initiate` take no identifier, because the Server makes it the ID of the new user. A session puts that ID in `sub`, so the user can sign in. A body that still sends `identifier` gets no error, because the Server ignores the field. The caller reads the new user from the response: `id` for `POST /api/v1/users`, and `user.id` for `initiate`. The change to `initiate` takes no v2, because its only caller is the trusted all-tenants client of the operator. A user belongs to one tenant only.

## Delete a tenant

`DELETE /api/v1/tenants/{id}` deletes the tenant and each row that it owns, in one save. A row that the tenant owns is a row of an entity type that the tenant filter covers: an agent, a user, the permissions of each, and each tenant-owned entity of your app. `TenantOwnedRows` in `Databases/` finds these types in the EF model, so a new tenant-owned entity needs no change in `DeleteTenant`. The delete covers only `BaseEntity` types. The audit log, a read model, and each other tenant-owned table that is not a `BaseEntity` keep their rows. Each delete is a soft delete. The rows stay, and the audit log has a `Deleted` entry for each row, with the request and the actor of the tenant delete. After the save commits, the delete removes the folder `tenants/{tenantId}` of the file store, with all the files of the tenant. If that fails, the files stay, the log has an error, the delete of the tenant still succeeds, and the job `delete-tenant-files` tries again with the default retries. At each start, `RecordingSweep` removes the folder of each soft-deleted tenant, so a kill between the commit and the delete leaves no file after the next start. A slice that arrives after the delete removes its own file. A second delete cannot retry: a client that manages all tenants gets 404, and a user of the deleted tenant gets 403. See [backend.md](backend.md#file-store).

The delete of the last live tenant gets 409, because with no tenant each login gets a refusal and a claim file has nothing to recover. The rule counts each live tenant, also one with no user. So a delete can leave only a tenant with no Admin. Then a claim file adds a new Admin there, as `docs/authentication.md` says.

`TenantOwnedRowsTests` finds each entity type with a `TenantId` property or the tenant filter. The test fails if a type with a `TenantId` has no tenant filter, or if a type has a table that the delete skips. A type with a `TenantId` always needs the tenant filter. The delete deletes only `BaseEntity` rows, so make a type whose rows go with their tenant a `BaseEntity`. The audit log is on the list of the test that keeps its rows after the delete. To keep the rows of another type, add the type to that list with the reason.

The delete loads all the rows into memory and saves them in one transaction, while it holds the exclusive lock of the tenant. The cost grows with the number of rows. The test users had a random role, so some had permission rows too, and each deleted row writes an audit entry. In a Debug build on a busy machine, the delete of a tenant with 20,000 users took 14 s and 15 s in two runs, and the heap grew by about 1.2 GB. The delete of 50,000 users took 35 s, and the heap grew by about 2.5 GB in one run. That is about 0.7 ms and about 55 KB of heap for each user. The heap growth is the peak managed heap of the test process during the delete, less the heap before the delete. The peak is a sample every 20 ms, so it can miss a short peak. The test process also runs the server, so the heap is that of the test and the server together. A Release build and another machine give other numbers.

`TenantDeleteCostBenchmark` in `tests/Recall.IntegrationTests` makes these numbers. It has `[Explicit]`, so it runs only when a filter names it, and CI does not run it. `TENANT_DELETE_BENCHMARK_USERS` sets the number of users, and the default is 1,000. To run it, use this command from the root of the repository. Remove `-c Release` for a Debug build.

```bash
TENANT_DELETE_BENCHMARK_USERS=20000 dotnet run --project tests/Recall.IntegrationTests -c Release -- \
  --treenode-filter '/*/*/TenantDeleteCostBenchmark/*' --output detailed | grep '^users='
```

The line gives the users of the tenant (with the admin), the time of the delete, the heap before the delete, the peak heap, the heap growth, and the bytes that the process allocated during the delete. The test fails if a user of the tenant is not deleted.

During the delete, each add that takes the shared lock of the tenant waits. If a tenant of your app can own more than about 10,000 users or other aggregate roots, change the delete to save in batches.

For a user of a deleted tenant, the server finds no user record on the next request. A trusted tenant management client can send `POST /api/v1/users/initiate` to start a new tenant and a new user for the same person. The new user has a new ID, and its identifier is that ID, so the person signs in as the new user. The old identifier still finds no user record. The old user and its history stay in the deleted tenant. The unique index on the tenant name also covers the deleted tenants, so the new tenant needs a new name.

An agent add and a user add take the shared lock of the tenant, and a tenant delete takes the exclusive lock. Thus an add that runs during the delete cannot leave a live agent or a live user in the deleted tenant (see [concurrency.md](backend/concurrency.md#lock)). The add of a new tenant-owned aggregate root must take the shared lock too. If it does not, a row that it saves during the delete stays live in the deleted tenant. A child add, such as a permission add, takes no lock. It changes the version of its owner, and the delete loads each owner before its children, so the save of the delete fails its version check and runs again. A child has a required Cascade key to its owner. An entity with another kind of key to its owner is an aggregate root, so it needs `ITenantable`, and its add must take the shared lock.

## Tenant endpoints

The tenant filter also applies to `Tenant`, so the `/api/v1/tenants` endpoints obey the scope:

- A user can get only their own tenant. A user with the `manage_tenant` permission can update and delete only their own tenant. For other tenants, the endpoints return 404. A user without `manage_tenant` gets 403 for an update or a delete.
- The list shows only the tenant of the caller. A caller with `TenantScope.NoTenant` gets an empty list.
- Only a caller that can manage all tenants can add a tenant with `POST /api/v1/tenants`. Other requests get 403. Only the same callers can start a tenant with `POST /api/v1/users/initiate`. The first login of a person creates their tenant.

## Clients for all tenants

A client on one of two allow-lists acts for the operator in all tenants. Both lists are empty by default. To give a client the rows of one tenant only, register it as a machine agent instead (see [Agents](authentication.md#agents)).

| Setting | The client can |
|---------|----------------|
| `Tenancy:ReadAllTenantsClientIds` | Read the rows of all tenants that need no permission, such as the tenants. It holds no permission, so a query that checks a permission gives 403, for example the users, the agents, and the audit log. It cannot add, change, or delete anything. |
| `Tenancy:ManageAllTenantsClientIds` | Read the rows of all tenants, add a tenant, start a tenant for another user, add a machine agent, and pass each permission check in any tenant. |

Put a client on the read list unless it must change data or read data that needs a permission. For example, a reporting service that counts the tenants only reads.

```json
{
  "Tenancy": {
    "ReadAllTenantsClientIds": ["reporting-service"],
    "ManageAllTenantsClientIds": ["provisioning-service"]
  }
}
```

The server compares the client ID of the token (`client_id`, then `azp`, then `applicationId`) with the lists. The comparison is case-sensitive. A list is a fact about the client, so it matches each token of the client, whatever its `sub`. Thus a client credentials token with a service-account `sub` from Keycloak or ZeroFactor matches, and a tenant cannot take the client over with a user record that has the same `sub`.

Put only a confidential client that allows only the client credentials grant on a list. If the client also allows a user sign-in, each user who signs in through it acts for the operator in all tenants.

On Cognito, the lists do not work: the server accepts only tokens of the first-party client (see [Providers](authentication.md#providers)).

### Upgrade from a service account with a user record

Before agents, the server took a Keycloak service account token as a user, so the docs told you to give the service account a user record. Such a token is now an unknown client and sees no rows. Do one of these:

- To give the client one tenant, bind it as a machine agent of that tenant (see [Register an agent](authentication.md#register-an-agent)), and delete its user record.
- To give the client all tenants, put it on a list.
