namespace Recall.Server.Domain.LifeDetails.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class UpdateLifeDetailEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapPut("/life-details/{id}", Handle)
        .WithName("UpdateLifeDetail")
        .WithTags("LifeDetails")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity)
        .ProducesValidationProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>
    /// Changes the words of a Life detail of the caller, with no model call.
    /// </summary>
    public static async Task<Ok<LifeDetailDto>> Handle(
        string id,
        LifeDetailForUpdateDto dto,
        IMediator mediator,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new UpdateLifeDetail.Command(id, dto), cancellationToken));
}
