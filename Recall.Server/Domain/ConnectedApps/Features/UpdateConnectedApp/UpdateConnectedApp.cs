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

public static class UpdateConnectedApp
{
    public sealed record Command(string ClientId, ConnectedAppForUpdateDto Dto) : IRequest<ConnectedAppDto>;

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissionGuard) : IRequestHandler<Command, ConnectedAppDto>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<ConnectedAppDto> Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.connected_app_id", request.ClientId);
            var caller = await permissionGuard.RequireSignedInPersonAsync(cancellationToken);
            caller.Require(Permission.ManageUserAccess());

            if (!StorableText.CanStore(request.ClientId))
                throw new NotFoundException();
            var app = await dbContext.ConnectedApps
                .TagWithOperationCallSite("connected_apps.update.load")
                .FirstOrDefaultAsync(a => a.ClientId == request.ClientId, cancellationToken) ?? throw new NotFoundException();

            app.Update(new ConnectedAppForm(request.Dto.Name, request.Dto.RedirectUris), request.Dto.Version);
            dbContext.RecordAction(new ConnectedAppUpdated(
                await LoginProviderAudit.SubjectAsync(dbContext, cancellationToken), app.ClientId, app.Name, app.RedirectUris));
            await dbContext.SaveChangesAsync(cancellationToken);

            _logger.Here().Information("Updated connected app {ConnectedAppId}", app.ClientId);
            return ConnectedAppDto.Of(app);
        }
    }
}
