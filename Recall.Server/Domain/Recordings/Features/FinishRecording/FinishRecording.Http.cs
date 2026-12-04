namespace Recall.Server.Domain.Recordings.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class FinishRecordingEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapPost("/recordings/{id}/finish", Handle)
        .WithName("FinishRecording")
        .WithTags("Recordings")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem(StatusCodes.Status409Conflict)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);

    /// <summary>
    /// Ends the upload and queues the work that makes the text. A gap in the slices gives 409, and the slices stay, so a
    /// client can read <c>storedSlices</c>, send what is missing, and finish again. A second finish gives the same answer.
    /// </summary>
    public static async Task<Ok<RecordingDto>> Handle(
        string id, RecordingFinishDto dto, IMediator mediator, CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new FinishRecording.Command(id, dto), cancellationToken));
}
