namespace Recall.FunctionalTests.FunctionalTests.LifeDetails;

using System.Net;
using System.Net.Http.Json;
using Recall.FunctionalTests.FunctionalTests.ModelProviders;
using Recall.FunctionalTests.FunctionalTests.Summaries;
using Recall.Server.Domain.LifeDetails;
using Recall.Server.Domain.LifeDetails.Dtos;
using Recall.Server.Domain.Summaries;
using Serilog.Events;
using Shouldly;
using TestUtilities;

public class LifeDetailCleanupTests : TestBase
{
    private const string Words = "I started a new job at Acme today and I sold my car";

    [Test]
    [Property("Rule", "LD-7")]
    [Property("Rule", "LD-8")]
    [Property("Rule", "LD-15")]
    public async Task a_cleanup_reads_each_life_detail_and_proposes_the_changes_of_its_session_and_raw_stays()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        var work = await FactoryClient.AddLifeDetailAsync("I work at Mercy.");
        var car = await FactoryClient.AddLifeDetailAsync("I drive a red car.");
        // Two adds in one millisecond can take either order, and the prompt numbers the Life details in the order of the list.
        var inPrompt = (await FactoryClient.LifeDetailsAsync()).Details.Select(d => d.Id).ToList();
        int NumberOf(LifeDetailDto detail) => inPrompt.IndexOf(detail.Id) + 1;
        var started = await scenario.SessionWithRunningCleanupAsync(Words);
        scenario.Fake.Behavior.Reply = LifeDetailScenario.CleanupReplyWith(
            Words,
            new { change = "change", detail = NumberOf(work), text = "I work at Acme." },
            new { change = "remove", detail = NumberOf(car) },
            new { change = "add", text = "I am looking for a new car." });

        // Act
        await scenario.RunJobAsync(started.Id);
        var session = await scenario.ReadAsync(started.Id);
        var list = await FactoryClient.LifeDetailsAsync();

