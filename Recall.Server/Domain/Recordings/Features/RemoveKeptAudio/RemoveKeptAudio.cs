namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Resources;
using Resources.Storage;
using Serilog;

public static class RemoveKeptAudio
{
    public sealed record Command(string Id) : IRequest, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore, TimeProvider timeProvider) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalWriter();
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.audio.remove")
                .GetById(request.Id, cancellationToken);
            // The mark is saved before the files go, so a late part (REC-24) that opened the Recording first keeps its audio.
            // After the mark no slice joins, so all the files of the Recording go: the audio, its decoded copy, and a slice
            // file that a lost save left. A job that runs again after the save removes the files that a fault left.
            if (recording.AudioDeletedAt is null)
            {
                var now = timeProvider.GetUtcNow();
                if (!recording.CanDeleteAudio(now))
                    return;

                recording.MarkAudioDeleted(now);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            fileStore.DeleteUnder(RecordingFiles.Folder(recording));
            _logger.Here().Information("Removed the kept audio of recording {RecordingId}", recording.Id);
        }
    }
}
