namespace Recall.Server.Domain.ConnectedApps.Features;

using Databases;
using Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Users;

public static class GetConnectedAppList
{
    public sealed record Query(string McpUrl) : IRequest<ConnectedAppListDto>;

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissionGuard) : IRequestHandler<Query, ConnectedAppListDto>
    {
        public async Task<ConnectedAppListDto> Handle(Query request, CancellationToken cancellationToken)
        {
            var caller = await permissionGuard.RequireSignedInPersonAsync(cancellationToken);
            caller.Require(Permission.ManageUserAccess());

            var rows = await dbContext.ConnectedApps.AsNoTracking()
                .TagWithOperationCallSite("connected_apps.list")
                .OrderBy(a => a.CreatedAt).ThenBy(a => a.ClientId)
                .ToListAsync(cancellationToken);
            return new ConnectedAppListDto
            {
                Items = rows.Select(ConnectedAppDto.Of).ToList(),
                Presets = ConnectedAppPresets.All,
                McpUrl = request.McpUrl,
            };
        }
    }
}
