namespace Recall.Server.Domain.LifeDetails.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class GetLifeDetailsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapGet("/life-details", Handle)
        .WithName("GetLifeDetails")
        .WithTags("LifeDetails")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>
    /// Gets each Life detail of the caller and each open Life detail proposal, oldest first. A User keeps at most 100 Life details.
    /// </summary>
    public static async Task<Ok<LifeDetailsDto>> Handle(IMediator mediator, CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new GetLifeDetails.Query(), cancellationToken));
}
