namespace Recall.Server.Domain.Recordings.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class GetSessionRecordingsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapGet("/sessions/{id}/recordings", Handle)
        .WithName("GetSessionRecordings")
        .WithTags("Recordings")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Lists the Recordings of a Session of the caller. Read one Recording to get its stored slices.</summary>
    public static async Task<Ok<IReadOnlyList<RecordingDto>>> Handle(string id, IMediator mediator, CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new GetSessionRecordings.Query(id), cancellationToken));
}
