namespace Recall.Server.Domain.Sessions.Jobs;

using System.Text.Json;
using System.Text.Json.Serialization;
using BackWave.Storage;
using Databases;
using Features;
using MediatR;
using OpenTelemetry;
using Resources;
using Serilog;
using Tenants;
using Users;

/// <summary>
/// Ends the run of a job that no code of the job can end: a job in the dead letters at the attempt ceiling, a job that the Owner
/// cancels, and a quarantined job. A BackWave observer would do this, but its claim writes on each poll, so an idle server
/// would write to the disk. This watch only reads while no such job appears.
/// </summary>
public sealed partial class CleanupJobWatch(IJobStore store, IServiceScopeFactory scopeFactory, TimeProvider timeProvider) : BackgroundService
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

    private static readonly JobState[] EndedWithNoResult = [JobState.DeadLettered, JobState.Cancelled, JobState.Quarantined];
    /// <summary>The largest page that the store gives. A shorter page is the last one.</summary>
    private const int PageSize = 200;

    private bool _inFaultStreak;
    private readonly ILogger _logger = Log.ForContext<CleanupJobWatch>();
    private readonly HashSet<Guid> _ended = [];
    // The type of the fault of each job whose run did not end. A pass keeps only the jobs that the store still lists.
    private Dictionary<Guid, Type> _faultsInStreak = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        using var timer = new PeriodicTimer(CheckInterval, timeProvider);
        do
        {
            try
            {
                await EndRunsOfEndedJobsAsync(stoppingToken);
                if (_inFaultStreak)
                {
                    _inFaultStreak = false;
                    _logger.Here().Information("The watch of the Cleanup jobs works again");
                }
            }
            catch (Exception fault) when (!stoppingToken.IsCancellationRequested)
            {
                if (!_inFaultStreak)
                {
                    using var trace = Telemetry.TraceRoot([], "sessions.cleanup_watch.failed");
                    Telemetry.RecordError(trace.Activity, fault);
                    _logger.Here().Warning(fault, "The watch of the Cleanup jobs failed ({FaultType}), and it tries again each {Seconds} s", fault.GetType().FullName, CheckInterval.TotalSeconds);
                }

                _inFaultStreak = true;
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task EndRunsOfEndedJobsAsync(CancellationToken cancellationToken)
    {
        var faults = new Dictionary<Guid, Type>();
        foreach (var state in EndedWithNoResult)
        {
            long? after = null;
            while (true)
            {
                var jobs = await store.ListJobsAsync(new JobQuery { State = state, WireName = CleanupJob.WireName, AfterSequence = after, MaxResults = PageSize }, cancellationToken);
                foreach (var job in jobs.Where(job => !_ended.Contains(job.JobId)))
                {
                    if (await TryEndRunAsync(job, _faultsInStreak.GetValueOrDefault(job.JobId), cancellationToken) is { } fault)
                        faults[job.JobId] = fault;
                    else
                        _ended.Add(job.JobId);
                }

                if (jobs.Count < PageSize)
                    break;
                after = jobs[^1].Sequence;
            }
        }

        _faultsInStreak = faults;
    }

    /// <summary>
    /// Returns the type of the fault, or null when the run ended. A try again after a fault of the same type sends no telemetry,
    /// so a fault that stays gives one trace, one warning, and one count. A fault of a new type gives them again.
    /// </summary>
    private async Task<Type?> TryEndRunAsync(JobRecord job, Type? faultInStreak, CancellationToken cancellationToken)
    {
        ActivityScope EndRunTrace() => Telemetry.TraceRoot([("app.job_id", job.JobId)], "sessions.cleanup_watch.end_run");

        var trace = faultInStreak is null ? EndRunTrace() : null;
        try
        {
            using (faultInStreak is null ? null : SuppressInstrumentationScope.Begin())
                await EndRunAsync(job, cancellationToken);
            return null;
        }
        catch (Exception fault) when (!cancellationToken.IsCancellationRequested)
        {
            if (fault.GetType() != faultInStreak)
            {
                trace ??= EndRunTrace();
                Telemetry.RecordError(trace.Activity, fault);
                _logger.Here().Warning(fault, "The watch could not end the run of Cleanup job {JobId} ({FaultType}), and it tries again each {Seconds} s", job.JobId, fault.GetType().FullName, CheckInterval.TotalSeconds);
            }

            return fault.GetType();
        }
        finally
        {
            trace?.Dispose();
        }
    }

    private async Task EndRunAsync(JobRecord job, CancellationToken cancellationToken)
    {
        if (PayloadOf(job) is not { } payload)
        {
            _logger.Here().Warning("Cleanup job {JobId} has a payload that does not read, so no run can end from it.", job.JobId);
            return;
        }

        await using var scope = scopeFactory.CreateJournalScope(new JournalOwner(payload.UserId!, payload.TenantId!));
        await scope.ServiceProvider.GetRequiredService<IMediator>()
            .Send(new FailCleanupRun.Command(payload.SessionId!, payload.RunId!, CleanupFailure.Interrupted), cancellationToken);
    }

    /// <summary>Null when the payload holds no JSON of this job, or lacks a valid ID. An old job or a hand edit can do that.</summary>
    private static CleanupPayload? PayloadOf(JobRecord job)
    {
        try
        {
            var payload = JsonSerializer.Deserialize(job.Payload.Span, CleanupPayloadJson.Default.CleanupPayload);
            return payload is { SessionId: not null, RunId: not null } && EntityId.IsValid(payload.TenantId, Tenant.IdPrefix) && EntityId.IsValid(payload.UserId, User.IdPrefix) ? payload : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record CleanupPayload(string? SessionId, string? UserId, string? TenantId, string? RunId);

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(CleanupPayload))]
    private sealed partial class CleanupPayloadJson : JsonSerializerContext;
}
