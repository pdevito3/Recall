namespace Recall.Server.Domain.ModelProviders.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class ChooseTranscriptionEngineEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapPut("/transcription-engine", Handle)
        .WithName("ChooseTranscriptionEngine")
        .WithTags("ModelProviders")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);

    /// <summary>
    /// Sends the audio of each new Recording to a model provider that takes audio, or keeps it on the server with no provider.
    /// A provider of a kind that takes no audio gets 422.
    /// </summary>
    public static async Task<Ok<TranscriptionEngineDto>> Handle(
        TranscriptionEngineChoiceDto dto, IMediator mediator, CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new ChooseTranscriptionEngine.Command(dto), cancellationToken));
}
