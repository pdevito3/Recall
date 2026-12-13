namespace Recall.Server.Domain.ConnectedApps.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class UpdateConnectedAppEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapPut("/connected-apps/{clientId}", Handle)
        .WithName("UpdateConnectedApp")
        .WithTags("ConnectedApps")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem(StatusCodes.Status409Conflict)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);

    /// <summary>
    /// Changes the name and the redirect URIs of a connected app. The client ID cannot change. A sign-in that the app already has keeps
    /// working. Only a person signed in to Recall can change one.
    /// </summary>
    public static async Task<Ok<ConnectedAppDto>> Handle(string clientId, ConnectedAppForUpdateDto dto, IMediator mediator, CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new UpdateConnectedApp.Command(clientId, dto), cancellationToken));
}
