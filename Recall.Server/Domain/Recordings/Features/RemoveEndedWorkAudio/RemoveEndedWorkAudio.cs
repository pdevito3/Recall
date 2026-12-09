namespace Recall.Server.Domain.Recordings.Features;

using Databases;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources.Storage;
using Serilog;

public static class RemoveEndedWorkAudio
{
    public sealed record Command(string Id) : IRequest;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalWriter();
            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.transcribe.ended")
                .AsNoTracking()
                .GetById(request.Id, cancellationToken);
            if (!recording.WaitsForTranscription)
                RecordingWork.TryDeleteWorkAudio(fileStore, recording, _logger);
        }
    }
}
