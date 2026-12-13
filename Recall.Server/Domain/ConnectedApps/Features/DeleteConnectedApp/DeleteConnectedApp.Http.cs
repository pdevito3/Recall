namespace Recall.Server.Domain.ConnectedApps.Features;

using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class DeleteConnectedAppEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapDelete("/connected-apps/{clientId}", Handle)
        .WithName("DeleteConnectedApp")
        .WithTags("ConnectedApps")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);

    /// <summary>
    /// Removes a connected app. Each sign-in of the app ends, in each tenant, and the app can sign in again only after an Admin adds it
    /// again. Only a person signed in to Recall can remove one.
    /// </summary>
    public static async Task<NoContent> Handle(string clientId, IMediator mediator, CancellationToken cancellationToken)
    {
        await mediator.Send(new DeleteConnectedApp.Command(clientId), cancellationToken);
        return TypedResults.NoContent();
    }
}
