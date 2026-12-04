namespace Recall.IntegrationTests.FeatureTests.Sessions;

using Microsoft.EntityFrameworkCore;
using Recall.IntegrationTests.Databases;
using Recall.Server.Domain.ModelProviders;
using Recall.Server.Domain.Sessions;
using Recall.Server.Domain.Sessions.Dtos;
using Recall.Server.Domain.Sessions.Features;
using Recall.Server.Domain.Users;
using Recall.SharedTestHelpers.EntityGraphs;
using Recall.SharedTestHelpers.Utilities;
using Shouldly;

/// <summary>
/// Each command here sends no version. A rival commits a change to the same Session after the load of the command, so the
/// first save of the command loses on the version of the Session. The command then runs again on the new row, and the change
/// of the rival stays. See <c>docs/backend/concurrency.md</c>.
/// </summary>
public class SessionRaceTests : TestBase
{
    private const string Words = "Anna walked by the river with Ben";
    private static readonly DateTimeOffset Morning = DateTimeOffset.UtcNow.AddHours(-3);

    [Test]
    public async Task cleanup_start_that_a_rival_start_beat_after_the_load_runs_again_and_joins_the_rival_run()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        await AddActiveModelProviderAsync(owner);
        var session = await AddSessionAsync(owner);
        var pause = PauseAtQuery.After("sessions.start_cleanup.load");
        await using var services = pause.BuildServices();

