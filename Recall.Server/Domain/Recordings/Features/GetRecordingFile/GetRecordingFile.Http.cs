namespace Recall.Server.Domain.Recordings.Features;

using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class GetRecordingFileEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapGet("/recordings/{id}/files/{name}", Handle)
        .WithName("GetRecordingFile")
        .WithTags("Recordings")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .Produces<Stream>(StatusCodes.Status200OK, "audio/webm", "audio/mp4")
        .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>Downloads the audio of a Recording of the caller, as an attachment. A range request is allowed.</summary>
    public static async Task<FileStreamHttpResult> Handle(string id, string name, HttpResponse response, IMediator mediator, CancellationToken cancellationToken)
    {
        var file = await mediator.Send(new GetRecordingFile.Query(id, name), cancellationToken);
        response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(file.Content, file.ContentType, file.FileName, enableRangeProcessing: true);
    }
}
