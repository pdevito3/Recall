namespace Recall.Server.Domain.LifeDetails.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class ProposeLifeDetailUpdateEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapPost("/life-details/updates", Handle)
        .WithName("ProposeLifeDetailUpdate")
        .WithTags("LifeDetails")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity)
        .ProducesValidationProblem(StatusCodes.Status409Conflict);

    /// <summary>
    /// Sends the words of an update and each Life detail of the caller to the active model provider, and stores its answer as
    /// Life detail proposals. No Life detail changes. With no active model provider, or a failure of the provider, the reply is 422.
    /// </summary>
    public static async Task<Ok<LifeDetailUpdateDto>> Handle(
        LifeDetailUpdateForCreationDto dto,
        IMediator mediator,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new ProposeLifeDetailUpdate.Command(dto), cancellationToken));
}
