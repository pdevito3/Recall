namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ModelProviders;
using ModelProviders.Clients;
using Resources;
using Resources.Storage;
using Serilog;
using Transcription;

public static class BeginTranscription
{
    public sealed record Start(string AudioPath, string WorkAudioPath, long StartSample, AudioProvider? Provider, TranscriptionChoice? Choice, int? HighestSlice, string? Vocabulary)
    {
        /// <summary><see cref="Vocabulary"/> holds the terms of a person, so it prints nothing.</summary>
        public override string ToString() => nameof(Start);
    }

    /// <summary>A job of another engine does nothing, so two engines never work on one Recording at a time.</summary>
    public sealed record Command(string Id, TranscriptionEngineKind Engine, bool EngineIsReady) : IRequest<Start?>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore, ApiKeyProtector keys, TimeProvider timeProvider) : IRequestHandler<Command, Start?>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<Start?> Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.transcribe.begin")
                .GetById(request.Id, cancellationToken);
            if (!recording.WaitsForTranscription || recording.Engine != request.Engine)
                return null;

            AudioProvider? provider = null;
            TranscriptionChoice? choice = null;
            if (recording.Engine == TranscriptionEngineKind.Cloud)
            {
                var chosen = await dbContext.ModelProviders.AsNoTracking()
                    .TagWithOperationCallSite("recordings.transcribe.provider")
                    .TranscriptionFirst()
                    .FirstOrDefaultAsync(cancellationToken);
                if (chosen is null)
                {
                    await HandToLocalEngineAsync(recording, cancellationToken);
                    return null;
                }

                choice = new TranscriptionChoice(chosen.Id, chosen.Version);
                var read = keys.Read(chosen.ProtectedApiKey);
                provider = read is ProtectedKeyRead.Unreadable
                    ? null
                    : new AudioProvider(new ModelEndpoint(chosen.Kind, chosen.BaseUrl, (read as ProtectedKeyRead.Readable)?.ApiKey), chosen.TranscriptionModel!);
            }

            Start? start = null;
            if (!request.EngineIsReady)
            {
                recording.WaitForModel();
            }
            else if (recording.Engine == TranscriptionEngineKind.Cloud && provider is null)
            {
                recording.Fail(RecordingProblem.ProviderKeyUnreadable);
            }
            else if (!fileStore.Exists(RecordingFiles.Audio(recording)))
            {
                recording.Fail(RecordingProblem.AudioMissing);
            }
            else if (recording.BeginAttempt())
            {
                start = new Start(
                    fileStore.LocalPathOf(RecordingFiles.Audio(recording)),
                    fileStore.LocalPathOf(RecordingFiles.WorkAudio(recording)),
                    recording.TranscribedSamples,
                    provider,
                    choice,
                    recording.HighestStoredSlice,
                    provider is null ? null : await VocabularyAsync(cancellationToken));
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            if (recording.Status == RecordingStatus.Failed)
            {
                RecordingMetrics.CountTranscriptionEnd(recording);
                _logger.Here().Warning("Recording {RecordingId} failed with {Problem}", recording.Id, recording.Problem);
            }
            else
            {
                _logger.Here().Information("Recording {RecordingId} is {Status}, {Problem}", recording.Id, recording.Status, recording.Problem);
            }

            return start;
        }

        private async Task<string?> VocabularyAsync(CancellationToken cancellationToken)
        {
            var words = await dbContext.Corrections.AsNoTracking()
                .TagWithOperationCallSite("recordings.transcribe.corrections")
                .Select(c => new TranscriptionVocabulary.KnownWord(c.CanonicalTerm, c.LastModifiedOn ?? DateTimeOffset.MinValue))
                .ToListAsync(cancellationToken);
            var prompt = TranscriptionVocabulary.PromptOf(words);
            Activity.Current?.SetTag("app.recording.known_word_count", prompt.Terms);
            Activity.Current?.SetTag("app.recording.prompt_word_count", prompt.Sent);
            Activity.Current?.SetTag("app.recording.prompt_bytes", prompt.Bytes);
            return prompt.Text;
        }

        // The Admin took the choice of a provider back after this Recording was queued. The audio does not leave the server
        // with no choice in force, so the local engine makes the text from the saved pointer on.
        private async Task HandToLocalEngineAsync(Recording recording, CancellationToken cancellationToken)
        {
            recording.HandToLocalEngine();
            var now = timeProvider.GetUtcNow();
            await dbContext.SaveAndEnqueueAsync(
                (jobs, ct) => RecordingWork.EnqueueAsync(jobs, recording, cloudQueue: null, now, ct),
                cancellationToken);
            _logger.Here().Information("Recording {RecordingId} has no provider for audio, so the local engine makes its text", recording.Id);
        }
    }
}

/// <summary>The provider that a cloud job began with. Each change of the provider row, a new choice included, gives a new version.</summary>
public sealed record TranscriptionChoice(string ModelProviderId, uint Version);
