namespace Recall.Server.Domain.ConnectedApps.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints;
using Resources.Entrypoints.Http;
using Resources.Entrypoints.Mcp;

public sealed class GetConnectedAppListEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapGet("/connected-apps", Handle)
        .WithName("GetConnectedApps")
        .WithTags("ConnectedApps")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>
    /// Lists the apps that may sign in to Recall with OAuth, the presets that an Admin can add, and the MCP URL to give an app. Only a
    /// person signed in to Recall can read it.
    /// </summary>
    public static async Task<Ok<ConnectedAppListDto>> Handle(HttpContext http, McpPublicOrigin origin, IMediator mediator, CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new GetConnectedAppList.Query(origin.Of(http.Request) + EntrypointRegistration.McpPath), cancellationToken));
}
