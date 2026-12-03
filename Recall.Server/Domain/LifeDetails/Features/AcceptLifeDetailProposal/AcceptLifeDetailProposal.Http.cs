namespace Recall.Server.Domain.LifeDetails.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class AcceptLifeDetailProposalEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapPost("/life-detail-proposals/{id}/accept", Handle)
        .WithName("AcceptLifeDetailProposal")
        .WithTags("LifeDetails")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity)
        .ProducesValidationProblem(StatusCodes.Status409Conflict);

    /// <summary>
    /// Applies a Life detail proposal of the caller by its kind and deletes it, in one save. `text` replaces the proposed words
    /// of an `Add` or a `Change`. An accept of an `Add` by a caller with 100 Life details gets 422.
    /// </summary>
    public static async Task<NoContent> Handle(
        string id,
        LifeDetailProposalAcceptDto dto,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        await mediator.Send(new AcceptLifeDetailProposal.Command(id, dto), cancellationToken);
        return TypedResults.NoContent();
    }
}
