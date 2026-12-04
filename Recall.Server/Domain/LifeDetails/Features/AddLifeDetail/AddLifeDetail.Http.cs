namespace Recall.Server.Domain.LifeDetails.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class AddLifeDetailEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapPost("/life-details", Handle)
        .WithName("AddLifeDetail")
        .WithTags("LifeDetails")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);

    /// <summary>
    /// Adds a Life detail of the caller, with no model call. A caller with 100 Life details gets 422.
    /// </summary>
    public static async Task<CreatedAtRoute<LifeDetailDto>> Handle(
        LifeDetailForCreationDto dto,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        var detail = await mediator.Send(new AddLifeDetail.Command(dto), cancellationToken);
        return TypedResults.CreatedAtRoute(detail, "GetLifeDetail", new { id = detail.Id });
    }
}
