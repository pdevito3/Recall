namespace Recall.UnitTests.Domain.Sessions;

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using BackWave.Storage;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using OpenTelemetry;
using Recall.Server.Domain;
using Recall.Server.Domain.Sessions.Features;
using Recall.Server.Domain.Sessions.Jobs;
using Recall.Server.Domain.Summaries;
using Recall.Server.Domain.Summaries.Features;
using Recall.Server.Domain.Summaries.Jobs;
using Recall.Server.Domain.Tenants;
using Recall.Server.Domain.Users;
using Recall.Server.Resources;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Shouldly;

/// <summary>A watch that finds no ended job sends no span and no line, and a store that stays down gives one warning.</summary>
[NotInParallel([nameof(JobWatchTelemetryTests), TestConstraints.StaticLogger])]
public class JobWatchTelemetryTests : IDisposable
{
    private readonly ConcurrentQueue<Activity> _spans = new();
    private readonly ConcurrentQueue<string?> _errorTypes = new();
    private readonly ActivityListener _listener;
    private readonly MeterListener _meters = new();

    public JobWatchTelemetryTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == Telemetry.ServiceName,
            // The SDK samples no span inside a SuppressInstrumentationScope.
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => Sdk.SuppressInstrumentation ? ActivitySamplingResult.None : ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = _spans.Enqueue,
        };
        ActivitySource.AddActivityListener(_listener);

        _meters.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == Telemetry.ServiceName && instrument.Name == "app.errors")
                listener.EnableMeasurementEvents(instrument);
        };
        _meters.SetMeasurementEventCallback<long>((_, _, tags, _) => _errorTypes.Enqueue(tags.ToArray().FirstOrDefault(tag => tag.Key == "exception.type").Value as string));
        _meters.Start();
    }

    public void Dispose()
    {
        _listener.Dispose();
        _meters.Dispose();
        GC.SuppressFinalize(this);
    }

    private sealed class Lines : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> All { get; } = new();

        public void Emit(LogEvent logEvent) => All.Enqueue(logEvent);
    }

    public static IEnumerable<Func<(string Name, Func<IJobStore, TimeProvider, BackgroundService> Make)>> Watches()
    {
        yield return () => (nameof(CleanupJobWatch), (store, clock) => new CleanupJobWatch(store, Substitute.For<IServiceScopeFactory>(), clock));
        yield return () => (nameof(SummaryJobWatch), (store, clock) => new SummaryJobWatch(store, Substitute.For<IServiceScopeFactory>(), clock));
    }

    // The watch takes the static logger when it is made.
    private static BackgroundService WatchWithLinesIn(Lines lines, Func<IJobStore, TimeProvider, BackgroundService> make, IJobStore store, TimeProvider clock)
    {
        var main = Log.Logger;
        Log.Logger = new LoggerConfiguration().WriteTo.Sink(lines).CreateLogger();
        try
        {
            return make(store, clock);
        }
        finally
        {
            Log.Logger = main;
        }
    }

    private static async Task TicksAsync(IJobStore store, FakeTimeProvider clock, int lists)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (ListsOf(store) < lists && DateTimeOffset.UtcNow < deadline)
        {
            clock.Advance(CleanupJobWatch.CheckInterval);
            await Task.Delay(10);
        }
    }

    // Other tests of the assembly run at the same time and start their own spans.
    private List<Activity> WatchSpans() => _spans.Where(span => span.DisplayName.StartsWith("sessions.cleanup_watch", StringComparison.Ordinal)
        || span.DisplayName.StartsWith("summaries.job_watch", StringComparison.Ordinal)).ToList();

    private static int ListsOf(IJobStore store) =>
        store.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IJobStore.ListJobsAsync));

    [Test]
    [MethodDataSource(nameof(Watches))]
    public async Task an_idle_tick_sends_no_span_and_no_line((string Name, Func<IJobStore, TimeProvider, BackgroundService> Make) watchOf)
    {
        // Arrange
        var store = Substitute.For<IJobStore>();
#pragma warning disable CA2012 // This call only names the method for the substitute. It runs no work.
        store.ListJobsAsync(default!, default).ReturnsForAnyArgs(_ => ValueTask.FromResult<IReadOnlyList<JobRecord>>([]));
#pragma warning restore CA2012
        var clock = new FakeTimeProvider();
        var lines = new Lines();
        var watch = WatchWithLinesIn(lines, watchOf.Make, store, clock);

        // Act
        await watch.StartAsync(CancellationToken.None);
        await TicksAsync(store, clock, lists: 9);
        await watch.StopAsync(CancellationToken.None);

        // Assert
        ListsOf(store).ShouldBeGreaterThanOrEqualTo(9);
        lines.All.ShouldBeEmpty();
        WatchSpans().ShouldBeEmpty();
    }

    [Test]
    [MethodDataSource(nameof(Watches))]
    public async Task a_store_that_stays_down_gives_one_warning_and_a_line_when_it_works_again((string Name, Func<IJobStore, TimeProvider, BackgroundService> Make) watchOf)
    {
        // Arrange
        var down = true;
        var store = Substitute.For<IJobStore>();
#pragma warning disable CA2012 // This call only names the method for the substitute. It runs no work.
        store.ListJobsAsync(default!, default).ReturnsForAnyArgs(_ => down
            ? ValueTask.FromException<IReadOnlyList<JobRecord>>(new TimeoutException("locked"))
            : ValueTask.FromResult<IReadOnlyList<JobRecord>>([]));
#pragma warning restore CA2012
        var clock = new FakeTimeProvider();
        var lines = new Lines();
        var watch = WatchWithLinesIn(lines, watchOf.Make, store, clock);

        // Act
        await watch.StartAsync(CancellationToken.None);
        await TicksAsync(store, clock, lists: 3);
        down = false;
        await TicksAsync(store, clock, lists: 12);
        await watch.StopAsync(CancellationToken.None);

        // Assert
        lines.All.Where(line => line.Level == LogEventLevel.Warning).ShouldHaveSingleItem().Properties["FaultType"].ToString().ShouldContain(nameof(TimeoutException));
        lines.All.Where(line => line.Level == LogEventLevel.Information).ShouldHaveSingleItem();
        WatchSpans().ShouldHaveSingleItem().DisplayName.ShouldEndWith(".failed");
    }

    /// <summary>A type that no other test of the assembly throws, so its count in app.errors is the count of this test.</summary>
    private sealed class EndOfRunLockedException : Exception;

    public static IEnumerable<Func<(string Name, Func<IJobStore, IServiceScopeFactory, TimeProvider, BackgroundService> Make, Func<Func<bool>, IMediator> MediatorThatFailsWhile)>> WatchesThatEndRuns()
    {
        yield return () => (nameof(CleanupJobWatch), (store, scopes, clock) => new CleanupJobWatch(store, scopes, clock), down => MediatorThatFails<FailCleanupRun.Command>(down));
        yield return () => (nameof(SummaryJobWatch), (store, scopes, clock) => new SummaryJobWatch(store, scopes, clock), down => MediatorThatFails<FailSummaryRun.Command>(down));
    }

    // The command fails inside the tracing behavior of the pipeline, which records and counts a server error.
    private static IMediator MediatorThatFails<TCommand>(Func<bool> down)
        where TCommand : IRequest
    {
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<TCommand>(), Arg.Any<CancellationToken>()).Returns(call => new RequestTracingBehavior<TCommand, Unit>()
            .Handle(call.Arg<TCommand>(), _ => down() ? throw new EndOfRunLockedException() : Task.FromResult(Unit.Value), call.Arg<CancellationToken>()));
        return mediator;
    }

    private static JobRecord DeadLettered(Guid jobId, string wireName) => new()
    {
        JobId = jobId,
        WireName = wireName,
        Queue = "a-queue",
        State = JobState.DeadLettered,
        DueTime = DateTimeOffset.UnixEpoch,
        TerminalAt = DateTimeOffset.UnixEpoch,
        Payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            sessionId = EntityId.New("ses"),
            summaryId = EntityId.New(Summary.IdPrefix),
            runId = EntityId.New("run"),
            userId = EntityId.New(User.IdPrefix),
            tenantId = EntityId.New(Tenant.IdPrefix),
        }),
    };

    [Test]
    [MethodDataSource(nameof(WatchesThatEndRuns))]
    public async Task a_run_that_fails_to_end_at_each_tick_gives_one_trace_one_warning_and_one_count_until_it_ends(
        (string Name, Func<IJobStore, IServiceScopeFactory, TimeProvider, BackgroundService> Make, Func<Func<bool>, IMediator> MediatorThatFailsWhile) watchOf)
    {
        // Arrange
        var down = true;
        var jobId = Guid.NewGuid();
        var wireName = watchOf.Name == nameof(CleanupJobWatch) ? CleanupJob.WireName : SummaryJobs.RunWireName;
        var store = Substitute.For<IJobStore>();
#pragma warning disable CA2012 // This call only names the method for the substitute. It runs no work.
        store.ListJobsAsync(default!, default).ReturnsForAnyArgs(call => ValueTask.FromResult<IReadOnlyList<JobRecord>>(
            call.Arg<JobQuery>() is { State: JobState.DeadLettered } query && query.WireName == wireName ? [DeadLettered(jobId, wireName)] : []));
#pragma warning restore CA2012
        var services = new ServiceCollection();
        services.AddScoped<SystemTenantAccess>();
        services.AddScoped(_ => watchOf.MediatorThatFailsWhile(() => down));
        await using var provider = services.BuildServiceProvider();
        var clock = new FakeTimeProvider();
        var lines = new Lines();
        var watch = WatchWithLinesIn(lines, (jobs, time) => watchOf.Make(jobs, provider.GetRequiredService<IServiceScopeFactory>(), time), store, clock);
        var listsInATick = watchOf.Name == nameof(CleanupJobWatch) ? 3 : 6;

        // Act
        await watch.StartAsync(CancellationToken.None);
        await TicksAsync(store, clock, lists: 4 * listsInATick);
        down = false;
        await TicksAsync(store, clock, lists: 8 * listsInATick);
        await watch.StopAsync(CancellationToken.None);

        // Assert
        lines.All.Where(line => line.Level == LogEventLevel.Warning).ShouldHaveSingleItem().Properties["JobId"].ToString().ShouldBe(jobId.ToString());
        WatchSpans().ShouldHaveSingleItem().DisplayName.ShouldEndWith(".end_run");
        _errorTypes.Count(type => type == nameof(EndOfRunLockedException)).ShouldBe(1);
    }

    /// <summary>Types that no other test of the assembly throws, so their counts in app.errors are the counts of these tests.</summary>
    private sealed class ScopeBrokenException : Exception;

    private sealed class RunLockedException : Exception;

    private sealed class RunGoneException : Exception;

    public static IEnumerable<Func<(string Name, Func<IJobStore, IServiceScopeFactory, TimeProvider, BackgroundService> Make, Func<Func<Exception?>, bool, IMediator> MediatorThatThrows)>> WatchesThatThrow()
    {
        yield return () => (nameof(CleanupJobWatch), (store, scopes, clock) => new CleanupJobWatch(store, scopes, clock), (fault, inPipeline) => MediatorThatThrows<FailCleanupRun.Command>(fault, inPipeline));
        yield return () => (nameof(SummaryJobWatch), (store, scopes, clock) => new SummaryJobWatch(store, scopes, clock), (fault, inPipeline) => MediatorThatThrows<FailSummaryRun.Command>(fault, inPipeline));
    }

    // Each call throws a new exception, as a real fault does. Outside the pipeline, no tracing behavior records or counts it.
    private static IMediator MediatorThatThrows<TCommand>(Func<Exception?> fault, bool inPipeline)
        where TCommand : IRequest
    {
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<TCommand>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Task<Unit> Run(CancellationToken _) => fault() is { } thrown ? Task.FromException<Unit>(thrown) : Task.FromResult(Unit.Value);
            return inPipeline ? new RequestTracingBehavior<TCommand, Unit>().Handle(call.Arg<TCommand>(), Run, call.Arg<CancellationToken>()) : Run(default);
        });
        return mediator;
    }

    private static (BackgroundService Watch, Lines Lines, IJobStore Store, FakeTimeProvider Clock, ServiceProvider Provider) WatchOfOneDeadLetteredJob(
        string watchName,
        Func<IJobStore, IServiceScopeFactory, TimeProvider, BackgroundService> make,
        IMediator mediator,
        Func<bool> listed)
    {
        var job = DeadLettered(Guid.NewGuid(), watchName == nameof(CleanupJobWatch) ? CleanupJob.WireName : SummaryJobs.RunWireName);
        var store = Substitute.For<IJobStore>();
#pragma warning disable CA2012 // This call only names the method for the substitute. It runs no work.
        store.ListJobsAsync(default!, default).ReturnsForAnyArgs(call => ValueTask.FromResult<IReadOnlyList<JobRecord>>(
            listed() && call.Arg<JobQuery>() is { State: JobState.DeadLettered } query && query.WireName == job.WireName ? [job] : []));
#pragma warning restore CA2012
        var services = new ServiceCollection();
        services.AddScoped<SystemTenantAccess>();
        services.AddScoped(_ => mediator);
        var provider = services.BuildServiceProvider();
        var clock = new FakeTimeProvider();
        var lines = new Lines();
        var watch = WatchWithLinesIn(lines, (jobs, time) => make(jobs, provider.GetRequiredService<IServiceScopeFactory>(), time), store, clock);
        return (watch, lines, store, clock, provider);
    }

    private static int ListsInATick(string watchName) => watchName == nameof(CleanupJobWatch) ? 3 : 6;

    [Test]
    [MethodDataSource(nameof(WatchesThatThrow))]
    public async Task a_fault_before_the_pipeline_fails_the_end_run_span_and_gives_a_warning_with_the_exception_and_one_count(
        (string Name, Func<IJobStore, IServiceScopeFactory, TimeProvider, BackgroundService> Make, Func<Func<Exception?>, bool, IMediator> MediatorThatThrows) watchOf)
    {
        // Arrange
        var (watch, lines, store, clock, provider) = WatchOfOneDeadLetteredJob(watchOf.Name, watchOf.Make, watchOf.MediatorThatThrows(() => new ScopeBrokenException(), false), () => true);
        await using var _ = provider;

        // Act
        await watch.StartAsync(CancellationToken.None);
        await TicksAsync(store, clock, lists: 4 * ListsInATick(watchOf.Name));
        await watch.StopAsync(CancellationToken.None);

        // Assert
        lines.All.Where(line => line.Level == LogEventLevel.Warning).ShouldHaveSingleItem().Exception.ShouldBeOfType<ScopeBrokenException>();
        var span = WatchSpans().ShouldHaveSingleItem();
        span.DisplayName.ShouldEndWith(".end_run");
        span.Status.ShouldBe(ActivityStatusCode.Error);
        _errorTypes.Count(type => type == nameof(ScopeBrokenException)).ShouldBe(1);
    }

    [Test]
    [MethodDataSource(nameof(WatchesThatThrow))]
    public async Task a_fault_of_a_new_type_in_a_streak_gives_a_new_trace_a_warning_and_a_count(
        (string Name, Func<IJobStore, IServiceScopeFactory, TimeProvider, BackgroundService> Make, Func<Func<Exception?>, bool, IMediator> MediatorThatThrows) watchOf)
    {
        // Arrange
        var phase = 0;
        var mediator = watchOf.MediatorThatThrows(() => phase switch { 0 => new RunLockedException(), 1 => new RunGoneException(), _ => null }, true);
        var (watch, lines, store, clock, provider) = WatchOfOneDeadLetteredJob(watchOf.Name, watchOf.Make, mediator, () => true);
        await using var _ = provider;
        var listsInATick = ListsInATick(watchOf.Name);

        // Act
        await watch.StartAsync(CancellationToken.None);
        await TicksAsync(store, clock, lists: 3 * listsInATick);
        phase = 1;
        await TicksAsync(store, clock, lists: 6 * listsInATick);
        phase = 2;
        await TicksAsync(store, clock, lists: 9 * listsInATick);
        await watch.StopAsync(CancellationToken.None);

        // Assert
        lines.All.Where(line => line.Level == LogEventLevel.Warning).Select(line => line.Exception?.GetType().Name)
            .ShouldBe([nameof(RunLockedException), nameof(RunGoneException)]);
        WatchSpans().Select(span => span.Status).ShouldBe([ActivityStatusCode.Error, ActivityStatusCode.Error]);
        _errorTypes.Count(type => type == nameof(RunLockedException)).ShouldBe(1);
        _errorTypes.Count(type => type == nameof(RunGoneException)).ShouldBe(1);
    }

    [Test]
    [MethodDataSource(nameof(WatchesThatThrow))]
    public async Task a_job_that_leaves_the_list_ends_its_streak_so_a_fault_when_it_comes_back_gives_a_new_warning(
        (string Name, Func<IJobStore, IServiceScopeFactory, TimeProvider, BackgroundService> Make, Func<Func<Exception?>, bool, IMediator> MediatorThatThrows) watchOf)
    {
        // Arrange
        var listed = true;
        var mediator = watchOf.MediatorThatThrows(() => new RunLockedException(), true);
        var (watch, lines, store, clock, provider) = WatchOfOneDeadLetteredJob(watchOf.Name, watchOf.Make, mediator, () => listed);
        await using var _ = provider;
        var listsInATick = ListsInATick(watchOf.Name);

        // Act
        await watch.StartAsync(CancellationToken.None);
        await TicksAsync(store, clock, lists: 2 * listsInATick);
        listed = false;
        await TicksAsync(store, clock, lists: 4 * listsInATick);
        listed = true;
        await TicksAsync(store, clock, lists: 6 * listsInATick);
        await watch.StopAsync(CancellationToken.None);

        // Assert
        lines.All.Count(line => line.Level == LogEventLevel.Warning).ShouldBe(2);
        WatchSpans().Count.ShouldBe(2);
    }
}
