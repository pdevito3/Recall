namespace Recall.IntegrationTests.FeatureTests.Summaries;

using Microsoft.EntityFrameworkCore;
using Recall.IntegrationTests.Databases;
using Recall.Server.Domain.Sessions.Dtos;
using Recall.Server.Domain.Sessions.Features;
using Recall.Server.Domain.Summaries;
using Recall.Server.Domain.Summaries.Features;
using Recall.Server.Domain.Users;
using Recall.SharedTestHelpers.EntityGraphs;
using Recall.SharedTestHelpers.Utilities;
using Shouldly;

/// <summary>
/// Each command here sends no version. A rival commits a change to the same Summary after the load of the command, so the
/// first save of the command loses on the version of the Summary. The command then runs again on the new row. See
/// <c>docs/backend/concurrency.md</c>.
/// </summary>
public class SummaryRaceTests : TestBase
{
    private static readonly PeriodKey Monday = new(SummaryPeriod.Day, new DateOnly(2026, 3, 2));
    private static readonly SourceState OneSource = new(1, new string('a', Summary.FingerprintLength));

    [Test]
    public async Task run_begin_that_a_rival_complete_beat_after_the_load_runs_again_and_keeps_the_words()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var summary = await AddRunningSummaryAsync(owner, Monday, Guid.NewGuid());
        var job = Guid.NewGuid();
        var pause = PauseAtQuery.After("summaries.begin_run.load");
        await using var services = pause.BuildServices();

