namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources.Jobs;
using Transcription;

public static class GetRecording
{
    public sealed record Query(string Id) : IRequest<RecordingDto>;

    public sealed class Handler(AppDbContext dbContext, ModelStore modelStore, JobHostStatus jobHostStatus) : IRequestHandler<Query, RecordingDto>
    {
        public async Task<RecordingDto> Handle(Query request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.get")
                .AsNoTracking()
                .GetById(request.Id, cancellationToken);
            var stored = await dbContext.RecordingSlices
                .TagWithOperationCallSite("recordings.get.slices")
                .AsNoTracking()
                .Where(s => s.RecordingId == recording.Id)
                .OrderBy(s => s.Index)
                .Select(s => s.Index)
                .ToListAsync(cancellationToken);
            return recording.ToDto(stored, modelStore.Status, jobHostStatus.TranscriptionIsStopped);
        }
    }
}
