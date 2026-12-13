namespace Recall.Server.Domain.ModelProviders.Features;

using Databases;
using Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Recordings;

/// <summary>
/// A person who owns a journal sees where the audio becomes text and why, with no permission to manage the providers. It uses
/// the rule that a finished Recording uses: <see cref="ModelProviderQueries.TranscriptionFirst"/>.
/// </summary>
public static class GetTranscriptionEngine
{
    public sealed record Query : IRequest<TranscriptionEngineDto>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, TranscriptionEngineDto>
    {
        public async Task<TranscriptionEngineDto> Handle(Query request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalOwner();
            return await TranscriptionEngineOf(dbContext, cancellationToken);
        }
    }

    public static async Task<TranscriptionEngineDto> TranscriptionEngineOf(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        var chosen = await dbContext.ModelProviders.AsNoTracking()
            .TagWithOperationCallSite("model_providers.transcription.chosen")
            .TranscriptionFirst()
            .Select(p => new { p.Id, p.Name, p.TranscriptionModel })
            .FirstOrDefaultAsync(cancellationToken);
        if (chosen is not null)
        {
            return new TranscriptionEngineDto
            {
                Engine = nameof(TranscriptionEngineKind.Cloud),
                Reason = nameof(TranscriptionEngineReason.ProviderChosen),
                Text = $"The audio of each new Recording goes to {chosen.Name}, and {chosen.Name} makes the text. Audio that waits from before keeps its engine.",
                ModelProviderId = chosen.Id,
                ModelProviderName = chosen.Name,
                Model = chosen.TranscriptionModel,
            };
        }

        var anyTakesAudio = await dbContext.ModelProviders.AsNoTracking()
            .TagWithOperationCallSite("model_providers.transcription.takes_audio")
            .AnyAsync(p => p.Kind == ModelProviderKind.OpenAiCompatible, cancellationToken);
        return anyTakesAudio
            ? new TranscriptionEngineDto
            {
                Engine = nameof(TranscriptionEngineKind.Local),
                Reason = nameof(TranscriptionEngineReason.NoProviderChosen),
                Text = "The server makes the text, and the audio stays on the server. An Admin can send the audio to a connected OpenAI-compatible provider instead.",
            }
            : new TranscriptionEngineDto
            {
                Engine = nameof(TranscriptionEngineKind.Local),
                Reason = nameof(TranscriptionEngineReason.NoProviderTakesAudio),
                Text = "The server makes the text, and the audio stays on the server, because no connected model provider takes audio. Anthropic and Bedrock take no audio. To send audio out, an Admin connects an OpenAI-compatible provider.",
            };
    }
}
