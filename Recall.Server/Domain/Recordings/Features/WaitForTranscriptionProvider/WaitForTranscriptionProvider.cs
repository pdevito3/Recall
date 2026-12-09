namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Resources;
using Serilog;

public static class WaitForTranscriptionProvider
{
    public sealed record Command(string Id, TranscriptionEngineKind Engine) : IRequest, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.transcribe.wait_for_provider")
                .GetById(request.Id, cancellationToken);
            if (!recording.WaitsForTranscription || recording.Engine != request.Engine)
                return;

            recording.WaitForProvider();
            await dbContext.SaveChangesAsync(cancellationToken);
            _logger.Here().Information("Recording {RecordingId} waits for its provider", recording.Id);
        }
    }
}
