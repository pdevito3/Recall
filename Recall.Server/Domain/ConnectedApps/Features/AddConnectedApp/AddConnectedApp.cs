namespace Recall.Server.Domain.ConnectedApps.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using Exceptions;
using LoginProviders;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Serilog;
using Users;

public static class AddConnectedApp
{
    public sealed record Command(ConnectedAppForCreationDto Dto) : IRequest<ConnectedAppDto>;

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissionGuard, TimeProvider timeProvider) : IRequestHandler<Command, ConnectedAppDto>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<ConnectedAppDto> Handle(Command request, CancellationToken cancellationToken)
        {
            var caller = await permissionGuard.RequireSignedInPersonAsync(cancellationToken);
            caller.Require(Permission.ManageUserAccess());

            var app = ConnectedApp.Add(request.Dto.ClientId, new ConnectedAppForm(request.Dto.Name, request.Dto.RedirectUris), timeProvider.GetUtcNow());
            Activity.Current?.SetTag("app.connected_app_id", app.ClientId);

            // The unique index on the key stops two adds that race.
            if (await dbContext.ConnectedApps.TagWithOperationCallSite("connected_apps.add.taken").AnyAsync(a => a.ClientId == app.ClientId, cancellationToken))
                throw new ConflictException(ConnectedApp.ClientIdField, ConnectedApp.ClientIdInUseMessage);

            dbContext.ConnectedApps.Add(app);
            dbContext.RecordAction(new ConnectedAppAdded(
                await LoginProviderAudit.SubjectAsync(dbContext, cancellationToken), app.ClientId, app.Name, app.RedirectUris));
            await dbContext.SaveChangesAsync(cancellationToken);

            _logger.Here().Information("Added connected app {ConnectedAppId}", app.ClientId);
            return ConnectedAppDto.Of(app);
        }
    }
}
