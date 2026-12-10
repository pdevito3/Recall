namespace Recall.IntegrationTests.FeatureTests.LifeDetails;

using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Recall.IntegrationTests.Databases;
using Recall.Server.Databases;
using Recall.Server.Domain.LifeDetails;
using Recall.Server.Domain.LifeDetails.Dtos;
using Recall.Server.Domain.LifeDetails.Features;
using Recall.Server.Domain.Sessions;
using Recall.Server.Domain.Sessions.Cleanup;
using Recall.Server.Domain.Sessions.Features;
using Recall.Server.Domain.Tenants;
using Recall.Server.Domain.TimeZones;
using Recall.Server.Domain.Users;
using Recall.Server.Exceptions;
using Recall.SharedTestHelpers.EntityGraphs;
using Recall.SharedTestHelpers.Utilities;
using Shouldly;

public class LifeDetailRaceTests : TestBase
{
    [Test]
    [Property("Rule", "LD-3")]
    public async Task two_adds_at_one_time_with_room_for_one_add_one_life_detail()
    {
        // Arrange
        var owner = await AddOwnerWithDetailsAsync(LifeDetail.MaxCount - 1);
        var pause = PauseAtQuery.After("life_details.add.count");
        await using var services = pause.BuildServices();

        // Act
        var first = ScopeOf(owner, services).SendAsync(new AddLifeDetail.Command(new LifeDetailForCreationDto { Text = "First" }));
        await pause.ReachedAsync();
        var second = ScopeOf(owner).SendAsync(new AddLifeDetail.Command(new LifeDetailForCreationDto { Text = "Second" }));
        await pause.WaitUntilBlockedAsync(second, () => RootLock.LifeDetails.HasWaiter(owner.Id));
        pause.Release();

        // Assert
        (await first).Text.ShouldBe("First");
        (await Should.ThrowAsync<ValidationException>(second)).Message.ShouldBe(LifeDetail.TooManyMessage);
        (await CountAsync(owner)).ShouldBe(LifeDetail.MaxCount);
    }

    [Test]
    [Property("Rule", "LD-3")]
    public async Task an_add_and_an_accept_of_an_add_at_one_time_with_room_for_one_add_one_life_detail()
    {
        // Arrange
        var owner = await AddOwnerWithDetailsAsync(LifeDetail.MaxCount - 1);
        var proposal = LifeDetailProposal.Create(owner.TenantId, owner.Id, new ProposedChange.Add(LifeDetailText.Of("Proposed", "text")), null);
        await new TestingServiceScope().InsertAsync(proposal);
        var pause = PauseAtQuery.After("life_details.accept.count");
        await using var services = pause.BuildServices();

        // Act
        var accept = ScopeOf(owner, services).SendAsync(new AcceptLifeDetailProposal.Command(proposal.Id, new LifeDetailProposalAcceptDto()));
        await pause.ReachedAsync();
        var add = ScopeOf(owner).SendAsync(new AddLifeDetail.Command(new LifeDetailForCreationDto { Text = "Typed" }));
        await pause.WaitUntilBlockedAsync(add, () => RootLock.LifeDetails.HasWaiter(owner.Id));
        pause.Release();

        // Assert
        await accept;
        (await Should.ThrowAsync<ValidationException>(add)).Message.ShouldBe(LifeDetail.TooManyMessage);
        (await CountAsync(owner)).ShouldBe(LifeDetail.MaxCount);
    }

    [Test]
    [Property("Rule", "LD-12")]
    public async Task a_proposal_saved_after_the_delete_of_its_target_is_a_stale_version_and_not_a_proposal_about_nothing()
    {
        // Arrange
        var owner = await AddOwnerWithDetailsAsync(1);
        var target = await new TestingServiceScope().ExecuteDbContextAsync(db => db.LifeDetails.IgnoreQueryFilters().SingleAsync(d => d.UserId == owner.Id));
        var late = LifeDetailProposal.Create(owner.TenantId, owner.Id, new ProposedChange.Change(target.Id, LifeDetailText.Of("New words", "text")), null);
        await ScopeOf(owner).SendAsync(new DeleteLifeDetail.Command(target.Id, null));

        // Act
        var save = () => ScopeOf(owner).InsertAsync(late);

        // Assert
        await Should.ThrowAsync<StaleVersionException>(save);
        (await new TestingServiceScope().ExecuteDbContextAsync(db => db.LifeDetailProposals.IgnoreQueryFilters().CountAsync(p => p.UserId == owner.Id))).ShouldBe(0);
    }

