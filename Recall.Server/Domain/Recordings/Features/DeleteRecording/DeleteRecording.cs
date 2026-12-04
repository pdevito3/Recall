namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Resources;
using Resources.Storage;
using Serilog;

public static class DeleteRecording
{
    public sealed record Command(string Id) : IRequest, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalWriter();
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.delete.load")
                .GetById(request.Id, cancellationToken);
            dbContext.Recordings.Remove(recording);
            await dbContext.SaveChangesAsync(cancellationToken);
            RecordingWork.TryDeleteFolder(fileStore, RecordingFiles.Folder(recording), recording.Id, _logger);

            _logger.Here().Information("Deleted recording {RecordingId}", recording.Id);
        }
    }
}
