namespace Recall.FunctionalTests.FunctionalTests.LifeDetails;

using System.Net;
using System.Net.Http.Json;
using Recall.FunctionalTests.FunctionalTests.ModelProviders;
using Recall.FunctionalTests.FunctionalTests.Sessions;
using Recall.Server.Domain.LifeDetails;
using Recall.Server.Domain.Sync.Dtos;
using Shouldly;
using TestUtilities;

public class LifeDetailSyncFeedTests : TestBase
{
    private const string Words = "I started a new job at Acme today";

    [Test]
    [Property("Rule", "LD-20")]
    public async Task an_add_an_edit_and_a_delete_of_a_life_detail_each_reach_the_feed()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var start = await FactoryClient.PullAsync();

        // Act
        var work = await FactoryClient.AddLifeDetailAsync("I work at Mercy.");
        var added = await FactoryClient.PullAsync(start.Cursor);
        var edit = await FactoryClient.PutAsJsonAsync(ApiRoutes.LifeDetails.GetRecord(work.Id), new { text = "I work at Acme.", version = work.Version });
        var edited = await FactoryClient.PullAsync(added.Cursor);
        var delete = await FactoryClient.DeleteAsync(ApiRoutes.LifeDetails.GetRecord(work.Id));
        var deleted = await FactoryClient.PullAsync(edited.Cursor);

