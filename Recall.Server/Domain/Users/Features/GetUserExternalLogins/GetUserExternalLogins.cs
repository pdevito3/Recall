namespace Recall.Server.Domain.Users.Features;

using Auth;
using Databases;
using Dtos;
using MediatR;

public static class GetUserExternalLogins
{
    /// <param name="Id">The user whose links to list.</param>
    public sealed record Query(string Id) : IRequest<IReadOnlyList<ExternalLoginDto>>;

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissionGuard, LoginModes modes)
        : IRequestHandler<Query, IReadOnlyList<ExternalLoginDto>>
    {
        public async Task<IReadOnlyList<ExternalLoginDto>> Handle(Query request, CancellationToken cancellationToken)
        {
            // Only a person in a web or native session, so a token or an agent cannot learn the ways in of a person (IDP-19).
            var caller = await permissionGuard.RequireSignedInPersonAsync(cancellationToken);
            return await ExternalLoginLinks.ListAsync(dbContext, modes, caller, request.Id, cancellationToken);
        }
    }
}
