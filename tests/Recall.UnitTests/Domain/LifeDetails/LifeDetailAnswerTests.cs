namespace Recall.UnitTests.Domain.LifeDetails;

using Recall.Server.Domain.LifeDetails;
using Recall.Server.Domain.Sessions.Cleanup;
using Shouldly;

public class LifeDetailAnswerTests
{
    private static readonly IReadOnlyList<string> InPrompt = ["lfd_first", "lfd_second"];

    private static LifeDetailText TextOf(string words) => LifeDetailText.Of(words, "text");

    [Test]
    [Property("Rule", "LD-8")]
    public void a_cleanup_answer_gives_each_change_with_the_life_detail_of_its_number()
    {
        // Arrange
        const string answer = """
            {"cleanedMarkdown": "Clean", "synopsis": "Recap", "topicSuggestions": [], "peopleProposal": [], "moodSuggestions": [],
             "lifeDetailChanges": [
               {"change": "add", "text": " I have a dog. "},
               {"change": "Change", "detail": 2, "text": "I work at Acme."},
               {"change": "remove", "detail": 1}
             ]}
            """;

        // Act
        var output = CleanupOutput.Parse(answer, InPrompt).ShouldNotBeNull();

        // Assert
        output.LifeDetails.ShouldBeOfType<LifeDetailReading.Read>().Changes.ShouldBe(
        [
            new ProposedChange.Add(TextOf("I have a dog.")),
            new ProposedChange.Change("lfd_second", TextOf("I work at Acme.")),
            new ProposedChange.Remove("lfd_first"),
        ]);
    }

    [Test]
    [Property("Rule", "LD-8")]
    public void a_change_that_does_not_fit_is_dropped_and_the_cleanup_keeps_the_rest()
    {
        // Arrange
        var tooLong = new string('a', LifeDetailText.MaxLength + 1);
        var answer = $$"""
            {"cleanedMarkdown": "Clean", "synopsis": "Recap", "lifeDetailChanges": [
               {"change": "add"},
               {"change": "add", "text": "{{tooLong}}"},
               {"change": "change", "detail": 3, "text": "No such number"},
               {"change": "change", "detail": 0, "text": "No such number"},
               {"change": "change", "text": "No number"},
               {"change": "remove", "detail": "1"},
               {"change": "rename", "detail": 1, "text": "Unknown kind"},
               "not an object",
               {"change": "remove", "detail": 2}
             ]}
            """;

        // Act
        var output = CleanupOutput.Parse(answer, InPrompt).ShouldNotBeNull();

        // Assert
        output.CleanedMarkdown.ShouldBe("Clean");
        output.LifeDetails.ShouldBeOfType<LifeDetailReading.Read>().Changes.ShouldBe([new ProposedChange.Remove("lfd_second")]);
    }

    [Test]
    [Property("Rule", "LD-10")]
    public void a_cleanup_answer_with_an_empty_list_of_changes_read_the_life_details_and_proposes_none()
    {
        // Act
        var output = CleanupOutput.Parse("""{"cleanedMarkdown": "Clean", "synopsis": "Recap", "lifeDetailChanges": []}""", InPrompt);

        // Assert
        output.ShouldNotBeNull().CleanedMarkdown.ShouldBe("Clean");
        output.LifeDetails.ShouldBeOfType<LifeDetailReading.Read>().Changes.ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "LD-8")]
    public void a_cleanup_answer_with_no_changes_completes_and_did_not_read_the_life_details()
    {
        // Act
        var output = CleanupOutput.Parse("""{"cleanedMarkdown": "Clean", "synopsis": "Recap"}""", InPrompt);

        // Assert
        output.ShouldNotBeNull().CleanedMarkdown.ShouldBe("Clean");
        output.LifeDetails.ShouldBe(new LifeDetailReading.NotRead(NotAList: false));
    }

    [Test]
    [Property("Rule", "LD-8")]
    [Arguments("""{"cleanedMarkdown": "Clean", "synopsis": "Recap", "lifeDetailChanges": null}""")]
    [Arguments("""{"cleanedMarkdown": "Clean", "synopsis": "Recap", "lifeDetailChanges": {"change": "add", "text": "I have a dog."}}""")]
    [Arguments("""{"cleanedMarkdown": "Clean", "synopsis": "Recap", "lifeDetailChanges": "add I have a dog"}""")]
    [Arguments("""{"cleanedMarkdown": "Clean", "synopsis": "Recap", "lifeDetailChanges": 3}""")]
    public void a_cleanup_answer_with_changes_that_are_not_a_list_completes_did_not_read_the_life_details_and_says_so(string answer)
    {
        // Act
        var output = CleanupOutput.Parse(answer, InPrompt);

        // Assert
        output.ShouldNotBeNull().CleanedMarkdown.ShouldBe("Clean");
        output.LifeDetails.ShouldBe(new LifeDetailReading.NotRead(NotAList: true));
    }

    [Test]
    public void an_answer_gives_at_most_ten_changes()
    {
        // Arrange
        var changes = string.Join(", ", Enumerable.Range(1, 12).Select(n => $$"""{"change": "add", "text": "Fact {{n}}"}"""));

        // Act
        var parsed = LifeDetailAnswer.Parse($$"""{"lifeDetailChanges": [{{changes}}]}""", []);

        // Assert
        parsed.ShouldNotBeNull().Count.ShouldBe(LifeDetailAnswer.MaxChanges);
    }

    [Test]
    [Property("Rule", "LD-5")]
    public void an_update_answer_with_an_empty_list_of_changes_proposes_none()
    {
        // Act & Assert
        LifeDetailAnswer.Parse("""{"lifeDetailChanges": []}""", []).ShouldNotBeNull().ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "LD-5")]
    [Arguments("Not an object at all")]
    [Arguments("{ broken")]
    [Arguments("[1, 2]")]
    [Arguments("{}")]
    [Arguments("""{"lifeDetailChanges": null}""")]
    [Arguments("""{"lifeDetailChanges": {"change": "add", "text": "I have a dog."}}""")]
    [Arguments("""{"lifeDetailChanges": "add I have a dog"}""")]
    public void an_update_answer_with_no_list_of_changes_is_no_answer(string answer)
    {
        // Act & Assert
        LifeDetailAnswer.Parse(answer, []).ShouldBeNull();
    }
}
