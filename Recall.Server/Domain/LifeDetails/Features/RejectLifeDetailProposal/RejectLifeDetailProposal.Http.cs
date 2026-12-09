namespace Recall.Server.Domain.LifeDetails.Features;

using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class RejectLifeDetailProposalEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapDelete("/life-detail-proposals/{id}", Handle)
        .WithName("RejectLifeDetailProposal")
        .WithTags("LifeDetails")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity)
        .ProducesValidationProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>
    /// Rejects a Life detail proposal of the caller: it goes, and no Life detail changes.
    /// </summary>
    public static async Task<NoContent> Handle(string id, IMediator mediator, CancellationToken cancellationToken)
    {
        await mediator.Send(new RejectLifeDetailProposal.Command(id), cancellationToken);
        return TypedResults.NoContent();
    }
}
