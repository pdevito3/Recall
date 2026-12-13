namespace Recall.Server.Domain.UserSettings.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using Mappings;
using Sync;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Resources.Jobs;
using Exceptions;
using Serilog;

public static class ChangeUserSetting
{
    public sealed record Command(UserSettingChangeDto Dto) : IRequest<UserSettingDto>;

    public sealed class Handler(AppDbContext dbContext, SummarySchedules schedules) : IRequestHandler<Command, UserSettingDto>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<UserSettingDto> Handle(Command request, CancellationToken cancellationToken)
        {
            var owner = dbContext.RequireJournalOwner();
            dbContext.RequireJournalWriter();
            var dto = request.Dto;
            Activity.Current?.SetTag("app.user_id", owner.UserId);

            // A restore moves the versions back, so the version of a copy from before it can match again (SES-17).
            if (await SyncEpoch.IsGoneAsync(dbContext, dto.SyncEpoch, cancellationToken))
                throw new StaleSyncEpochException();

            var applied = false;
            var setting = await RootLock.Tenant.RunSharedAsync(dbContext, owner.TenantId, async ct =>
            {
                var stored = await dbContext.UserSettings
                    .TagWithOperationCallSite("user_settings.change.load")
                    .FirstOrDefaultAsync(ct);
                var row = stored ?? UserSetting.DefaultsFor(owner.TenantId, owner.UserId);

                applied = row.Change(dto.TimeZoneMode, dto.TimeZone, dto.LocationCaptureEnabled, dto.RequirePeopleProposalApproval, dto.RemoveFillerWords ?? row.RemoveFillerWords, dto.WriteNumbersAsDigits ?? row.WriteNumbersAsDigits, dto.Version);
                if (!applied)
                    return row;

                if (stored is null)
                    await dbContext.UserSettings.AddAsync(row, ct);
                else
                    dbContext.MoveVersionOf(row);

                await dbContext.SaveChangesAsync(ct);
                return row;
            }, cancellationToken);

            // The change is stored, so a busy job store does not fail the save: a client that sends it again with the old
            // version would get 409.
            if (applied)
                await schedules.TryEnsureAsync(owner.UserId, owner.TenantId, setting.JournalZone, cancellationToken);

            _logger.Here().Information("Took a settings change of user {UserId}, applied {Applied}", owner.UserId, applied);
            return setting.ToUserSettingDto(await SyncEpoch.CurrentAsync(dbContext, cancellationToken));
        }
    }
}
