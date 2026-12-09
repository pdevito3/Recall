namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Resources;
using Serilog;

public static class FailTranscription
{
    /// <summary>The fault of a run on audio that grew since its begin (REC-24) fails nothing, and the answer is false, so the run begins again.</summary>
    public sealed record Command(string Id, RecordingProblem Problem, int? HighestSlice) : IRequest<bool>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, bool>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<bool> Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.transcribe.fail")
                .GetById(request.Id, cancellationToken);
            if (!recording.WaitsForTranscription)
                return true;
            if (recording.AudioGrewSince(request.HighestSlice))
                return false;

            recording.Fail(request.Problem);
            await dbContext.SaveChangesAsync(cancellationToken);
            RecordingMetrics.CountTranscriptionEnd(recording);
            _logger.Here().Warning("Recording {RecordingId} failed with {Problem}", recording.Id, request.Problem);
            return true;
        }
    }
}