        // Assert
        edit.StatusCode.ShouldBe(HttpStatusCode.OK, await edit.Content.ReadAsStringAsync());
        delete.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        added.LifeDetails.ShouldHaveSingleItem().ShouldBe(work);
        var sent = edited.LifeDetails.ShouldHaveSingleItem();
        (sent.Id, sent.Text, sent.Version).ShouldBe((work.Id, "I work at Acme.", work.Version + 1));
        deleted.LifeDetails.ShouldBeEmpty();
        Gone(deleted).ShouldBe([("LifeDetail", work.Id)]);
    }

    [Test]
    [Property("Rule", "LD-20")]
    public async Task a_proposal_from_a_cleanup_reaches_the_feed_and_a_new_cleanup_sends_a_tombstone_for_each_proposal_it_replaces()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        var work = await FactoryClient.AddLifeDetailAsync("I work at Mercy.");
        var started = await scenario.SessionWithRunningCleanupAsync(Words);
        var start = await FactoryClient.PullAsync();
        scenario.Fake.Behavior.Reply = LifeDetailScenario.CleanupReplyWith(Words, new { change = "change", detail = 1, text = "I work at Acme." });

        // Act
        await scenario.RunJobAsync(started.Id);
        var proposed = await FactoryClient.PullAsync(start.Cursor);
        var again = await FactoryClient.PostAsync(ApiRoutes.Sessions.Cleanup(started.Id), null);
        scenario.Fake.Behavior.Reply = LifeDetailScenario.CleanupReplyWith(Words, new { change = "add", text = "I sold my car." });
        await scenario.RunJobAsync(started.Id);
        var replaced = await FactoryClient.PullAsync(proposed.Cursor);

        // Assert
        again.StatusCode.ShouldBe(HttpStatusCode.Accepted, await again.Content.ReadAsStringAsync());
        var change = proposed.LifeDetailProposals.ShouldHaveSingleItem();
        (change.Kind, change.TargetId, change.TargetText, change.Text, change.SourceSessionId)
            .ShouldBe((nameof(LifeDetailProposalKind.Change), work.Id, "I work at Mercy.", "I work at Acme.", started.Id));
        change.SourceJournalingDay.ShouldBe((await scenario.ReadAsync(started.Id)).JournalingDay);
        var add = replaced.LifeDetailProposals.ShouldHaveSingleItem();
        (add.Kind, add.Text).ShouldBe((nameof(LifeDetailProposalKind.Add), "I sold my car."));
        Gone(replaced).ShouldBe([("LifeDetailProposal", change.Id)]);
    }

    [Test]
    [Property("Rule", "LD-20")]
    public async Task an_accept_sends_the_life_detail_that_it_writes_and_a_tombstone_for_the_proposal_the_removed_life_detail_and_its_other_proposals()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var work = await FactoryClient.AddLifeDetailAsync("I work at Mercy.");
        var home = await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        LifeDetailProposal Of(ProposedChange change) => LifeDetailProposal.Create(member.TenantId, member.Id, change, null);
        var add = Of(new ProposedChange.Add(LifeDetailText.Of("I run on Sundays.", "text")));
        var change = Of(new ProposedChange.Change(work.Id, LifeDetailText.Of("I work at Acme.", "text")));
        var remove = Of(new ProposedChange.Remove(home.Id));
        var otherOnHome = Of(new ProposedChange.Change(home.Id, LifeDetailText.Of("I live in Texas.", "text")));
        await InsertAsync(add, change, remove, otherOnHome);
        var held = await FactoryClient.PullAsync();

        // Act
        var accepts = new[]
        {
            await FactoryClient.AcceptAsync(add.Id),
            await FactoryClient.AcceptAsync(change.Id),
            await FactoryClient.AcceptAsync(remove.Id),
        };
        var page = await FactoryClient.PullAsync(held.Cursor);

        // Assert
        accepts.ShouldAllBe(response => response.StatusCode == HttpStatusCode.NoContent);
        held.LifeDetailProposals.Select(p => p.Id).ShouldBe([add.Id, change.Id, remove.Id, otherOnHome.Id], ignoreOrder: true);
        page.LifeDetails.Select(d => (d.Text, d.Id == work.Id)).ShouldBe([("I run on Sundays.", false), ("I work at Acme.", true)], ignoreOrder: true);
        page.LifeDetailProposals.ShouldBeEmpty();
        Gone(page).ShouldBe(
            [
                ("LifeDetailProposal", add.Id), ("LifeDetailProposal", change.Id), ("LifeDetailProposal", remove.Id),
                ("LifeDetailProposal", otherOnHome.Id), ("LifeDetail", home.Id),
            ],
            ignoreOrder: true);
    }

    [Test]
    [Property("Rule", "LD-20")]
    public async Task a_reject_sends_a_tombstone_for_the_proposal_and_no_life_detail()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var home = await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        var remove = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Remove(home.Id), null);
        await InsertAsync(remove);
        var held = await FactoryClient.PullAsync();

        // Act
        var reject = await FactoryClient.DeleteAsync(ApiRoutes.LifeDetails.Proposal(remove.Id));
        var page = await FactoryClient.PullAsync(held.Cursor);

        // Assert
        reject.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        page.LifeDetails.ShouldBeEmpty();
        page.LifeDetailProposals.ShouldBeEmpty();
        Gone(page).ShouldBe([("LifeDetailProposal", remove.Id)]);
    }

    [Test]
    [Property("Rule", "LD-20")]
    [Property("Rule", "LD-12")]
    public async Task a_delete_of_a_life_detail_or_of_a_session_sends_a_tombstone_for_each_proposal_that_it_deletes()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var home = await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        var session = await FactoryClient.AddSessionAsync();
        var onHome = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Change(home.Id, LifeDetailText.Of("I live in Texas.", "text")), null);
        var fromSession = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Add(LifeDetailText.Of("I have a dog.", "text")), session.Id);
        await InsertAsync(onHome, fromSession);
        var held = await FactoryClient.PullAsync();

        // Act
        var deleteDetail = await FactoryClient.DeleteAsync(ApiRoutes.LifeDetails.GetRecord(home.Id));
        var deleteSession = await FactoryClient.DeleteAsync(ApiRoutes.Sessions.GetRecord(session.Id));
        var page = await FactoryClient.PullAsync(held.Cursor);

        // Assert
        (deleteDetail.StatusCode, deleteSession.StatusCode).ShouldBe((HttpStatusCode.NoContent, HttpStatusCode.NoContent));
        page.LifeDetailProposals.ShouldBeEmpty();
        Gone(page).ShouldBe(
            [("LifeDetail", home.Id), ("LifeDetailProposal", onHome.Id), ("Session", session.Id), ("LifeDetailProposal", fromSession.Id)],
            ignoreOrder: true);
    }

    [Test]
    [Property("Rule", "LD-20")]
    public async Task an_edit_of_the_target_of_a_proposal_sends_the_life_detail_and_not_the_proposal()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var work = await FactoryClient.AddLifeDetailAsync("I work at Mercy.");
        await InsertAsync(LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Remove(work.Id), null));
        var held = await FactoryClient.PullAsync();

        // Act
        var edit = await FactoryClient.PutAsJsonAsync(ApiRoutes.LifeDetails.GetRecord(work.Id), new { text = "I work at Mercy West.", version = work.Version });
        var page = await FactoryClient.PullAsync(held.Cursor);

        // Assert
        edit.StatusCode.ShouldBe(HttpStatusCode.OK, await edit.Content.ReadAsStringAsync());
        page.LifeDetails.ShouldHaveSingleItem().Text.ShouldBe("I work at Mercy West.");
        page.LifeDetailProposals.ShouldBeEmpty();
    }

    private static List<(string EntityType, string Id)> Gone(SyncChangePageDto page)
        => page.Tombstones.Select(t => (t.EntityType, t.Id)).ToList();
}
