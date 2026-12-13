namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Serilog;
using Sessions;
using Transcription;

public static class SaveTranscriptChunk
{
    /// <summary>
    /// A chunk of an engine that no longer has the Recording is refused, so a hand-over repeats no text. A chunk that does not
    /// start where the saved text ends is refused too, so text joins with no repeat and no gap whatever the cuts of the run.
    /// <paramref name="WordTimes"/> are sample numbers as the engine gave them, null from the cloud engine, and never stored.
    /// </summary>
    public sealed record Command(string Id, TranscriptionEngineKind Engine, long FromSample, long EndSample, long TotalSamples, [property: Sensitive] string Words,
        IReadOnlyList<WordTime>? WordTimes = null) : IRequest<bool>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, TimeProvider timeProvider) : IRequestHandler<Command, bool>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<bool> Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.transcribe.chunk")
                .GetById(request.Id, cancellationToken);
            if (recording.Engine != request.Engine)
                return false;
            if (!recording.Joins(request.FromSample, request.EndSample))
            {
                _logger.Here().Warning("A chunk of recording {RecordingId} from sample {FromSample} does not join its text at {TranscribedSamples}, so its run stops",
                    recording.Id, request.FromSample, recording.TranscribedSamples);
                return false;
            }

            var words = request.Words.Trim();
            if (!StorableText.CanStore(words))
            {
                recording.Fail(RecordingProblem.EngineCrashed);
                await dbContext.SaveChangesAsync(cancellationToken);
                RecordingMetrics.CountTranscriptionEnd(recording);
                _logger.Here().Warning("The engine gave text that cannot be stored for recording {RecordingId}", recording.Id);
                return false;
            }

            Session? session = null;
            RawRevision? replaced = null;
            if (words.Length > 0)
            {
                session = await dbContext.Sessions
                    .TagWithOperationCallSite("recordings.transcribe.session")
                    .GetById(recording.SessionId, cancellationToken);
                // When a chunk made the Draft, this chunk holds each of its words, so a Recording keeps one Revision of its
                // text and not one for each chunk (SES-48).
                replaced = await dbContext.RawRevisions
                    .TagWithOperationCallSite("recordings.transcribe.replaced_chunk")
                    .FirstOrDefaultAsync(r => r.SessionId == session.Id && r.Number == session.Raw.DraftRevision && r.FromChunk, cancellationToken);
            }

            var added = recording.TakeChunk(request.EndSample, request.TotalSamples, words, request.WordTimes, draftIsFromChunk: session is null || replaced is not null);
            if (added is not null && session is not null)
            {
                if (!session.TryAppendTranscript(added, timeProvider.GetUtcNow()))
                {
                    dbContext.DiscardLostRace();
                    return await FailForLengthAsync(request.Id, cancellationToken);
                }

                if (replaced is not null)
                    dbContext.RawRevisions.Remove(replaced);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            // A long Recording saves many chunks, so each one is a Debug line, and the span of the chunk keeps the sample.
            Activity.Current?.SetTag("app.recording.end_sample", request.EndSample);
            _logger.Here().Debug("Saved a chunk of recording {RecordingId} up to sample {EndSample}", recording.Id, request.EndSample);
            return true;
        }

        private async Task<bool> FailForLengthAsync(string id, CancellationToken cancellationToken)
        {
            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.transcribe.too_long")
                .GetById(id, cancellationToken);
            recording.Fail(RecordingProblem.TextTooLong);
            await dbContext.SaveChangesAsync(cancellationToken);
            RecordingMetrics.CountTranscriptionEnd(recording);
            _logger.Here().Warning("The text of recording {RecordingId} does not fit in its session", id);
            return false;
        }
    }
}
