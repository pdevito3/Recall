namespace Recall.FunctionalTests.FunctionalTests.LifeDetails;

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Recall.FakeModelProvider;
using Recall.FunctionalTests.FunctionalTests.ModelProviders;
using Recall.FunctionalTests.FunctionalTests.Sessions;
using Recall.Server.Databases;
using Recall.Server.Domain.LifeDetails;
using Recall.Server.Domain.LifeDetails.Dtos;
using Recall.Server.Domain.LifeDetails.Features;
using Recall.Server.Domain.ModelProviders.Clients;
using Recall.Server.Domain.Tenants;
using Recall.Server.Exceptions;
using Shouldly;
using TestUtilities;

public class LifeDetailApiTests : TestBase
{
    [Test]
    [Property("Rule", "LD-4")]
    public async Task the_user_adds_edits_and_deletes_a_life_detail_with_no_model_call()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        var added = await FactoryClient.AddLifeDetailAsync("  I work as a nurse at Mercy.  ");

        // Act
        var edited = await FactoryClient.PutAsJsonAsync(ApiRoutes.LifeDetails.GetRecord(added.Id), new { text = "I work as a nurse at Acme.", version = added.Version });
        var afterEdit = await FactoryClient.LifeDetailsAsync();
        var deleted = await FactoryClient.DeleteAsync(ApiRoutes.LifeDetails.GetRecord(added.Id));

