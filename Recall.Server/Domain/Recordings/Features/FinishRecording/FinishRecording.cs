namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using BackWave.Storage;
using Databases;
using Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Resources.Jobs;
using Resources.Storage;
using Serilog;
using Transcription;

public static class FinishRecording
{
    public sealed record Command(string Id, RecordingFinishDto Dto) : IRequest<RecordingDto>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore, ModelStore modelStore, JobHostStatus jobHostStatus, IJobStore jobStore, TimeProvider timeProvider)
        : IRequestHandler<Command, RecordingDto>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<RecordingDto> Handle(Command request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalWriter();
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.finish.load")
                .GetById(request.Id, cancellationToken);
            var slices = await dbContext.RecordingSlices
                .TagWithOperationCallSite("recordings.finish.slices")
                .AsNoTracking()
                .Where(s => s.RecordingId == recording.Id)
                .OrderBy(s => s.Index)
                .ToListAsync(cancellationToken);
            var stored = slices.Select(s => s.Index).ToList();

            if (recording.Status != RecordingStatus.Receiving && request.Dto.SliceCount == stored.Count && request.Dto.ByteLength == recording.ByteLength)
            {
                if (recording.WaitsForTranscription)
                    await RecordingWork.TryQueueTranscriptionAsync(dbContext, jobStore, recording, timeProvider, _logger);
                return recording.ToDto(stored, modelStore.Status, jobHostStatus.TranscriptionIsStopped);
            }

            var joinedThrough = recording.QuietEndThroughSlice;
            recording.Finish(stored, request.Dto.SliceCount, request.Dto.ByteLength, await RecordingWork.ChosenEngineAsync(dbContext, cancellationToken),
                request.Dto.ParagraphTapsMs);
            await RecordingWork.JoinAudioAndSaveAsync(dbContext, fileStore, recording, slices, joinedThrough, _logger, cancellationToken);
            await RecordingWork.TryQueueTranscriptionAsync(dbContext, jobStore, recording, timeProvider, _logger);

            Activity.Current?.SetTag("app.recording.byte_length", recording.ByteLength);
            _logger.Here().Information("Finished the upload of recording {RecordingId}: {SliceCount} slices, {ByteLength} bytes",
                recording.Id, stored.Count, recording.ByteLength);
            return recording.ToDto(stored, modelStore.Status, jobHostStatus.TranscriptionIsStopped);
        }
    }
}