        // Act
        var begin = ScopeOf(owner, services).SendAsync(new BeginSummaryRun.Command(Monday, null, job));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new CompleteSummaryRun.Command(summary.Id, summary.RunId!, "a walk by the river", OneSource));
        pause.Release();

        // Assert
        var began = await begin;
        began.RunId.ShouldNotBe(summary.RunId);
        var stored = await StoredAsync(owner, summary.Id);
        stored.RunId.ShouldBe(began.RunId);
        stored.RunJobId.ShouldBe(job);
        stored.RunState.ShouldBe(SummaryRunState.Generating);
        stored.Content.ShouldBe("a walk by the river");
    }

    [Test]
    public async Task run_complete_that_a_rival_job_take_beat_after_the_load_runs_again_and_stores_the_words()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var summary = await AddRunningSummaryAsync(owner, Monday, jobId: null);
        var pause = PauseAtQuery.After("summaries.complete_run.load");
        await using var services = pause.BuildServices();

        // Act
        var complete = ScopeOf(owner, services).SendAsync(new CompleteSummaryRun.Command(summary.Id, summary.RunId!, "a walk by the river", OneSource));
        await pause.ReachedAsync();
        var taken = await ScopeOf(owner).SendAsync(new BeginSummaryRun.Command(Monday, summary.RunId, Guid.NewGuid()));
        pause.Release();

        // Assert
        (await complete).ShouldBeTrue();
        taken.RunId.ShouldBe(summary.RunId);
        var stored = await StoredAsync(owner, summary.Id);
        stored.RunId.ShouldBe(summary.RunId);
        stored.RunState.ShouldBe(SummaryRunState.Ready);
        stored.Content.ShouldBe("a walk by the river");
        stored.SourceFingerprint.ShouldBe(OneSource.Fingerprint);
        stored.Version.ShouldBe(summary.Version + 2);
    }

    [Test]
    public async Task run_fail_that_a_rival_job_take_beat_after_the_load_runs_again_and_stores_the_failure()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var summary = await AddRunningSummaryAsync(owner, Monday, jobId: null);
        var pause = PauseAtQuery.After("summaries.fail_run.load");
        await using var services = pause.BuildServices();

        // Act
        var fail = ScopeOf(owner, services).SendAsync(new FailSummaryRun.Command(summary.Id, summary.RunId!, SummaryFailure.ProviderRefused));
        await pause.ReachedAsync();
        var taken = await ScopeOf(owner).SendAsync(new BeginSummaryRun.Command(Monday, summary.RunId, Guid.NewGuid()));
        pause.Release();

        // Assert
        await fail;
        taken.RunId.ShouldBe(summary.RunId);
        var stored = await StoredAsync(owner, summary.Id);
        stored.RunId.ShouldBe(summary.RunId);
        stored.RunState.ShouldBe(SummaryRunState.Failed);
        stored.Failure.ShouldBe(SummaryFailure.ProviderRefused);
        stored.Version.ShouldBe(summary.Version + 2);
    }

    [Test]
    public async Task end_of_the_runs_of_a_job_that_a_rival_complete_beat_after_the_load_runs_again_and_ends_only_the_open_run()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var job = Guid.NewGuid();
        var done = await AddRunningSummaryAsync(owner, Monday, job);
        var open = await AddRunningSummaryAsync(owner, new PeriodKey(SummaryPeriod.Week, Monday.Start), job);
        var pause = PauseAtQuery.After("summaries.end_runs_of_job.load");
        await using var services = pause.BuildServices();

        // Act
        var end = ScopeOf(owner, services).SendAsync(new EndSummaryRunsOfJob.Command(job));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new CompleteSummaryRun.Command(done.Id, done.RunId!, "a walk by the river", OneSource));
        pause.Release();

        // Assert
        (await end).ShouldBe(1);
        var completed = await StoredAsync(owner, done.Id);
        completed.RunState.ShouldBe(SummaryRunState.Ready);
        completed.Content.ShouldBe("a walk by the river");
        var ended = await StoredAsync(owner, open.Id);
        ended.RunState.ShouldBe(SummaryRunState.Failed);
        ended.Failure.ShouldBe(SummaryFailure.Interrupted);
    }

    [Test]
    public async Task remove_with_no_sources_that_a_rival_complete_beat_after_the_load_runs_again_and_removes_the_summary()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var summary = await AddRunningSummaryAsync(owner, Monday, jobId: null);
        var pause = PauseAtQuery.After("summaries.remove.load");
        await using var services = pause.BuildServices();

        // Act
        var remove = ScopeOf(owner, services).SendAsync(new RemoveSummaryWithNoSources.Command(Monday));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new CompleteSummaryRun.Command(summary.Id, summary.RunId!, "a walk by the river", OneSource));
        pause.Release();

        // Assert
        await remove;
        (await ScopeOf(owner).ExecuteDbContextAsync(db => db.Summaries.AnyAsync(s => s.Id == summary.Id))).ShouldBeFalse();
    }

    [Test]
    public async Task generate_that_a_rival_job_run_beat_after_the_load_runs_again_and_keeps_the_run_of_the_job()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        await AddSessionWithWordsAsync(owner, Monday.Start);
        var summary = await AddRunningSummaryAsync(owner, Monday, jobId: null);
        await ScopeOf(owner).SendAsync(new FailSummaryRun.Command(summary.Id, summary.RunId!, SummaryFailure.ProviderUnavailable));
        var job = Guid.NewGuid();
        var pause = PauseAtQuery.After("summaries.generate.load");
        await using var services = pause.BuildServices();

        // Act
        var generate = ScopeOf(owner, services).SendAsync(new GenerateSummary.Command(SummaryPeriod.Day, Monday.Start));
        await pause.ReachedAsync();
        var began = await ScopeOf(owner).SendAsync(new BeginSummaryRun.Command(Monday, null, job));
        pause.Release();

        // Assert
        (await generate).Status.ShouldBe(nameof(SummaryStatus.Generating));
        var stored = await StoredAsync(owner, summary.Id);
        stored.RunId.ShouldBe(began.RunId);
        stored.RunJobId.ShouldBe(job);
        stored.RunState.ShouldBe(SummaryRunState.Generating);
    }

    private static async Task<User> AddOwnerAsync()
    {
        await new TestingServiceScope().StartGraph(out _)
            .AddTenant(out var tenant)
            .AddUser(out var owner)
            .Under(tenant)
            .BuildAsync();
        return owner;
    }

    private static TestingServiceScope ScopeOf(User owner, IServiceProvider? services = null)
    {
        var scope = services is null ? new TestingServiceScope() : new TestingServiceScope(services);
        scope.SetUserWithDefaults(identifier: owner.Identifier);
        return scope;
    }

    private static async Task<Summary> AddRunningSummaryAsync(User owner, PeriodKey key, Guid? jobId)
    {
        var summary = Summary.WithFirstRun(owner.TenantId, owner.Id, key, jobId);
        await ScopeOf(owner).InsertAsync(summary);
        return await StoredAsync(owner, summary.Id);
    }

    private static Task<Summary> StoredAsync(User owner, string summaryId)
        => ScopeOf(owner).ExecuteDbContextAsync(db => db.Summaries.AsNoTracking().SingleAsync(s => s.Id == summaryId));

    private static async Task AddSessionWithWordsAsync(User owner, DateOnly day)
    {
        var startedAt = new DateTimeOffset(day.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
        var added = await ScopeOf(owner).SendAsync(new AddSession.Command(new SessionForCreationDto
        {
            ClientSessionId = Guid.NewGuid().ToString(),
            StartedAt = startedAt,
            TimeZone = "UTC",
        }));
        await ScopeOf(owner).SendAsync(new SaveRawDraft.Command(added.Session.Id,
            new DraftSaveDto { Text = "a walk by the river", BaseRevision = 0, SavedAt = startedAt.AddMinutes(1) }));
    }
}
