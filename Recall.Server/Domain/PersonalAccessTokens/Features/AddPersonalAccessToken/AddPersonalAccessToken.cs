namespace Recall.Server.Domain.PersonalAccessTokens.Features;

using System.Diagnostics;
using Auth;
using Databases;
using Dtos;
using Exceptions;
using Mappings;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Users;

public static class AddPersonalAccessToken
{
    public sealed record Command(PersonalAccessTokenForCreationDto Dto) : IRequest<PersonalAccessTokenCreatedDto>;

    public const string OnlyTheOwnerGivesJobTools = "Only the Owner of this install can give a token the job tools. Make the token without them.";

    /// <summary>
    /// The grant of a new token of <paramref name="member"/>, for a PAT and for the consent of an OAuth client (PAT-3, PAT-5, PAT-21).
    /// </summary>
    /// <exception cref="ForbiddenAccessException">The member does not hold a permission, or asks for the job tools and is not the Owner.</exception>
    /// <exception cref="ValidationException">A permission name is not valid, or <paramref name="writeJournal"/> comes without <paramref name="readJournal"/>.</exception>
    public static async Task<TokenGrant> GrantOfAsync(
        Caller.Member member, IOwnerGuard ownerGuard, IReadOnlyList<string> permissionNames, bool readJournal, bool writeJournal, bool jobTools,
        CancellationToken cancellationToken)
    {
        var permissions = permissionNames.Select((name, i) => Permission.Of(name, $"permissions[{i}]")).ToList();
        var journal = JournalAccess.Of(readJournal, writeJournal);
        member.Require(permissions);
        if (jobTools && await ownerGuard.CallerIfOwnerAsync(cancellationToken) is null)
            throw new ForbiddenAccessException(OnlyTheOwnerGivesJobTools);
        return new TokenGrant(permissions, journal, jobTools);
    }

    public sealed class Handler(
        AppDbContext dbContext, IPermissionGuard permissionGuard, IOwnerGuard ownerGuard, SessionStore store, TimeProvider timeProvider)
        : IRequestHandler<Command, PersonalAccessTokenCreatedDto>
    {
        public async Task<PersonalAccessTokenCreatedDto> Handle(Command request, CancellationToken cancellationToken)
        {
            var member = await permissionGuard.RequireSignedInPersonAsync(cancellationToken);
            Activity.Current?.SetTag("app.user_id", member.UserId);
            var grant = await GrantOfAsync(
                member, ownerGuard, request.Dto.Permissions ?? [], request.Dto.ReadJournal, request.Dto.WriteJournal, request.Dto.JobTools == true, cancellationToken);

            var name = PersonalAccessTokenName.Of(request.Dto.Name);
            var now = timeProvider.GetUtcNow();
            var expiresAt = PersonalAccessTokenExpiry.Of(request.Dto.ExpiresAt, request.Dto.NeverExpires == true, now);
            var user = await dbContext.Users
                .TagWithOperationCallSite("personal_access_tokens.add.user")
                .AsNoTracking()
                .GetById(member.UserId, cancellationToken);

            var created = await store.StartPersonalAccessTokenAsync(user, name, grant, expiresAt, cancellationToken);
            Activity.Current?.SetTag("app.personal_access_token_id", created.Token.Id);
            return new PersonalAccessTokenCreatedDto { Token = created.Token.ToPersonalAccessTokenDto(member, now), Value = created.Value };
        }
    }
}
