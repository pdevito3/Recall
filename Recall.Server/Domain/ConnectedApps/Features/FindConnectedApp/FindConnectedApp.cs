namespace Recall.Server.Domain.ConnectedApps.Features;

using Databases;
using MediatR;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// The connected app of a client ID in an OAuth request, or null when no Admin added one (OA-2). An authorization request and a token
/// request come before a caller exists, and an app has no tenant, so the query has no permission check.
/// </summary>
public static class FindConnectedApp
{
    public sealed record Query(string? ClientId) : IRequest<ConnectedApp?>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, ConnectedApp?>
    {
        public async Task<ConnectedApp?> Handle(Query request, CancellationToken cancellationToken)
            => request.ClientId is not { Length: > 0 and <= ConnectedApp.ClientIdMaxLength } clientId || !StorableText.CanStore(clientId)
                ? null
                : await dbContext.ConnectedApps.AsNoTracking()
                    .TagWithOperationCallSite("connected_apps.find")
                    .FirstOrDefaultAsync(a => a.ClientId == clientId, cancellationToken);
    }
}
