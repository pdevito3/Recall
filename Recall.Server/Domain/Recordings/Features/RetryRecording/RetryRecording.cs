namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using BackWave.Storage;
using Databases;
using Dtos;
using MediatR;
using Resources;
using Resources.Jobs;
using Serilog;
using Transcription;

public static class RetryRecording
{
    public sealed record Command(string Id) : IRequest<RecordingDto>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, ModelStore modelStore, JobHostStatus jobHostStatus, IJobStore jobStore, TimeProvider timeProvider) : IRequestHandler<Command, RecordingDto>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<RecordingDto> Handle(Command request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalWriter();
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.retry.load")
                .GetById(request.Id, cancellationToken);
            recording.Retry(await RecordingWork.ChosenEngineAsync(dbContext, cancellationToken));
            await dbContext.SaveChangesAsync(cancellationToken);
            await RecordingWork.TryQueueTranscriptionAsync(dbContext, jobStore, recording, timeProvider, _logger);

            _logger.Here().Information("Queued recording {RecordingId} again", recording.Id);
            return recording.ToDto([], modelStore.Status, jobHostStatus.TranscriptionIsStopped);
        }
    }
}
