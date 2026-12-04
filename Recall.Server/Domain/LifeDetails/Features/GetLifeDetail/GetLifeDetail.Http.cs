namespace Recall.Server.Domain.LifeDetails.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class GetLifeDetailEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapGet("/life-details/{id}", Handle)
        .WithName("GetLifeDetail")
        .WithTags("LifeDetails")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>
    /// Gets a Life detail of the caller.
    /// </summary>
    public static async Task<Ok<LifeDetailDto>> Handle(string id, IMediator mediator, CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new GetLifeDetail.Query(id), cancellationToken));
}
