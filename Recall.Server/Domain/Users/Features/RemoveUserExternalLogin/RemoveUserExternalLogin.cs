namespace Recall.Server.Domain.Users.Features;

using Auth;
using Databases;
using MediatR;
using Resources;
using Serilog;

public static class RemoveUserExternalLogin
{
    /// <param name="Id">The user whose link to remove.</param>
    /// <param name="Issuer">The issuer of the link.</param>
    /// <param name="Subject">The subject of the identity at that issuer.</param>
    public sealed record Command(string Id, string Issuer, string Subject) : IRequest
    {
        public override string ToString() => $"[remove external login of {Id}]";
    }

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissionGuard, LoginModes modes) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            var caller = await permissionGuard.RequireSignedInPersonAsync(cancellationToken);
            var removed = await ExternalLoginLinks.RemoveAsync(dbContext, modes, caller, request.Id, request.Issuer, request.Subject, cancellationToken);

            if (removed is not null)
                _logger.Here().Information("Removed a login of issuer {Issuer} from user {UserId}", removed, request.Id);
        }
    }
}
