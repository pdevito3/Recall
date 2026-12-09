namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources.Storage;

public static class GetRecordingFile
{
    public sealed record Result(Stream Content, string ContentType, string FileName);

    public sealed record Query(string Id, string Name) : IRequest<Result>;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore) : IRequestHandler<Query, Result>
    {
        public async Task<Result> Handle(Query request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.recording_id", request.Id);

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.file.load")
                .AsNoTracking()
                .GetById(request.Id, cancellationToken);

            if (request.Name != recording.AudioFileName || recording.Status == RecordingStatus.Receiving || recording.AudioDeletedAt is not null)
                throw new Exceptions.NotFoundException("The file was not found.");

            return new Result(fileStore.OpenRead(RecordingFiles.Audio(recording)), recording.AudioContentType, recording.AudioFileName);
        }
    }
}
