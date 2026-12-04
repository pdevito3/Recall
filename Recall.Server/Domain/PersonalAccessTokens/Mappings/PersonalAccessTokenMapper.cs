namespace Recall.Server.Domain.PersonalAccessTokens.Mappings;

using System.Diagnostics.CodeAnalysis;
using Auth;
using Dtos;
using Riok.Mapperly.Abstractions;
using Users;

[Mapper]
public static partial class PersonalAccessTokenMapper
{
    /// <summary>The DTO with the actions that <paramref name="caller"/> can send for the token at <paramref name="now"/>.</summary>
    public static PersonalAccessTokenDto ToPersonalAccessTokenDto(this PersonalAccessTokenRow row, Caller caller, DateTimeOffset now)
        => row.ToPersonalAccessTokenDtoWithoutActions() with
        {
            AllowedActions = PersonalAccessTokenAction.AllowedFor(caller, row, now).Select(a => a.Value).ToList(),
        };

    [MapProperty(nameof(@PersonalAccessTokenRow.Grant.Permissions), nameof(PersonalAccessTokenDto.Permissions), Use = nameof(InOneOrder))]
    [MapProperty(nameof(@PersonalAccessTokenRow.Grant.Journal.CanRead), nameof(PersonalAccessTokenDto.ReadJournal))]
    [MapProperty(nameof(@PersonalAccessTokenRow.Grant.Journal.CanWrite), nameof(PersonalAccessTokenDto.WriteJournal))]
    [MapProperty(nameof(@PersonalAccessTokenRow.Grant.JobTools), nameof(PersonalAccessTokenDto.JobTools))]
    [MapperIgnoreTarget(nameof(PersonalAccessTokenDto.AllowedActions))]
    private static partial PersonalAccessTokenDto ToPersonalAccessTokenDtoWithoutActions(this PersonalAccessTokenRow row);

    [SuppressMessage("Performance", "CA1859", Justification = "Mapperly matches on the exact target type.")]
    private static IReadOnlyList<string> InOneOrder(IReadOnlySet<Permission> permissions)
        => permissions.Select(p => p.Value).Order(StringComparer.Ordinal).ToList();
}
