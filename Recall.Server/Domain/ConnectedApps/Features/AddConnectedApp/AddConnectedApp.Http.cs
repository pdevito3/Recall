namespace Recall.Server.Domain.ConnectedApps.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class AddConnectedAppEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapPost("/connected-apps", Handle)
        .WithName("AddConnectedApp")
        .WithTags("ConnectedApps")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesValidationProblem(StatusCodes.Status409Conflict)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);

    /// <summary>Lets an app sign in to Recall with OAuth, with its client ID and redirect URIs. Only a person signed in to Recall can add one.</summary>
    public static async Task<Ok<ConnectedAppDto>> Handle(ConnectedAppForCreationDto dto, IMediator mediator, CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new AddConnectedApp.Command(dto), cancellationToken));
}