        // Act
        var start = ScopeOf(owner, services).SendAsync(new StartCleanup.Command(session.Id));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new StartCleanup.Command(session.Id));
        var rivalRun = (await StoredAsync(owner, session.Id)).CleanupRunId;
        pause.Release();

        // Assert
        (await start).CleanupStatus.ShouldBe(nameof(CleanupStatus.Running));
        rivalRun.ShouldNotBeNull();
        var stored = await StoredAsync(owner, session.Id);
        stored.CleanupRun.ShouldBe(CleanupRunState.Running);
        stored.CleanupRunId.ShouldBe(rivalRun);
    }

    [Test]
    public async Task cleanup_stop_that_a_rival_raw_save_beat_after_the_load_runs_again_and_both_save()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var session = await AddSessionAsync(owner);
        await BeginCleanupAsync(owner, session.Id);
        var pause = PauseAtQuery.After("sessions.stop_cleanup.load");
        await using var services = pause.BuildServices();

        // Act
        var stop = ScopeOf(owner, services).SendAsync(new StopCleanup.Command(session.Id));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new SaveRawDraft.Command(session.Id, RawSave("Anna ran by the river", 1, 1)));
        pause.Release();

        // Assert
        var stopped = await stop;
        stopped.CleanupFailure.ShouldBe(nameof(CleanupFailure.Stopped));
        stopped.RawText.ShouldBe(Doc("Anna ran by the river"));
        var stored = await StoredAsync(owner, session.Id);
        stored.CleanupRun.ShouldBe(CleanupRunState.Failed);
        stored.CleanupFailure.ShouldBe(CleanupFailure.Stopped);
        stored.Raw.Text.ShouldBe(Doc("Anna ran by the river"));
    }

    [Test]
    public async Task cleanup_run_fail_that_a_rival_raw_save_beat_after_the_load_runs_again_and_both_save()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var session = await AddSessionAsync(owner);
        var runId = await BeginCleanupAsync(owner, session.Id);
        var pause = PauseAtQuery.After("sessions.fail_cleanup.load");
        await using var services = pause.BuildServices();

        // Act
        var fail = ScopeOf(owner, services).SendAsync(new FailCleanupRun.Command(session.Id, runId, CleanupFailure.ProviderRefused));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new SaveRawDraft.Command(session.Id, RawSave("Anna ran by the river", 1, 1)));
        pause.Release();

        // Assert
        await fail;
        var stored = await StoredAsync(owner, session.Id);
        stored.CleanupRun.ShouldBe(CleanupRunState.Failed);
        stored.CleanupFailure.ShouldBe(CleanupFailure.ProviderRefused);
        stored.Raw.Text.ShouldBe(Doc("Anna ran by the river"));
    }

    [Test]
    public async Task device_cleanup_result_that_a_rival_cleaned_save_beat_after_the_load_runs_again_and_waits_beside_the_hand_edit()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var session = await AddSessionAsync(owner);
        var pause = PauseAtQuery.After("sessions.record_cleanup_result.load");
        await using var services = pause.BuildServices();

        // Act
        var record = ScopeOf(owner, services).SendAsync(new RecordCleanupResult.Command(session.Id, Result(baseCleanedRevision: 0)));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new SaveCleanedDraft.Command(session.Id, new DraftSaveDto { Text = Doc("my own words"), BaseRevision = 0, SavedAt = Morning.AddMinutes(2) }));
        pause.Release();

        // Assert
        var recorded = await record;
        recorded.CleanedText.ShouldBe(Doc("my own words"));
        recorded.WaitingCleanupRevision.ShouldBe(2);
        var stored = await StoredAsync(owner, session.Id);
        stored.Cleaned.Text.ShouldBe(Doc("my own words"));
        stored.WaitingCleanupRevision.ShouldBe(2);
        stored.CleanupRun.ShouldBe(CleanupRunState.Clean);
    }

    [Test]
    public async Task waiting_cleanup_apply_that_a_rival_raw_save_beat_after_the_load_runs_again_and_both_save()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var session = await AddSessionAsync(owner);
        await ScopeOf(owner).SendAsync(new SaveCleanedDraft.Command(session.Id, new DraftSaveDto { Text = Doc("my own words"), BaseRevision = 0, SavedAt = Morning.AddMinutes(2) }));
        var waiting = await ScopeOf(owner).SendAsync(new RecordCleanupResult.Command(session.Id, Result(baseCleanedRevision: 0)));
        var pause = PauseAtQuery.After("sessions.apply_waiting_cleanup.load");
        await using var services = pause.BuildServices();

        // Act
        var apply = ScopeOf(owner, services).SendAsync(new ApplyWaitingCleanup.Command(session.Id,
            new WaitingCleanupApplyDto { Revision = waiting.WaitingCleanupRevision!.Value, BaseCleanedRevision = waiting.CleanedDraftRevision }));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new SaveRawDraft.Command(session.Id, RawSave("Anna ran by the river", 1, 3)));
        pause.Release();

        // Assert
        var applied = await apply;
        applied.WaitingCleanupRevision.ShouldBeNull();
        var stored = await StoredAsync(owner, session.Id);
        stored.Cleaned.Text.ShouldNotBe(Doc("my own words"));
        stored.Cleaned.Text.ShouldContain("river");
        stored.WaitingCleanupRevision.ShouldBeNull();
        stored.Raw.Text.ShouldBe(Doc("Anna ran by the river"));
    }

    [Test]
    public async Task suggestion_accept_that_a_rival_reject_beat_after_the_load_runs_again_and_both_save()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var session = await AddSessionAsync(owner);
        await ScopeOf(owner).SendAsync(new RecordCleanupResult.Command(session.Id, Result(baseCleanedRevision: 0)));
        var pause = PauseAtQuery.After("sessions.respond_to_suggestion.load");
        await using var services = pause.BuildServices();

        // Act
        var accept = ScopeOf(owner, services).SendAsync(new RespondToSuggestion.Command(session.Id, Topic("walks"), Accept: true));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new RespondToSuggestion.Command(session.Id, Topic("rivers"), Accept: false));
        pause.Release();

        // Assert
        (await accept).Suggestions.ShouldBeEmpty();
        var stored = await StoredAsync(owner, session.Id);
        stored.TopicSuggestions.ShouldBeEmpty();
        stored.AiTopics.ShouldBe(["walks"]);
    }

    [Test]
    public async Task person_proposal_approve_that_a_rival_drop_beat_after_the_load_runs_again_and_both_save()
    {
        // Arrange
        var owner = await AddOwnerAsync();
        var session = await AddSessionAsync(owner);
        await ScopeOf(owner).SendAsync(new RecordCleanupResult.Command(session.Id, Result(baseCleanedRevision: 0)));
        var pause = PauseAtQuery.After("sessions.respond_to_person_proposal.load");
        await using var services = pause.BuildServices();

        // Act
        var approve = ScopeOf(owner, services).SendAsync(new RespondToPersonProposal.Command(session.Id,
            new PersonProposalResponseDto { Label = "Anna", Approve = true, CreateNew = true }));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new RespondToPersonProposal.Command(session.Id,
            new PersonProposalResponseDto { Label = "Ben", Approve = false, CreateNew = false }));
        pause.Release();

        // Assert
        var approved = await approve;
        approved.PeopleProposals.ShouldBeEmpty();
        var anna = await ScopeOf(owner).ExecuteDbContextAsync(db => db.People.SingleAsync());
        anna.Label.ShouldBe("Anna");
        var stored = await StoredAsync(owner, session.Id);
        stored.PeopleProposals.ShouldBeEmpty();
        stored.MentionedPersonIds.ShouldBe([anna.Id]);
    }

    private static string Doc(string words)
        => "{\"type\":\"doc\",\"content\":[{\"type\":\"paragraph\",\"content\":[{\"type\":\"text\",\"text\":\"" + words + "\"}]}]}";

    private static DraftSaveDto RawSave(string words, int baseRevision, int minutes)
        => new() { Text = Doc(words), BaseRevision = baseRevision, SavedAt = Morning.AddMinutes(minutes) };

    private static CleanupResultDto Result(int baseCleanedRevision) => new()
    {
        CleanedMarkdown = Words + ".",
        Synopsis = "A walk.",
        TopicSuggestions = ["walks", "rivers"],
        PeopleProposal = ["Anna", "Ben"],
        BaseRawRevision = 1,
        BaseCleanedRevision = baseCleanedRevision,
    };

    private static SuggestionResponseDto Topic(string value) => new() { Kind = nameof(SuggestionKind.Topic), Value = value };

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

    /// <summary>A Session whose Raw holds <see cref="Words"/> as its first Revision.</summary>
    private static async Task<SessionDto> AddSessionAsync(User owner)
    {
        var added = await ScopeOf(owner).SendAsync(new AddSession.Command(new SessionForCreationDto
        {
            ClientSessionId = Guid.NewGuid().ToString(),
            StartedAt = Morning,
        }));
        await ScopeOf(owner).SendAsync(new SaveRawDraft.Command(added.Session.Id, RawSave(Words, 0, 0)));
        return added.Session;
    }

    private static async Task AddActiveModelProviderAsync(User owner)
    {
        var provider = ModelProvider.Connect(owner.TenantId, ModelProviderKind.Anthropic, "Mine", null, "protected value");
        provider.Update("Mine", null, null, "claude-test", provider.Version);
        provider.Activate(DateTimeOffset.UtcNow);
        await ScopeOf(owner).InsertAsync(provider);
    }

    /// <summary>Begins a Cleanup run as the start does, with no job, so nothing ends the run but the command under test.</summary>
    private static Task<string> BeginCleanupAsync(User owner, string sessionId)
        => ScopeOf(owner).ExecuteDbContextAsync(async db =>
        {
            var session = await db.Sessions.SingleAsync(s => s.Id == sessionId);
            var runId = session.BeginCleanup();
            await db.SaveChangesAsync();
            return runId;
        });

    private static Task<Session> StoredAsync(User owner, string sessionId)
        => ScopeOf(owner).ExecuteDbContextAsync(db => db.Sessions.AsNoTracking().SingleAsync(s => s.Id == sessionId));
}
