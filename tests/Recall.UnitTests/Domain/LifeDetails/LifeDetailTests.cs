namespace Recall.UnitTests.Domain.LifeDetails;

using System.Reflection;
using Recall.Server.Domain;
using Recall.Server.Domain.LifeDetails;
using Recall.Server.Exceptions;
using Shouldly;

public class LifeDetailTests
{
    private static LifeDetailText TextOf(string words) => LifeDetailText.Of(words, "text");

    [Test]
    [Property("Rule", "LD-2")]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments(null)]
    public void a_life_detail_needs_words(string? words)
    {
        // Act
        var write = () => TextOf(words!);

        // Assert
        write.ShouldThrow<ValidationException>().Property.ShouldBe("text");
    }

    [Test]
    [Property("Rule", "LD-2")]
    public void a_life_detail_holds_500_characters_after_a_trim_and_refuses_501()
    {
        // Arrange
        var fits = "  " + new string('a', LifeDetailText.MaxLength) + "  ";
        var tooLong = new string('a', LifeDetailText.MaxLength + 1);

        // Act
        var text = TextOf(fits);
        var write = () => TextOf(tooLong);

        // Assert
        text.Value.ShouldBe(new string('a', LifeDetailText.MaxLength));
        write.ShouldThrow<ValidationException>().Message.ShouldContain("500");
    }

    [Test]
    [Property("Rule", "LD-2")]
    public void the_words_of_a_proposal_that_a_model_gives_obey_the_same_limit()
    {
        // Act & Assert
        LifeDetailText.TryOf(new string('a', LifeDetailText.MaxLength + 1)).ShouldBeNull();
        LifeDetailText.TryOf("  ").ShouldBeNull();
        LifeDetailText.TryOf(" I work at Mercy. ").ShouldNotBeNull().Value.ShouldBe("I work at Mercy.");
    }

    [Test]
    [Property("Rule", "LD-3")]
    public void a_user_with_100_life_details_cannot_add_one_more_and_the_message_names_the_limit()
    {
        // Act
        var hundredth = LifeDetail.Create("ten_1", "usr_1", TextOf("A fact"), LifeDetail.MaxCount - 1);
        var oneMore = () => LifeDetail.Create("ten_1", "usr_1", TextOf("A fact"), LifeDetail.MaxCount);

        // Assert
        hundredth.Text.ShouldBe("A fact");
        var refusal = oneMore.ShouldThrow<ValidationException>();
        refusal.Property.ShouldBe("text");
        refusal.Message.ShouldBe("You can keep up to 100 life details. Delete one, then add this one.");
    }

    [Test]
    [Property("Rule", "LD-16")]
    [Arguments(typeof(LifeDetail), nameof(LifeDetail.Text))]
    [Arguments(typeof(LifeDetailProposal), nameof(LifeDetailProposal.Text))]
    public void the_words_of_a_life_detail_and_of_a_proposal_are_sensitive_in_the_audit_log(Type type, string property)
    {
        // Act & Assert
        type.GetProperty(property)!.GetCustomAttribute<SensitiveAttribute>().ShouldNotBeNull();
    }
}
