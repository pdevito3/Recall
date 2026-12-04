namespace Recall.Server.Resources.Storage.Features;

using Entrypoints.Http;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;

public sealed class GetFileStoreStatusEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapGet("/file-store/status", Handle)
        .WithName("GetFileStoreStatus")
        .WithTags("FileStore")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization();

    /// <summary>
    /// Tells a client whether the file store takes writes, so a person sees the fault before a recording is at risk.
    /// </summary>
    public static async Task<Ok<FileStoreStatusDto>> Handle(IMediator mediator, CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new GetFileStoreStatus.Query(), cancellationToken));
}
