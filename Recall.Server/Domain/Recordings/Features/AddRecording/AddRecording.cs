namespace Recall.Server.Domain.Recordings.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Resources.Jobs;
using Serilog;
using Transcription;

public static class AddRecording
{
    public sealed record Result(RecordingDto Recording, bool IsNew);

    public sealed record Command(string SessionId, RecordingForCreationDto Dto) : IRequest<Result>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, ModelStore modelStore, JobHostStatus jobHostStatus) : IRequestHandler<Command, Result>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<Result> Handle(Command request, CancellationToken cancellationToken)
        {
            var owner = dbContext.RequireJournalOwner();
            var dto = request.Dto;
            ValidationException.Must(Enum.TryParse<RecordingFormat>(dto.Format, out var format) && Enum.GetName(format) == dto.Format,
                "format", "The audio format must be Webm or Mp4.");
            ValidationException.ThrowWhenNullOrWhitespace(dto.ClientRecordingId, "clientRecordingId", "Please provide a client recording ID.");
            ValidationException.ThrowWhenHasCharacterNotStorable(dto.ClientRecordingId, "clientRecordingId", "The client recording ID has a character that is not allowed.");

            var result = await RootLock.Tenant.RunSharedAsync(dbContext, owner.TenantId, async ct =>
            {
                var session = await dbContext.Sessions
                    .TagWithOperationCallSite("recordings.add.session")
                    .AsNoTracking()
                    .GetById(request.SessionId, ct);

                var existing = await dbContext.Recordings
                    .TagWithOperationCallSite("recordings.add.replay")
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.ClientRecordingId == dto.ClientRecordingId, ct);
                if (existing is not null)
                    return new Result(existing.ToDto([], modelStore.Status, jobHostStatus.TranscriptionIsStopped), false);

                var recording = Recording.Create(owner.TenantId, owner.UserId, session.Id, dto.ClientRecordingId, format);
                await dbContext.Recordings.AddAsync(recording, ct);
                await dbContext.SaveChangesAsync(ct);
                return new Result(recording.ToDto([], modelStore.Status, jobHostStatus.TranscriptionIsStopped), true);
            }, cancellationToken);

            Activity.Current?.SetTag("app.recording_id", result.Recording.Id);
            Activity.Current?.SetTag("app.recording.is_new", result.IsNew);
            _logger.Here().Information("Added recording {RecordingId}, new {IsNew}", result.Recording.Id, result.IsNew);
            return result;
        }
    }
}