    [Test]
    [Property("Rule", "LD-12")]
    public async Task a_cleanup_whose_target_is_deleted_before_its_save_runs_again_and_proposes_nothing_about_it()
    {
        // Arrange
        var owner = await AddOwnerWithDetailsAsync(1);
        var target = await OnlyDetailAsync(owner);
        var (session, runId) = await RunningCleanupAsync(owner);
        var pause = PauseAtQuery.After("life_details.propose.open");
        await using var services = pause.BuildServices();

        // Act
        var cleanup = CompleteCleanupAsync(services, owner, session, runId, ChangeOf(target));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new DeleteLifeDetail.Command(target.Id, null));
        pause.Release();
        await cleanup;

        // Assert
        (await CleanupRunOfAsync(session)).ShouldBe(CleanupRunState.Clean);
        (await ProposalCountAsync(owner)).ShouldBe(0);
        (await CountAsync(owner)).ShouldBe(0);
    }

    [Test]
    [Property("Rule", "LD-12")]
    public async Task a_delete_with_no_version_whose_target_gets_a_proposal_before_its_save_runs_again_and_deletes_it()
    {
        // Arrange
        var owner = await AddOwnerWithDetailsAsync(1);
        var target = await OnlyDetailAsync(owner);
        var (session, runId) = await RunningCleanupAsync(owner);
        var pause = PauseAtQuery.After("life_details.delete.proposals");
        await using var services = pause.BuildServices();

        // Act
        var delete = ScopeOf(owner, services).SendAsync(new DeleteLifeDetail.Command(target.Id, null));
        await pause.ReachedAsync();
        await CompleteCleanupAsync(TestFixture.BaseScopeFactory, owner, session, runId, ChangeOf(target));
        var proposedDuringTheDelete = await ProposalCountAsync(owner);
        pause.Release();
        await delete;

        // Assert
        proposedDuringTheDelete.ShouldBe(1);
        (await CountAsync(owner)).ShouldBe(0);
        (await ProposalCountAsync(owner)).ShouldBe(0);
        (await CleanupRunOfAsync(session)).ShouldBe(CleanupRunState.Clean);
    }

    [Test]
    [Property("Rule", "LD-12")]
    public async Task an_accept_of_a_remove_whose_target_gets_a_proposal_before_its_save_runs_again_and_deletes_it()
    {
        // Arrange
        var owner = await AddOwnerWithDetailsAsync(1);
        var target = await OnlyDetailAsync(owner);
        var remove = LifeDetailProposal.Create(owner.TenantId, owner.Id, new ProposedChange.Remove(target.Id), null);
        await new TestingServiceScope().InsertAsync(remove);
        var (session, runId) = await RunningCleanupAsync(owner);
        var pause = PauseAtQuery.After("life_details.accept.target_proposals");
        await using var services = pause.BuildServices();

        // Act
        var accept = ScopeOf(owner, services).SendAsync(new AcceptLifeDetailProposal.Command(remove.Id, new LifeDetailProposalAcceptDto()));
        await pause.ReachedAsync();
        await CompleteCleanupAsync(TestFixture.BaseScopeFactory, owner, session, runId, ChangeOf(target));
        var proposedDuringTheAccept = await ProposalCountAsync(owner);
        pause.Release();
        await accept;

        // Assert
        proposedDuringTheAccept.ShouldBe(2);
        (await CountAsync(owner)).ShouldBe(0);
        (await ProposalCountAsync(owner)).ShouldBe(0);
        (await CleanupRunOfAsync(session)).ShouldBe(CleanupRunState.Clean);
    }

    [Test]
    [Property("Rule", "LD-4")]
    public async Task a_delete_with_the_version_that_the_user_saw_before_an_edit_gets_a_stale_version()
    {
        // Arrange
        var owner = await AddOwnerWithDetailsAsync(1);
        var target = await OnlyDetailAsync(owner);
        await ScopeOf(owner).SendAsync(new UpdateLifeDetail.Command(target.Id, new LifeDetailForUpdateDto { Text = "Edited", Version = target.Version }));

        // Act
        var delete = () => ScopeOf(owner).SendAsync(new DeleteLifeDetail.Command(target.Id, target.Version));

        // Assert
        await Should.ThrowAsync<StaleSeenVersionException>(delete);
        (await CountAsync(owner)).ShouldBe(1);
    }

    [Test]
    public async Task a_life_detail_of_a_user_that_is_not_there_is_a_server_fault_and_not_a_lost_race()
    {
        // Arrange
        var owner = await AddOwnerWithDetailsAsync(0);
        var orphan = LifeDetail.Create(owner.TenantId, $"usr_{Guid.NewGuid():N}", LifeDetailText.Of("A fact", "text"), 0);

        // Act
        var save = () => new TestingServiceScope().InsertAsync(orphan);

        // Assert
        await Should.ThrowAsync<DbUpdateException>(save);
    }

    [Test]
    public async Task a_reject_that_a_rival_accept_beat_after_the_load_runs_again_and_finds_no_proposal()
    {
        // Arrange
        var owner = await AddOwnerWithDetailsAsync(0);
        var proposal = LifeDetailProposal.Create(owner.TenantId, owner.Id, new ProposedChange.Add(LifeDetailText.Of("I work at Acme.", "text")), null);
        await new TestingServiceScope().InsertAsync(proposal);
        var pause = PauseAtQuery.After("life_details.reject.load");
        await using var services = pause.BuildServices();

        // Act
        var reject = ScopeOf(owner, services).SendAsync(new RejectLifeDetailProposal.Command(proposal.Id));
        await pause.ReachedAsync();
        await ScopeOf(owner).SendAsync(new AcceptLifeDetailProposal.Command(proposal.Id, new LifeDetailProposalAcceptDto()));
        pause.Release();

        // Assert
        await Should.ThrowAsync<NotFoundException>(reject);
        (await CountAsync(owner)).ShouldBe(1);
        (await OnlyDetailAsync(owner)).Text.ShouldBe("I work at Acme.");
        (await ProposalCountAsync(owner)).ShouldBe(0);
    }

    private static CleanupOutput ChangeOf(LifeDetail target)
        => CleanupOutput.Checked("Cleaned words.", "A day.", [], [], [],
            new LifeDetailReading.Read([new ProposedChange.Change(target.Id, LifeDetailText.Of("I work at Acme.", "text"))]))!;

    private static async Task<(Session Session, string RunId)> RunningCleanupAsync(User owner)
    {
        var session = Session.Create(owner.TenantId, owner.Id, $"race-{Guid.NewGuid():N}", DateTimeOffset.UnixEpoch, null, TimeZoneId.Utc, DateTimeOffset.UnixEpoch);
        session.SaveRaw(DraftSave.Of("I work at Acme now.", 0, DateTimeOffset.UnixEpoch));
        var runId = session.BeginCleanup();
        await new TestingServiceScope().InsertAsync(session);
        return (session, runId);
    }

    private static Task CompleteCleanupAsync(IServiceProvider services, User owner, Session session, string runId, CleanupOutput output)
        => CompleteCleanupAsync(services.GetRequiredService<IServiceScopeFactory>(), owner, session, runId, output);

    private static async Task CompleteCleanupAsync(IServiceScopeFactory scopes, User owner, Session session, string runId, CleanupOutput output)
    {
        await using var journal = scopes.CreateJournalScope(new JournalOwner(owner.Id, owner.TenantId));
        await journal.ServiceProvider.GetRequiredService<IMediator>().Send(new CompleteCleanupRun.Command(session.Id, runId, session.Raw.DraftRevision, output));
    }

    private static Task<LifeDetail> OnlyDetailAsync(User owner) => new TestingServiceScope()
        .ExecuteDbContextAsync(db => db.LifeDetails.IgnoreQueryFilters().SingleAsync(d => d.UserId == owner.Id));

    private static Task<CleanupRunState> CleanupRunOfAsync(Session session) => new TestingServiceScope()
        .ExecuteDbContextAsync(db => db.Sessions.IgnoreQueryFilters().Where(s => s.Id == session.Id).Select(s => s.CleanupRun).SingleAsync());

    private static Task<int> ProposalCountAsync(User owner) => new TestingServiceScope()
        .ExecuteDbContextAsync(db => db.LifeDetailProposals.IgnoreQueryFilters().CountAsync(p => p.UserId == owner.Id));

    private static async Task<User> AddOwnerWithDetailsAsync(int count)
    {
        await new TestingServiceScope().StartGraph(out _)
            .AddTenant(out var tenant)
            .AddUser(out var owner)
            .Under(tenant)
            .BuildAsync();
        await new TestingServiceScope().InsertAsync(Enumerable.Range(1, count)
            .Select(n => LifeDetail.Create(owner.TenantId, owner.Id, LifeDetailText.Of($"Fact {n}", "text"), 0))
            .ToArray());
        return owner;
    }

    private static TestingServiceScope ScopeOf(User owner, IServiceProvider? services = null)
    {
        var scope = services is null ? new TestingServiceScope() : new TestingServiceScope(services);
        scope.SetUserWithDefaults(identifier: owner.Identifier);
        return scope;
    }

    private static Task<int> CountAsync(User owner) => new TestingServiceScope()
        .ExecuteDbContextAsync(db => db.LifeDetails.IgnoreQueryFilters().CountAsync(d => d.UserId == owner.Id));
}
