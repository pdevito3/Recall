namespace Recall.Server.Domain.LifeDetails.Features;

using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class DeleteLifeDetailEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapDelete("/life-details/{id}", Handle)
        .WithName("DeleteLifeDetail")
        .WithTags("LifeDetails")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem()
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity)
        .ProducesValidationProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>
    /// Deletes a Life detail of the caller and each proposal about it. Send `ifVersion`, the version that the caller saw, so that a Life detail that changed after it stays and the reply is 409. With no `ifVersion`, the delete goes at any version.
    /// </summary>
    public static async Task<NoContent> Handle(string id, uint? ifVersion, IMediator mediator, CancellationToken cancellationToken)
    {
        await mediator.Send(new DeleteLifeDetail.Command(id, ifVersion), cancellationToken);
        return TypedResults.NoContent();
    }
}
