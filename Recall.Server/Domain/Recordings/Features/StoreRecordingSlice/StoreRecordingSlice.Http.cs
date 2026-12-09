namespace Recall.Server.Domain.Recordings.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class StoreRecordingSliceEndpoint : IEndpoint
{
    public const string BodyType = "application/octet-stream";

    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapPut("/recordings/{id}/slices/{index}", Handle)
        .WithName("StoreRecordingSlice")
        .WithTags("Recordings")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .WithMetadata(new RequestSizeLimitAttribute(Recording.MaxSliceBytes), QuietRequestLog.Instance)
        .Accepts<byte[]>(BodyType)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
        .ProducesValidationProblem()
        .ProducesValidationProblem(StatusCodes.Status409Conflict)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);

    /// <summary>
    /// Stores one slice of the audio. A repeat with the same bytes gives the same answer, and slices can come in any order.
    /// A slice that has other bytes than the stored one gives 409, because a stored slice does not change.
    /// </summary>
    public static async Task<Ok<RecordingSliceDto>> Handle(
        string id, int index, HttpRequest request, IMediator mediator, CancellationToken cancellationToken)
    {
        var body = await ReadBoundedAsync(request, cancellationToken);
        return TypedResults.Ok(await mediator.Send(new StoreRecordingSlice.Command(id, index, body), cancellationToken));
    }

    // Kestrel applies the size limit of the route, and a host that has no such limit still stops here.
    private static async Task<byte[]> ReadBoundedAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > Recording.MaxSliceBytes)
            throw new BadHttpRequestException("The slice is too large.", StatusCodes.Status413PayloadTooLarge);

        using var body = new MemoryStream();
        var buffer = new byte[64 * 1024];
        int read;
        while ((read = await request.Body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (body.Length + read > Recording.MaxSliceBytes)
                throw new BadHttpRequestException("The slice is too large.", StatusCodes.Status413PayloadTooLarge);

            body.Write(buffer, 0, read);
        }

        return body.ToArray();
    }
}
