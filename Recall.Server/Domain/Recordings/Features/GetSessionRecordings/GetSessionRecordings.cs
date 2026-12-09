namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources.Jobs;
using Transcription;

public static class GetSessionRecordings
{
    public sealed record Query(string SessionId) : IRequest<IReadOnlyList<RecordingDto>>;

    public sealed class Handler(AppDbContext dbContext, ModelStore modelStore, JobHostStatus jobHostStatus) : IRequestHandler<Query, IReadOnlyList<RecordingDto>>
    {
        public async Task<IReadOnlyList<RecordingDto>> Handle(Query request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.session_id", request.SessionId);

            var session = await dbContext.Sessions
                .TagWithOperationCallSite("recordings.list.session")
                .AsNoTracking()
                .GetById(request.SessionId, cancellationToken);
            var recordings = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.list")
                .AsNoTracking()
                .Where(r => r.SessionId == session.Id)
                .OrderBy(r => r.Id)
                .ToListAsync(cancellationToken);
            return recordings.Select(r => r.ToDto([], modelStore.Status, jobHostStatus.TranscriptionIsStopped)).ToList();
        }
    }
}