        // Assert
        added.Text.ShouldBe("I work as a nurse at Mercy.");
        edited.StatusCode.ShouldBe(HttpStatusCode.OK, await edited.Content.ReadAsStringAsync());
        afterEdit.Details.ShouldHaveSingleItem().Text.ShouldBe("I work as a nurse at Acme.");
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FactoryClient.LifeDetailsAsync()).Details.ShouldBeEmpty();
        scenario.Fake.CompletionCalls.ShouldBe(0);
    }

    [Test]
    [Property("Rule", "LD-4")]
    public async Task an_edit_with_an_old_version_is_refused()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var added = await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        (await FactoryClient.PutAsJsonAsync(ApiRoutes.LifeDetails.GetRecord(added.Id), new { text = "I live in Texas.", version = added.Version })).EnsureSuccessStatusCode();

        // Act
        var stale = await FactoryClient.PutAsJsonAsync(ApiRoutes.LifeDetails.GetRecord(added.Id), new { text = "I live in Utah.", version = added.Version });

        // Assert
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await FactoryClient.LifeDetailsAsync()).Details.ShouldHaveSingleItem().Text.ShouldBe("I live in Texas.");
    }

    [Test]
    [Property("Rule", "LD-1")]
    public async Task another_user_gets_404_on_each_route_of_a_life_detail_and_of_a_proposal()
    {
        // Arrange
        var (admin, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var detail = await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        var proposal = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Remove(detail.Id), null);
        await InsertAsync(proposal);
        FactoryClient.SignInAsAppUser(admin.Identifier);

        // Act
        var responses = new[]
        {
            await FactoryClient.GetAsync(ApiRoutes.LifeDetails.GetRecord(detail.Id)),
            await FactoryClient.PutAsJsonAsync(ApiRoutes.LifeDetails.GetRecord(detail.Id), new { text = "Mine now.", version = detail.Version }),
            await FactoryClient.DeleteAsync(ApiRoutes.LifeDetails.GetRecord(detail.Id)),
            await FactoryClient.AcceptAsync(proposal.Id),
            await FactoryClient.DeleteAsync(ApiRoutes.LifeDetails.Proposal(proposal.Id)),
        };
        var list = await FactoryClient.LifeDetailsAsync();

        // Assert
        responses.ShouldAllBe(response => response.StatusCode == HttpStatusCode.NotFound);
        list.Details.ShouldBeEmpty();
        list.Proposals.ShouldBeEmpty();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var mine = await FactoryClient.LifeDetailsAsync();
        mine.Details.ShouldHaveSingleItem().Text.ShouldBe("I live in Ohio.");
        mine.Proposals.ShouldHaveSingleItem().Id.ShouldBe(proposal.Id);
    }

    [Test]
    [Property("Rule", "LD-2")]
    public async Task a_blank_or_too_long_life_detail_is_refused_on_its_field()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);

        // Act
        var blank = await FactoryClient.PostAsJsonAsync(ApiRoutes.LifeDetails.Root, new { text = "   " });
        var tooLong = await FactoryClient.PostAsJsonAsync(ApiRoutes.LifeDetails.Root, new { text = new string('a', LifeDetailText.MaxLength + 1) });

        // Assert
        blank.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await blank.Content.ReadAsStringAsync()).ShouldContain("Please write the life detail.");
        tooLong.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await tooLong.Content.ReadAsStringAsync()).ShouldContain("500 characters");
    }

    [Test]
    [Property("Rule", "LD-3")]
    public async Task an_add_or_an_accept_past_100_life_details_gives_422_that_names_the_limit()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        await InsertAsync(Enumerable.Range(1, LifeDetail.MaxCount)
            .Select(n => LifeDetail.Create(member.TenantId, member.Id, LifeDetailText.Of($"Fact {n}", "text"), 0))
            .ToArray());
        var proposal = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Add(LifeDetailText.Of("One more fact", "text")), null);
        await InsertAsync(proposal);

        // Act
        var add = await FactoryClient.PostAsJsonAsync(ApiRoutes.LifeDetails.Root, new { text = "One more fact" });
        var accept = await FactoryClient.AcceptAsync(proposal.Id);

        // Assert
        add.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await add.Content.ReadAsStringAsync()).ShouldContain(LifeDetail.TooManyMessage);
        accept.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await accept.Content.ReadAsStringAsync()).ShouldContain(LifeDetail.TooManyMessage);
        var list = await FactoryClient.LifeDetailsAsync();
        list.Details.Count.ShouldBe(LifeDetail.MaxCount);
        list.Proposals.ShouldHaveSingleItem();
    }

    [Test]
    [Property("Rule", "LD-3")]
    public async Task a_user_at_100_life_details_can_still_accept_a_change_and_a_remove()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var details = Enumerable.Range(1, LifeDetail.MaxCount)
            .Select(n => LifeDetail.Create(member.TenantId, member.Id, LifeDetailText.Of($"Fact {n}", "text"), 0))
            .ToArray();
        await InsertAsync(details);
        var change = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Change(details[0].Id, LifeDetailText.Of("A new fact", "text")), null);
        var remove = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Remove(details[1].Id), null);
        await InsertAsync(change, remove);

        // Act
        var changed = await FactoryClient.AcceptAsync(change.Id);
        var removed = await FactoryClient.AcceptAsync(remove.Id);

        // Assert
        changed.StatusCode.ShouldBe(HttpStatusCode.NoContent, await changed.Content.ReadAsStringAsync());
        removed.StatusCode.ShouldBe(HttpStatusCode.NoContent, await removed.Content.ReadAsStringAsync());
        var list = await FactoryClient.LifeDetailsAsync();
        list.Details.Count.ShouldBe(LifeDetail.MaxCount - 1);
        list.Details.ShouldContain(d => d.Id == details[0].Id && d.Text == "A new fact");
        list.Details.ShouldNotContain(d => d.Id == details[1].Id);
        list.Proposals.ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "LD-5")]
    public async Task an_update_sends_the_words_and_each_life_detail_and_stores_the_answer_as_proposals_only()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        await FactoryClient.AddLifeDetailAsync("I work as a nurse at Mercy.");

        // Act
        var update = await FactoryClient.ProposeUpdateAsync("I have a dog named Rex.");
        var list = await FactoryClient.LifeDetailsAsync();

        // Assert
        var prompt = scenario.Fake.RequestBodies.ShouldHaveSingleItem();
        prompt.ShouldContain("1. I work as a nurse at Mercy.");
        prompt.ShouldContain("I have a dog named Rex.");
        var proposal = update.Proposals.ShouldHaveSingleItem();
        (proposal.Kind, proposal.Text, proposal.SourceSessionId).ShouldBe((nameof(LifeDetailProposalKind.Add), "I have a dog named Rex.", null));
        list.Proposals.ShouldHaveSingleItem().Id.ShouldBe(proposal.Id);
        list.Details.ShouldHaveSingleItem().Text.ShouldBe("I work as a nurse at Mercy.");
    }

    [Test]
    [Property("Rule", "LD-5")]
    [Arguments("I cannot help with that.")]
    [Arguments("""{"changes": [{"change": "add", "text": "I live in Ohio."}]}""")]
    [Arguments("""{"lifeDetailChanges": {"change": "add", "text": "I live in Ohio."}}""")]
    public async Task an_update_with_an_answer_that_has_no_list_of_changes_gives_422_and_stores_nothing(string answer)
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        scenario.Fake.Behavior.Reply = answer;

        // Act
        var update = await FactoryClient.PostAsJsonAsync(ApiRoutes.LifeDetails.Updates, new { words = "I moved to Ohio." });

        // Assert
        update.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await update.Content.ReadAsStringAsync()).ShouldContain(ProposeLifeDetailUpdate.BadAnswerMessage);
        (await FactoryClient.LifeDetailsAsync()).Proposals.ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "LD-6")]
    public async Task an_update_with_no_model_provider_tells_the_user_to_ask_an_admin()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);

        // Act
        var update = await FactoryClient.PostAsJsonAsync(ApiRoutes.LifeDetails.Updates, new { words = "I moved to Ohio." });

        // Assert
        update.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await update.Content.ReadAsStringAsync()).ShouldContain(ProposeLifeDetailUpdate.NoModelProviderMessage);
        (await FactoryClient.LifeDetailsAsync()).Proposals.ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "LD-6")]
    public async Task an_update_that_the_model_provider_does_not_answer_in_time_gives_422_that_says_so()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        scenario.Fake.Behavior.Mode = FakeMode.Hold;
        scenario.Fake.Behavior.DelayMs = 30_000;
        await using var journal = TestingWebApplicationFactory.Instance.Services.GetRequiredService<IServiceScopeFactory>()
            .CreateJournalScope(new JournalOwner(scenario.Member.Id, scenario.Member.TenantId));
        var handler = ActivatorUtilities.CreateInstance<ProposeLifeDetailUpdate.Handler>(
            journal.ServiceProvider, new ProviderLimits { LifeDetailUpdate = TimeSpan.FromSeconds(1) });

        // Act
        var update = () => handler.Handle(new ProposeLifeDetailUpdate.Command(new LifeDetailUpdateForCreationDto { Words = "I moved to Ohio." }), CancellationToken.None);

        // Assert
        (await Should.ThrowAsync<ValidationException>(update)).Message.ShouldBe(ProposeLifeDetailUpdate.TooSlowMessage);
        (await FactoryClient.LifeDetailsAsync()).Proposals.ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "LD-11")]
    public async Task an_accept_applies_each_kind_and_deletes_the_proposal_and_a_reject_only_deletes_it()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var work = await FactoryClient.AddLifeDetailAsync("I work at Mercy.");
        var home = await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        var pet = await FactoryClient.AddLifeDetailAsync("I have a cat.");
        LifeDetailProposal Of(ProposedChange change) => LifeDetailProposal.Create(member.TenantId, member.Id, change, null);
        var add = Of(new ProposedChange.Add(LifeDetailText.Of("I run on Sundays.", "text")));
        var change = Of(new ProposedChange.Change(work.Id, LifeDetailText.Of("I work at Acme.", "text")));
        var remove = Of(new ProposedChange.Remove(home.Id));
        var rejected = Of(new ProposedChange.Remove(pet.Id));
        await InsertAsync(add, change, remove, rejected);

        // Act
        var accepts = new[]
        {
            await FactoryClient.AcceptAsync(add.Id),
            await FactoryClient.AcceptAsync(change.Id),
            await FactoryClient.AcceptAsync(remove.Id),
        };
        var reject = await FactoryClient.DeleteAsync(ApiRoutes.LifeDetails.Proposal(rejected.Id));

        // Assert
        accepts.ShouldAllBe(response => response.StatusCode == HttpStatusCode.NoContent);
        reject.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var list = await FactoryClient.LifeDetailsAsync();
        list.Proposals.ShouldBeEmpty();
        list.Details.Select(d => d.Text).ShouldBe(["I work at Acme.", "I have a cat.", "I run on Sundays."], ignoreOrder: true);
        (await FactoryClient.AcceptAsync(add.Id)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    [Property("Rule", "LD-11")]
    public async Task an_accept_records_the_kind_of_its_proposal_on_its_span()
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
        await InsertAsync(add, change, remove);

        // Act
        foreach (var proposal in new[] { add, change, remove })
            (await FactoryClient.AcceptAsync(proposal.Id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Assert
        (KindOn(add), KindOn(change), KindOn(remove)).ShouldBe(("Add", "Change", "Remove"));

        string? KindOn(LifeDetailProposal proposal) => AllExportedSpans()
            .Where(s => s.GetTagItem("app.life_detail_proposal_id") as string == proposal.Id)
            .Select(s => s.GetTagItem("app.life_detail_proposal.kind") as string)
            .FirstOrDefault(kind => kind is not null);
    }

    [Test]
    [Property("Rule", "LD-11")]
    public async Task an_accept_of_a_remove_records_on_its_span_if_it_scrubbed_the_wal()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var home = await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        var remove = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Remove(home.Id), null);
        await InsertAsync(remove);

        // Act
        var accepted = await FactoryClient.AcceptAsync(remove.Id);

        // Assert
        accepted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AllExportedSpans()
            .Where(s => s.GetTagItem("app.life_detail_proposal_id") as string == remove.Id)
            .ShouldContain(s => s.GetTagItem("app.life_detail_proposal.wal_scrubbed") is bool);
    }

    [Test]
    [Property("Rule", "LD-13")]
    public async Task the_user_edits_the_words_of_a_proposal_in_the_accept_and_a_remove_has_none_to_edit()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var home = await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        var add = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Add(LifeDetailText.Of("I have a dog.", "text")), null);
        var remove = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Remove(home.Id), null);
        await InsertAsync(add, remove);

        // Act
        var edited = await FactoryClient.AcceptAsync(add.Id, "I have a dog named Rex.");
        var removeWithWords = await FactoryClient.AcceptAsync(remove.Id, "New words");

        // Assert
        edited.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        removeWithWords.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await removeWithWords.Content.ReadAsStringAsync()).ShouldContain("A proposal to remove a life detail has no words to edit.");
        var list = await FactoryClient.LifeDetailsAsync();
        list.Details.Select(d => d.Text).ShouldBe(["I live in Ohio.", "I have a dog named Rex."], ignoreOrder: true);
        list.Proposals.ShouldHaveSingleItem().Id.ShouldBe(remove.Id);
    }

    [Test]
    [Property("Rule", "LD-12")]
    public async Task a_delete_of_a_life_detail_deletes_each_proposal_that_targets_it()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var home = await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        var work = await FactoryClient.AddLifeDetailAsync("I work at Mercy.");
        var onHome = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Change(home.Id, LifeDetailText.Of("I live in Texas.", "text")), null);
        var onWork = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Remove(work.Id), null);
        await InsertAsync(onHome, onWork);

        // Act
        var deleted = await FactoryClient.DeleteAsync(ApiRoutes.LifeDetails.GetRecord(home.Id));

        // Assert
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FactoryClient.LifeDetailsAsync()).Proposals.ShouldHaveSingleItem().Id.ShouldBe(onWork.Id);
    }

    [Test]
    [Property("Rule", "LD-12")]
    public async Task an_accept_of_a_remove_deletes_each_other_proposal_on_the_fact()
    {
        // Arrange
        var (_, member) = await JournalScenario.AddPeopleAsync();
        FactoryClient.SignInAsAppUser(member.Identifier);
        var home = await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        var remove = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Remove(home.Id), null);
        var change = LifeDetailProposal.Create(member.TenantId, member.Id, new ProposedChange.Change(home.Id, LifeDetailText.Of("I live in Texas.", "text")), null);
        await InsertAsync(remove, change);

        // Act
        var accepted = await FactoryClient.AcceptAsync(remove.Id);

        // Assert
        accepted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var list = await FactoryClient.LifeDetailsAsync();
        list.Details.ShouldBeEmpty();
        list.Proposals.ShouldBeEmpty();
    }
}
