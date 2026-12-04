namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using Jobs;
using MediatR;
using Resources;
using Serilog;

public static class CompleteTranscription
{
    /// <summary>The highest slice of the audio at the begin of the run. The answer is false when the audio grew since (REC-24), and the run begins again.</summary>
    public sealed record Command(string Id, int? HighestSlice) : IRequest<bool>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, TimeProvider timeProvider) : IRequestHandler<Command, bool>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<bool> Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.transcribe.complete")
                .GetById(request.Id, cancellationToken);
            if (!recording.WaitsForTranscription)
                return true;
            if (recording.AudioGrewSince(request.HighestSlice))
                return false;

            recording.Complete(timeProvider.GetUtcNow());
            if (recording.AudioKeptUntil is { } until)
            {
                await dbContext.SaveAndEnqueueAsync(
                    (jobs, ct) => jobs.EnqueueAsync(new DeleteRecordingAudio(recording.Id, recording.UserId, recording.TenantId), until, ct),
                    cancellationToken);
            }
            else
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            RecordingMetrics.CountTranscriptionEnd(recording);
            if (recording.Status == RecordingStatus.Failed)
                _logger.Here().Warning("Recording {RecordingId} failed with {Problem}", recording.Id, recording.Problem);
            else
                _logger.Here().Information("Recording {RecordingId} is {Status}, {Problem}", recording.Id, recording.Status, recording.Problem);
            return true;
        }
    }
}
