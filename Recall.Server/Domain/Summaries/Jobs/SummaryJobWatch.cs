namespace Recall.Server.Domain.Summaries.Jobs;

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
/// Ends the runs of a Summary job that no code of the job can end: a job in the dead letters at the attempt ceiling, a job that
/// the Owner cancels, and a quarantined job. So no Summary stays <c>Generating</c>. It only reads while no such job appears.
/// </summary>
public sealed partial class SummaryJobWatch(IJobStore store, IServiceScopeFactory scopeFactory, TimeProvider timeProvider) : BackgroundService
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

    private static readonly JobState[] EndedWithNoResult = [JobState.DeadLettered, JobState.Cancelled, JobState.Quarantined];
    private static readonly string[] WireNames = [SummaryJobs.RunWireName, SummaryJobs.RefreshWireName];

    /// <summary>The largest page that the store gives. A shorter page is the last one.</summary>
    private const int PageSize = 200;

    private bool _inFaultStreak;
    private readonly ILogger _logger = Log.ForContext<SummaryJobWatch>();
    // An Owner can requeue a job from the dead letters, and it can end there again with the same ID, so an end is the ID and
    // the time of the end. A pass keeps only the ends that the store still lists.
    private HashSet<(Guid JobId, DateTimeOffset? TerminalAt)> _ended = [];
    // The type of the fault of each end whose runs did not end.
    private Dictionary<(Guid JobId, DateTimeOffset? TerminalAt), Type> _faultsInStreak = [];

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
                    _logger.Here().Information("The watch of the Summary jobs works again");
                }
            }
            catch (Exception fault) when (!stoppingToken.IsCancellationRequested)
            {
                if (!_inFaultStreak)
                {
                    using var trace = Telemetry.TraceRoot([], "summaries.job_watch.failed");
                    Telemetry.RecordError(trace.Activity, fault);
                    _logger.Here().Warning(fault, "The watch of the Summary jobs failed ({FaultType}), and it tries again each {Seconds} s", fault.GetType().FullName, CheckInterval.TotalSeconds);
                }

                _inFaultStreak = true;
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task EndRunsOfEndedJobsAsync(CancellationToken cancellationToken)
    {
        var listed = new HashSet<(Guid, DateTimeOffset?)>();
        var faults = new Dictionary<(Guid, DateTimeOffset?), Type>();
        foreach (var wireName in WireNames)
        foreach (var state in EndedWithNoResult)
        {
            long? after = null;
            while (true)
            {
                var jobs = await store.ListJobsAsync(new JobQuery { State = state, WireName = wireName, AfterSequence = after, MaxResults = PageSize }, cancellationToken);
                foreach (var job in jobs)
                {
                    var end = (job.JobId, job.TerminalAt);
                    if (_ended.Contains(end))
                    {
                        listed.Add(end);
                        continue;
                    }

                    if (await TryEndRunsAsync(job, _faultsInStreak.GetValueOrDefault(end), cancellationToken) is { } fault)
                        faults[end] = fault;
                    else
                        listed.Add(end);
                }

                if (jobs.Count < PageSize)
                    break;
                after = jobs[^1].Sequence;
            }
        }

        _ended = listed;
        _faultsInStreak = faults;
    }

    /// <summary>
    /// Returns the type of the fault, or null when the runs ended. A try again after a fault of the same type sends no telemetry,
    /// so a fault that stays gives one trace, one warning, and one count. A fault of a new type gives them again.
    /// </summary>
    private async Task<Type?> TryEndRunsAsync(JobRecord job, Type? faultInStreak, CancellationToken cancellationToken)
    {
        ActivityScope EndRunTrace() => Telemetry.TraceRoot([("app.job_id", job.JobId)], "summaries.job_watch.end_run");

        var trace = faultInStreak is null ? EndRunTrace() : null;
        try
        {
            using (faultInStreak is null ? null : SuppressInstrumentationScope.Begin())
                await EndRunsAsync(job, cancellationToken);
            return null;
        }
        catch (Exception fault) when (!cancellationToken.IsCancellationRequested)
        {
            if (fault.GetType() != faultInStreak)
            {
                trace ??= EndRunTrace();
                Telemetry.RecordError(trace.Activity, fault);
                _logger.Here().Warning(fault, "The watch could not end the runs of Summary job {JobId} ({FaultType}), and it tries again each {Seconds} s", job.JobId, fault.GetType().FullName, CheckInterval.TotalSeconds);
            }

            return fault.GetType();
        }
        finally
        {
            trace?.Dispose();
        }
    }

    private async Task EndRunsAsync(JobRecord job, CancellationToken cancellationToken)
    {
        if (PayloadOf(job) is not { } payload)
        {
            _logger.Here().Warning("Summary job {JobId} has a payload that does not read, so no run can end from it.", job.JobId);
            return;
        }

        await using var scope = scopeFactory.CreateJournalScope(new JournalOwner(payload.UserId!, payload.TenantId!));
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

        // A run that a request began has no job until a claim, so the payload names it.
        if (payload is { SummaryId: { } summaryId, RunId: { } runId })
            await mediator.Send(new FailSummaryRun.Command(summaryId, runId, SummaryFailure.Interrupted), cancellationToken);
        await mediator.Send(new EndSummaryRunsOfJob.Command(job.JobId), cancellationToken);
    }

    /// <summary>Null when the payload holds no JSON of these jobs, or lacks a valid owner. An old job or a hand edit can do that.</summary>
    private static SummaryJobPayload? PayloadOf(JobRecord job)
    {
        try
        {
            var payload = JsonSerializer.Deserialize(job.Payload.Span, SummaryPayloadJson.Default.SummaryJobPayload);
            return payload is not null && EntityId.IsValid(payload.TenantId, Tenant.IdPrefix) && EntityId.IsValid(payload.UserId, User.IdPrefix) ? payload : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record SummaryJobPayload(string? SummaryId, string? UserId, string? TenantId, string? RunId);

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(SummaryJobPayload))]
    private sealed partial class SummaryPayloadJson : JsonSerializerContext;
}
