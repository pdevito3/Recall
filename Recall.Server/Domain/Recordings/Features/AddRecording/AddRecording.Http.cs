namespace Recall.Server.Domain.Recordings.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class AddRecordingEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapPost("/sessions/{id}/recordings", Handle)
        .WithName("AddRecording")
        .WithTags("Recordings")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity)
        .ProducesValidationProblem(StatusCodes.Status409Conflict);

    /// <summary>
    /// Starts a Recording in a Session of the caller, or returns the one that has this client recording ID. The first create
    /// gives 201 and a replay gives 200, so a device can send it again after a lost response.
    /// </summary>
    public static async Task<Results<CreatedAtRoute<RecordingDto>, Ok<RecordingDto>>> Handle(
        string id, RecordingForCreationDto dto, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new AddRecording.Command(id, dto), cancellationToken);
        return result.IsNew
            ? TypedResults.CreatedAtRoute(result.Recording, "GetRecording", new { id = result.Recording.Id })
            : TypedResults.Ok(result.Recording);
    }
}
