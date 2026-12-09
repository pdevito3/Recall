namespace Recall.Server.Domain.ModelProviders.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Serilog;
using Users;

public static class ChooseTranscriptionEngine
{
    public sealed record Command(TranscriptionEngineChoiceDto Dto) : IRequest<TranscriptionEngineDto>;

    public sealed class Handler(AppDbContext dbContext, IPermissionGuard permissions, TimeProvider timeProvider)
        : IRequestHandler<Command, TranscriptionEngineDto>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<TranscriptionEngineDto> Handle(Command request, CancellationToken cancellationToken)
        {
            await permissions.RequireAsync(Permission.ManageModelProviders(), cancellationToken);
            Activity.Current?.SetTag("app.model_provider_id", request.Dto.ModelProviderId);

            string? chosenId = null;
            if (request.Dto.ModelProviderId is { } id)
            {
                var provider = await dbContext.ModelProviders
                    .TagWithOperationCallSite("model_providers.transcription.load")
                    .GetById(id, cancellationToken);
                provider.ChooseForTranscription(request.Dto.Model, timeProvider.GetUtcNow());
                chosenId = provider.Id;
            }

            var others = await dbContext.ModelProviders
                .TagWithOperationCallSite("model_providers.transcription.others")
                .Where(p => p.TranscriptionChosenOn != null && p.Id != chosenId)
                .ToListAsync(cancellationToken);
            foreach (var other in others)
                other.StopTranscription();

            await dbContext.SaveChangesAsync(cancellationToken);
            _logger.Here().Information("Chose model provider {ModelProviderId} for audio", chosenId);
            return await GetTranscriptionEngine.TranscriptionEngineOf(dbContext, cancellationToken);
        }
    }
}
