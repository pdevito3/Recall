namespace Recall.IntegrationTests.FeatureTests.LifeDetails;

using Microsoft.EntityFrameworkCore;
using Recall.IntegrationTests.Databases;
using Recall.Server.Databases;
using Recall.Server.Domain.LifeDetails;
using Recall.Server.Domain.LifeDetails.Dtos;
using Recall.Server.Domain.LifeDetails.Features;
using Recall.Server.Domain.Users;
using Recall.Server.Exceptions;
using Recall.SharedTestHelpers.EntityGraphs;
using Recall.SharedTestHelpers.Utilities;
using Shouldly;

/// <summary>An add and an accept of an Add count the Life details of the User under one lock, so a race cannot pass the limit (LD-3).</summary>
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
