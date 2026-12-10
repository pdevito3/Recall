# DTOs and mappings

A DTO is the API contract. A model is the input to an entity method. Mapperly generates the code that maps between them at compile time. The examples come from `Domain/Users/`.

## Files

```
Domain/[EntityName]s/
├── Dtos/
│   ├── [EntityName]Dto.cs              # Response
│   ├── [EntityName]ForCreationDto.cs   # POST body
│   ├── [EntityName]ForUpdateDto.cs     # PUT body
│   └── [EntityName]ParametersDto.cs    # List query string
├── Models/
│   ├── [EntityName]ForCreation.cs      # Input to Create
│   └── [EntityName]ForUpdate.cs        # Input to Update
└── Mappings/
    └── [EntityName]Mapper.cs
```

## Flow

```
Endpoint gets UserForCreationDto
  -> mapper makes UserForCreation
  -> User.Create(UserForCreation)
  -> mapper makes UserDto
  -> endpoint returns UserDto
```

## DTOs

1. Make each DTO a `sealed record` with `init` properties.
2. Give a required property `= default!`. Make an optional property nullable.
3. Use different DTOs for the response and for each request body.
4. Keep a DTO flat. Use a nested DTO only when the data is a real child, such as a list of line items.
5. Do not put an `Id`, `LastModifiedOn`, or internal data in a request DTO. The one exception is a create whose caller makes the ID: a device that makes the ID so that a repeat create returns the same record, or a name that is the ID in a URL. Mark that `Id` with `[CallerMadeId]`.
6. In a request DTO, mark each non-nullable value-type property (`Guid`, `int`, `bool`, and more) with `required`. Without it, a missing field binds to the default value, and the request gets a 422 from a domain rule, not a 400.
7. In a request DTO, give each non-nullable string property `[RequiredField]` from `Resources/RequiredFieldAttribute.cs`. This rule also applies to a child DTO, such as a DTO in a list of line items. A unit test fails if a non-nullable string property of a request DTO or of a child DTO has no `[RequiredField]`. `RequestValidationBehavior` does not read nullable annotations, so without it a missing field binds to null. With it, a missing field gets a 400 with a message that uses the JSON name of the field, and an empty string goes to the domain rules, which give a 422. The message names the field as the client sends it, for example "The firstName field is required.", not with a display name such as "First name", so that a client can match the message to its field.
8. Give the response DTO of an aggregate root `public uint Version { get; init; }`. Give each `[EntityName]ForUpdateDto` `public required uint Version { get; init; }`, and give its update model `public uint Version { get; init; }`. Mapperly maps it by name. The client sends back the version that it loaded, and the entity checks it (see [domain-entities.md](domain-entities.md#versions)). A unit test fails if a `ForUpdateDto` has no required `Version`.
9. Mark each string property that holds a name of a value object with a fixed list of names, such as `UserRole`, with `[NamesOf<UserRole>]`. Also mark a list of such names. The value object implements `IFixedNames`. The OpenAPI document then lists the names as an enum, so the generated SPA type is a union. If the Server renames a value, the SPA build fails.
10. Give each request field with a domain limit the attribute that names the constant: `[SchemaMaxLength(typeof(User), nameof(User.FirstNameMaxLength))]` for a string, or `[SchemaMinimum]` and `[SchemaMaximum]` for a number. Use the constant that the entity validation checks. The OpenAPI document then has the limit, and an SPA form reads it from the generated Zod schema. A functional test fails if a string field of a request has no `maxLength` and no enum. An entity ID, such as `tenantId`, and a date-time string are the exceptions.
11. Put the actions that the caller can do on a record on the response DTO. Each DTO that a `GET` of one record gives, on a route that ends in a route value such as `/people/{id}`, must have `AllowedActions` and a version. `OpenApiOperationContractTests` fails on a detail DTO without them, unless `DetailsWithNoActions` or `DetailsWithNoVersion` lists the DTO with the reason, for example a journal record that only its owner reads, or a record that no command changes. `AllowedActions` is a list of names with `[NamesOf<TAction>]`. A flag, for example `IsFinal`, can add to it. Compute the answer in the entity, or in the action table when no rule reads the record, with the code that the command checks (see [domain-entities.md](domain-entities.md#allowed-actions)). The mapper takes the caller, for example `user.ToUserDto(caller)`. A list query projects to the DTO, so its handler adds the actions after the page loads, as `UserMapper.AddAllowedActions` does. The SPA reads the answer. It does not copy the rule.
12. A field of a response DTO that holds data of another permission needs that permission. For example, if a `UserDto` that `read_users` shows gets the agents of the user, the field needs `read_agents`. Do one of these: require the permission in the handler, hide the value from a caller without the permission, or put the field on a separate DTO that a separate query returns. `GetAuditEntryPage` hides a value from a caller without `read_audit_log_sensitive`. Give each such field a test: a caller with the permission of the DTO, but without the permission of the field, does not get the data of the field. The example is `reader_without_the_sensitive_permission_gets_the_history_with_personal_values_hidden` in `GetAuditEntryPageTests`. `EndpointAccessSweepTests` checks the permission of each endpoint, not the permission of each field.

<!-- code: Recall.Server/Domain/Users/Dtos/UserDto.cs -->
```csharp
public sealed record UserDto
{
    public string Id { get; init; } = default!;
    // ...
    public string FirstName { get; init; } = default!;
    // ...
    public string? Email { get; init; }
    // ...
    [NamesOf<UserRole>]
    public IReadOnlyList<string> Roles { get; init; } = [];
    // ...
    [NamesOf<Permission>]
    public IReadOnlyList<string> Permissions { get; init; } = [];
    // ...
    [NamesOf<UserAction>]
    public IReadOnlyList<string> AllowedActions { get; init; } = [];
    // ...
    [NamesOf<UserRole>]
    public IReadOnlyList<string> AddableRoles { get; init; } = [];
    public uint Version { get; init; }
}
```

The parameters DTO is a class that derives from `BasePaginationParameters`. It has no transport attributes. The HTTP endpoint binds each query value to a handler parameter with the camelCase name, and copies it to the DTO (see [endpoints.md](endpoints.md#http)). The MCP adapter fills the DTO from its own inputs.

<!-- code: Recall.Server/Domain/Users/Dtos/UserParametersDto.cs -->
```csharp
public sealed class UserParametersDto : BasePaginationParameters
{
    public string? Filters { get; set; }

    public string? SortOrder { get; set; }
    // ...
}
```

## Models

A model is a `sealed record` with the same style as a DTO.

The creation model has a nullable `Id`. The test entity graph uses it to give an entity a fixed ID. A `ForCreationDto` has an `Id` only with `[CallerMadeId]`. Otherwise the mapper ignores the `Id` target.

<!-- code: Recall.Server/Domain/Users/Models/UserForCreation.cs -->
```csharp
public sealed record UserForCreation
{
    /// <summary>A fixed ID with the prefix of the entity. When it is null, the entity makes a new ID.</summary>
    public string? Id { get; init; }
    // ...
    public string FirstName { get; init; } = default!;
    // ...
    public string? Email { get; init; }
    // ...
}
```

## Mapper

Mapperly makes the map at build time. Do not write a reflection mapper. See [source-generators.md](source-generators.md).

1. Make the mapper a `static partial class` with `[Mapper]`.
2. Write each mapping as an extension method, for example `tenant.ToTenantDto()`.
3. Add an `IQueryable` projection for list queries. Mapperly turns it into one SQL query.
4. Map a value object to its primitive with a private method.
5. Ignore `LastModifiedOn`, `IsDeleted`, and `DomainEvents` on the source of the DTO mapping.
6. When the DTO has the allowed actions of the caller, write the public map by hand. It calls a private generated map that ignores `AllowedActions`, and adds the actions. The `IQueryable` projection takes the configuration of the private map. A value that only code computes, such as the permissions that the roles of a user give, is also added in the public map, and the list handler adds it after the page loads. A filter or a sort cannot read such a value, because SQL does not have it.

<!-- code: Recall.Server/Domain/Users/Mappings/UserMapper.cs -->
```csharp
[Mapper]
public static partial class UserMapper
{
    /// <summary>The DTO with the actions that <paramref name="caller"/> can send for the user, and the login name of its password credential.</summary>
    public static UserDto ToUserDto(this User user, Caller caller, LoginName? loginName)
    {
        var dto = user.ToUserDtoWithoutActions().WithPermissions(user.Permissions());
        return dto with
        {
            Roles = InOneOrder(dto.Roles),
            // ...
            AllowedActions = NamesOf(user.AllowedActions(caller)),
            AddableRoles = user.AddableRoles(caller).Select(r => r.Value).ToList(),
            LoginName = loginName?.Value,
        };
    }

    // ...
    // It takes the configuration of ToUserDtoWithoutActions. The list handler adds the actions after the page loads.
    public static partial IQueryable<UserDto> ToUserDtoQueryable(this IQueryable<User> queryable);
    // ...
    [MapperIgnoreTarget(nameof(UserForCreation.Id))]
    [MapperIgnoreTarget(nameof(UserForCreation.Identifier))]
    public static partial UserForCreation ToUserForCreation(this UserForCreationDto dto, string tenantId);

    public static partial UserForUpdate ToUserForUpdate(this UserForUpdateDto dto);

    [MapperIgnoreSource(nameof(User.LastModifiedOn))]
    [MapperIgnoreSource(nameof(User.IsDeleted))]
    [MapperIgnoreSource(nameof(User.DomainEvents))]
    [MapperIgnoreTarget(nameof(UserDto.AllowedActions))]
    [MapperIgnoreTarget(nameof(UserDto.AddableRoles))]
    [MapperIgnoreTarget(nameof(UserDto.LoginName))]
    [MapperIgnoreSource(nameof(User.UserPermissions))]
    [MapperIgnoreTarget(nameof(UserDto.Permissions))]
    [MapperIgnoreTarget(nameof(UserDto.CanReadUsers))]
    [MapperIgnoreTarget(nameof(UserDto.CanManageUserAccess))]
    [MapperIgnoreTarget(nameof(UserDto.CanManageModelProviders))]
    [MapProperty(nameof(User.Roles), nameof(UserDto.Roles))]
    [MapPropertyFromSource(nameof(UserDto.AddedPermissions), Use = nameof(MapAddedPermissions))]
    [MapPropertyFromSource(nameof(UserDto.RemovedPermissions), Use = nameof(MapRemovedPermissions))]
    [MapPropertyFromSource(nameof(UserDto.FullName), Use = nameof(MapFullName))]
    private static partial UserDto ToUserDtoWithoutActions(this User user);

    // The SPA shows a page or a control from these flags, so it does not copy the permission that the handlers require.
    private static UserDto WithPermissions(this UserDto dto, IReadOnlyCollection<Permission> permissions) => dto with
    {
        Permissions = InOneOrder(permissions.Select(p => p.Value)),
        CanReadUsers = permissions.Contains(Permission.ReadUsers()),
        CanManageUserAccess = permissions.Contains(Permission.ManageUserAccess()),
        CanManageModelProviders = permissions.Contains(Permission.ManageModelProviders()),
    };

    // ...
    private static string MapEmail(EmailAddress email) => email.Value;
    // ...
}
```

## Do not

- Do not return an entity from the API.
- Do not put business logic in a mapper. When a DTO needs a computed value, map it with an expression-bodied method, such as `UserMapper.MapFullName`. Then the value also translates to SQL in the list projection.