        // Assert
        var prompt = scenario.Fake.RequestBodies.ShouldHaveSingleItem();
        prompt.ShouldContain($"{NumberOf(work)}. I work at Mercy.");
        prompt.ShouldContain($"{NumberOf(car)}. I drive a red car.");
        prompt.ShouldContain("keeps the meaning of the Raw text");
        session.RawText.ShouldBe(started.RawText);
        list.Proposals.Select(p => (p.Kind, p.TargetId, p.Text)).ShouldBe(
        [
            (nameof(LifeDetailProposalKind.Change), work.Id, "I work at Acme."),
            (nameof(LifeDetailProposalKind.Remove), car.Id, null),
            (nameof(LifeDetailProposalKind.Add), null, "I am looking for a new car."),
        ], ignoreOrder: true);
        list.Proposals.ShouldAllBe(p => p.SourceSessionId == started.Id && p.SourceJournalingDay == session.JournalingDay);
        list.Details.Select(d => d.Text).ShouldBe(["I work at Mercy.", "I drive a red car."], ignoreOrder: true);
    }

    [Test]
    [Property("Rule", "LD-8")]
    [Property("Rule", "LD-10")]
    [Arguments("""{"cleanedMarkdown": "The new words.", "synopsis": "A day."}""", true, false)]
    [Arguments("""{"cleanedMarkdown": "The new words.", "synopsis": "A day.", "lifeDetailChanges": {"change": "add", "text": "I sold my car."}}""", true, true)]
    [Arguments("""{"cleanedMarkdown": "The new words.", "synopsis": "A day.", "lifeDetailChanges": []}""", false, false)]
    public async Task a_cleanup_answer_completes_and_only_a_list_of_changes_replaces_the_open_proposals_of_its_session(string answer, bool keepsTheProposal, bool logsAWarning)
    {
        // Arrange
        var logs = TestingWebApplicationFactory.Instance.CapturedLogs;
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        var started = await scenario.SessionWithRunningCleanupAsync(Words);
        scenario.Fake.Behavior.Reply = LifeDetailScenario.CleanupReplyWith(Words, new { change = "add", text = "I work at Acme." });
        await scenario.RunJobAsync(started.Id);
        var earlier = (await FactoryClient.LifeDetailsAsync()).Proposals.ShouldHaveSingleItem();
        var again = await FactoryClient.PostAsync(ApiRoutes.Sessions.Cleanup(started.Id), null);
        again.StatusCode.ShouldBe(HttpStatusCode.Accepted, await again.Content.ReadAsStringAsync());
        scenario.Fake.Behavior.Reply = answer;

        // Act
        await scenario.RunJobAsync(started.Id);

        // Assert
        (await scenario.ReadAsync(started.Id)).CleanedText.ShouldContain("The new words.");
        var proposals = (await FactoryClient.LifeDetailsAsync()).Proposals;
        proposals.Select(p => p.Id).ShouldBe(keepsTheProposal ? [earlier.Id] : []);
        var warnings = logs.Holding(started.Id).Where(e => e.Level == LogEventLevel.Warning).ToList();
        warnings.Count.ShouldBe(logsAWarning ? 1 : 0);
        logs.Holding("I sold my car").ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "LD-9")]
    public async Task a_cleanup_proposes_no_add_of_a_fact_that_is_a_life_detail_or_an_open_add()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        await FactoryClient.AddLifeDetailAsync("I work at Acme.");
        await FactoryClient.ProposeUpdateAsync("I have a dog.");
        var started = await scenario.SessionWithRunningCleanupAsync(Words);
        scenario.Fake.Behavior.Reply = LifeDetailScenario.CleanupReplyWith(
            Words,
            new { change = "add", text = " i work at ACME. " },
            new { change = "add", text = "I HAVE A DOG." },
            new { change = "add", text = "I sold my car." });

        // Act
        await scenario.RunJobAsync(started.Id);

        // Assert
        var proposals = (await FactoryClient.LifeDetailsAsync()).Proposals;
        proposals.ShouldContain(p => p.SourceSessionId == started.Id && p.Text == "I sold my car.");
        proposals.Select(p => (p.Text, p.SourceSessionId)).ShouldBe([("I have a dog.", null), ("I sold my car.", started.Id)], ignoreOrder: true);
    }

    [Test]
    [Property("Rule", "LD-10")]
    public async Task a_new_cleanup_of_a_session_replaces_its_open_proposals()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        var started = await scenario.SessionWithRunningCleanupAsync(Words);
        scenario.Fake.Behavior.Reply = LifeDetailScenario.CleanupReplyWith(Words, new { change = "add", text = "I work at Acme." });
        await scenario.RunJobAsync(started.Id);
        var again = await FactoryClient.PostAsync(ApiRoutes.Sessions.Cleanup(started.Id), null);
        again.StatusCode.ShouldBe(HttpStatusCode.Accepted, await again.Content.ReadAsStringAsync());
        scenario.Fake.Behavior.Reply = LifeDetailScenario.CleanupReplyWith(Words, new { change = "add", text = "I sold my car." });

        // Act
        await scenario.RunJobAsync(started.Id);

        // Assert
        (await FactoryClient.LifeDetailsAsync()).Proposals.ShouldHaveSingleItem().Text.ShouldBe("I sold my car.");
    }

    [Test]
    [Property("Rule", "LD-10")]
    public async Task a_device_cleanup_keeps_the_open_proposals_of_its_session()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        var started = await scenario.SessionWithRunningCleanupAsync(Words);
        scenario.Fake.Behavior.Reply = LifeDetailScenario.CleanupReplyWith(Words, new { change = "add", text = "I work at Acme." });
        await scenario.RunJobAsync(started.Id);
        var cleaned = await scenario.ReadAsync(started.Id);
        (await FactoryClient.LifeDetailsAsync()).Proposals.ShouldHaveSingleItem().SourceSessionId.ShouldBe(started.Id);

        // Act
        var device = await FactoryClient.PostAsJsonAsync(ApiRoutes.Sessions.CleanupResult(started.Id), new
        {
            cleanedMarkdown = "The words of the device.",
            baseRawRevision = cleaned.RawLatestRevision,
            baseCleanedRevision = cleaned.CleanedDraftRevision,
        });

        // Assert
        device.StatusCode.ShouldBe(HttpStatusCode.OK, await device.Content.ReadAsStringAsync());
        (await scenario.ReadAsync(started.Id)).CleanedText.ShouldContain("The words of the device.");
        (await FactoryClient.LifeDetailsAsync()).Proposals.ShouldHaveSingleItem().Text.ShouldBe("I work at Acme.");
    }

    [Test]
    [Property("Rule", "LD-12")]
    public async Task a_delete_of_a_session_deletes_each_proposal_that_names_it()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        var started = await scenario.SessionWithRunningCleanupAsync(Words);
        scenario.Fake.Behavior.Reply = LifeDetailScenario.CleanupReplyWith(Words, new { change = "add", text = "I work at Acme." });
        await scenario.RunJobAsync(started.Id);
        scenario.Fake.Behavior.Reply = null;
        await FactoryClient.ProposeUpdateAsync("I have a dog.");
        (await FactoryClient.LifeDetailsAsync()).Proposals.Select(p => p.SourceSessionId).ShouldBe([started.Id, null], ignoreOrder: true);

        // Act
        var deleted = await FactoryClient.DeleteAsync(ApiRoutes.Sessions.GetRecord(started.Id));

        // Assert
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FactoryClient.LifeDetailsAsync()).Proposals.ShouldHaveSingleItem().Text.ShouldBe("I have a dog.");
    }

    [Test]
    [Property("Rule", "LD-14")]
    public async Task a_summary_reads_each_life_detail_and_a_change_to_one_leaves_the_summary_ready()
    {
        // Arrange
        await using var scenario = await CleanupScenario.StartAsync(FactoryClient);
        var detail = await FactoryClient.AddLifeDetailAsync("I work as a nurse at Mercy.");
        await FactoryClient.SessionOnAsync(SummaryScenario.Monday, "a long shift");
        await FactoryClient.OpenAndRunAsync(SummaryPeriod.Day, SummaryScenario.Monday);

        // Act
        await FactoryClient.AddLifeDetailAsync("I live in Ohio.");
        (await FactoryClient.DeleteAsync(ApiRoutes.LifeDetails.GetRecord(detail.Id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var day = await FactoryClient.ReadAsync(SummaryPeriod.Day, SummaryScenario.Monday);

        // Assert
        scenario.Fake.RequestBodies.ShouldContain(body => body.Contains("1. I work as a nurse at Mercy."));
        day.Status.ShouldBe(nameof(SummaryStatus.Ready));
    }
}
