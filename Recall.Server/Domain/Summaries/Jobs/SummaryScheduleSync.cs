namespace Recall.Server.Domain.Summaries.Jobs;

using Databases;
using Microsoft.EntityFrameworkCore;
using Recall.Server.Resources.Jobs;
using Resources;
using Serilog;
using Tenants;
using UserSettings;

/// <summary>
/// At each start, puts the nightly schedule of each live User in place in the time zone of the User, and removes the schedule
/// of a User that is gone. A change of the time zone moves the schedule at once, and an open of a period puts it in place for a
/// User who joined after the start.
/// </summary>
public sealed class SummaryScheduleSync(IServiceScopeFactory scopeFactory, SummarySchedules schedules) : BackgroundService
{
    private readonly ILogger _logger = Log.ForContext<SummaryScheduleSync>();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        try
        {
            await SyncAsync(stoppingToken);
        }
        catch (Exception fault) when (!stoppingToken.IsCancellationRequested)
        {
            using var trace = Telemetry.TraceRoot([], "summaries.schedule_sync.failed");
            Telemetry.RecordError(trace.Activity, fault);
            _logger.Here().Warning(fault, "The nightly summary schedules were not put in place ({FaultType}). An open of a period puts the schedule of its User in place.", fault.GetType().FullName);
        }
    }

    public async Task SyncAsync(CancellationToken cancellationToken)
    {
        List<JournalOwner> owners;
        await using (var scope = scopeFactory.CreateSystemScope())
        {
            owners = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
                .TagWithOperationCallSite("summaries.schedule_sync.users")
                .AsNoTracking()
                .Select(u => new JournalOwner(u.Id, u.TenantId))
                .ToListAsync(cancellationToken);
        }

        if (owners.Count == 0)
        {
            await schedules.RemoveAllButAsync(new HashSet<string>(), cancellationToken);
            return;
        }

        using var trace = Telemetry.TraceRoot([], "summaries.schedule_sync");
        var inPlace = 0;
        foreach (var owner in owners)
        {
            await using var scope = scopeFactory.CreateJournalScope(owner);
            var zone = await scope.ServiceProvider.GetRequiredService<AppDbContext>().LoadJournalZoneAsync(cancellationToken);
            if (await schedules.TryEnsureAsync(owner.UserId, owner.TenantId, zone, cancellationToken))
                inPlace++;
        }

        await schedules.RemoveAllButAsync(owners.Select(o => o.UserId).ToHashSet(), cancellationToken);
        _logger.Here().Information("Put the nightly summary schedules of {SummaryScheduleCount} of {UserCount} users in place", inPlace, owners.Count);
    }
}
