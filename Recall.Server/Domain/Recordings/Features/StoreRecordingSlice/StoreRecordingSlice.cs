namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using System.Security.Cryptography;
using Databases;
using Dtos;
using Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Resources.Storage;
using Serilog;

public static class StoreRecordingSlice
{
    public sealed record Command(string Id, int Index, byte[] Body) : IRequest<RecordingSliceDto>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, FileStore fileStore) : IRequestHandler<Command, RecordingSliceDto>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<RecordingSliceDto> Handle(Command request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalWriter();
            Activity.Current?.SetTag("app.recording_id", request.Id);
            Recording.ValidateSliceIndex(request.Index);
            ValidationException.Must(request.Body.Length > 0, "body", "A slice must have bytes.");

            var recording = await dbContext.Recordings
                .TagWithOperationCallSite("recordings.slice.load")
                .GetById(request.Id, cancellationToken);

            var sha256 = Convert.ToHexStringLower(SHA256.HashData(request.Body));
            var stored = await dbContext.RecordingSlices
                .TagWithOperationCallSite("recordings.slice.existing")
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.RecordingId == recording.Id && s.Index == request.Index, cancellationToken);
            if (stored is not null)
            {
                if (stored.Sha256 != sha256)
                    throw new ConflictException("index", "This slice is stored with other bytes. A stored slice does not change.");

                return new RecordingSliceDto
                {
                    Index = stored.Index,
                    ByteLength = stored.ByteLength,
                    Sha256 = stored.Sha256,
                    HighestStoredSlice = recording.HighestStoredSlice,
                };
            }

            if (request.Index == 0)
                ValidationException.Must(RecordingFiles.StartsAsFormat(recording.Format, request.Body), "body",
                    "The first slice is not audio in the format that this recording names.");

            recording.StoreSlice(request.Index, request.Body.Length);
            dbContext.RecordingSlices.Add(RecordingSlice.Of(recording, request.Index, request.Body.Length, sha256));

            using var content = new MemoryStream(request.Body, writable: false);
            await WriteAndSaveOrRemoveLateFilesAsync(recording, RecordingFiles.Slice(recording, request.Index, sha256), content, cancellationToken);

            Activity.Current?.SetTag("app.recording.highest_slice", recording.HighestStoredSlice);
            _logger.Here().Debug("Stored slice {SliceIndex} of recording {RecordingId}", request.Index, recording.Id);
            return new RecordingSliceDto
            {
                Index = request.Index,
                ByteLength = request.Body.Length,
                Sha256 = sha256,
                HighestStoredSlice = recording.HighestStoredSlice,
            };
        }

        private async Task WriteAndSaveOrRemoveLateFilesAsync(Recording recording, FileKey slice, Stream content, CancellationToken cancellationToken)
        {
            try
            {
                await fileStore.WriteAsync(slice, content, cancellationToken);
                if (!await IsStillLiveAsync(recording, cancellationToken))
                    throw new NotFoundException("The recording was not found.");

                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is NotFoundException or StaleVersionException or DbUpdateException or IOException)
            {
                dbContext.DiscardLostRace();
                if (await IsStillLiveAsync(recording, cancellationToken))
                    throw;

                RecordingWork.TryDeleteFolder(fileStore, RecordingFiles.Folder(recording), recording.Id, _logger);
                _logger.Here().Information("A slice write lost the race with the delete of recording {RecordingId}", recording.Id);
                throw new NotFoundException("The recording was not found.");
            }
        }

        private async Task<bool> IsStillLiveAsync(Recording recording, CancellationToken cancellationToken)
            => await dbContext.Recordings
                .TagWithOperationCallSite("recordings.slice.live")
                .AsNoTracking()
                .AnyAsync(r => r.Id == recording.Id, cancellationToken)
               && await dbContext.Tenants
                   .TagWithOperationCallSite("recordings.slice.tenant_live")
                   .AsNoTracking()
                   .AnyAsync(t => t.Id == recording.TenantId, cancellationToken);
    }
}
