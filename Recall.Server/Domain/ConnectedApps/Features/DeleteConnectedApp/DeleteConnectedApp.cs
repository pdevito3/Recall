namespace Recall.Server.Domain.ConnectedApps.Features;

using System.Diagnostics;
using Auth;
using Databases;
using Exceptions;
using LoginProviders;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Serilog;
using Users;

public static class DeleteConnectedApp
{
    public sealed record Command(string ClientId) : IRequest;

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissionGuard, TimeProvider timeProvider) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.connected_app_id", request.ClientId);
            var caller = await permissionGuard.RequireSignedInPersonAsync(cancellationToken);
            caller.Require(Permission.ManageUserAccess());

            if (!StorableText.CanStore(request.ClientId))
                throw new NotFoundException();
            var app = await dbContext.ConnectedApps
                .TagWithOperationCallSite("connected_apps.delete.load")
                .FirstOrDefaultAsync(a => a.ClientId == request.ClientId, cancellationToken) ?? throw new NotFoundException();

            // Each sign-in and each unused code of the app ends in the save of the delete, in each tenant (OA-9).
            var ended = await SessionStore.EndConnectedAppInSaveAsync(dbContext, app.ClientId, timeProvider.GetUtcNow(), cancellationToken);
            dbContext.ConnectedApps.Remove(app);
            dbContext.RecordAction(new ConnectedAppDeleted(
                await LoginProviderAudit.SubjectAsync(dbContext, cancellationToken), app.ClientId, app.Name, ended));
            await dbContext.SaveChangesAsync(cancellationToken);

            _logger.Here().Information("Deleted connected app {ConnectedAppId}, ended {EndedSignIns} sign-ins", app.ClientId, ended);
        }
    }
}
