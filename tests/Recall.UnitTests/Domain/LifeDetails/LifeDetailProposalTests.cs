namespace Recall.UnitTests.Domain.LifeDetails;

using Recall.Server.Domain.LifeDetails;
using Recall.Server.Exceptions;
using Shouldly;

public class LifeDetailProposalTests
{
    private static LifeDetailText TextOf(string words) => LifeDetailText.Of(words, "text");

    private static LifeDetail DetailOf(string words) => LifeDetail.Create("ten_1", "usr_1", TextOf(words), 0);

    private static LifeDetailProposal ProposalOf(ProposedChange change) => LifeDetailProposal.Create("ten_1", "usr_1", change, "ses_1");

    [Test]
    public void each_kind_holds_only_what_it_needs()
    {
        // Arrange
        var target = DetailOf("I work at Mercy.");

        // Act
        var add = ProposalOf(new ProposedChange.Add(TextOf("I live in Ohio.")));
        var change = ProposalOf(new ProposedChange.Change(target.Id, TextOf("I work at Acme.")));
        var remove = ProposalOf(new ProposedChange.Remove(target.Id));

        // Assert
        (add.Kind, add.TargetId, add.Text).ShouldBe((LifeDetailProposalKind.Add, null, "I live in Ohio."));
        (change.Kind, change.TargetId, change.Text).ShouldBe((LifeDetailProposalKind.Change, target.Id, "I work at Acme."));
        (remove.Kind, remove.TargetId, remove.Text).ShouldBe((LifeDetailProposalKind.Remove, target.Id, null));
        remove.Change.ShouldBe(new ProposedChange.Remove(target.Id));
    }

    [Test]
    [Property("Rule", "LD-11")]
    public void an_accept_of_an_add_makes_a_life_detail_of_its_words()
    {
        // Arrange
        var proposal = ProposalOf(new ProposedChange.Add(TextOf("I live in Ohio.")));

        // Act
        var accepted = proposal.Accept(null, null, 3);

        // Assert
        var added = accepted.ShouldBeOfType<Acceptance.Added>().Detail;
        (added.TenantId, added.UserId, added.Text).ShouldBe(("ten_1", "usr_1", "I live in Ohio."));
    }

    [Test]
    [Property("Rule", "LD-11")]
    public void an_accept_of_a_change_replaces_the_words_of_the_target_and_an_accept_of_a_remove_names_it()
    {
        // Arrange
        var target = DetailOf("I work at Mercy.");
        var change = ProposalOf(new ProposedChange.Change(target.Id, TextOf("I work at Acme.")));
        var remove = ProposalOf(new ProposedChange.Remove(target.Id));

        // Act
        var changed = change.Accept(null, target, 1);
        var removed = remove.Accept(null, target, 1);

        // Assert
        changed.ShouldBeOfType<Acceptance.Changed>().Detail.ShouldBeSameAs(target);
        target.Text.ShouldBe("I work at Acme.");
        removed.ShouldBeOfType<Acceptance.Removed>().Detail.ShouldBeSameAs(target);
    }

    [Test]
    [Property("Rule", "LD-13")]
    public void the_user_can_edit_the_words_of_an_add_or_a_change_before_the_accept()
    {
        // Arrange
        var target = DetailOf("I work at Mercy.");
        var add = ProposalOf(new ProposedChange.Add(TextOf("I live in Ohio.")));
        var change = ProposalOf(new ProposedChange.Change(target.Id, TextOf("I work at Acme.")));

        // Act
        var added = add.Accept(" I live in Columbus, Ohio. ", null, 1);
        change.Accept("I work at Acme Labs.", target, 1);

        // Assert
        added.Detail.Text.ShouldBe("I live in Columbus, Ohio.");
        target.Text.ShouldBe("I work at Acme Labs.");
    }

    [Test]
    [Property("Rule", "LD-13")]
    public void a_remove_has_no_words_to_edit()
    {
        // Arrange
        var target = DetailOf("I work at Mercy.");
        var remove = ProposalOf(new ProposedChange.Remove(target.Id));

        // Act
        var accept = () => remove.Accept("New words", target, 1);

        // Assert
        accept.ShouldThrow<ValidationException>().Property.ShouldBe("text");
        target.Text.ShouldBe("I work at Mercy.");
    }

    [Test]
    [Property("Rule", "LD-2")]
    public void edited_words_obey_the_limit_of_a_life_detail()
    {
        // Arrange
        var add = ProposalOf(new ProposedChange.Add(TextOf("I live in Ohio.")));

        // Act
        var accept = () => add.Accept(new string('a', LifeDetailText.MaxLength + 1), null, 1);

        // Assert
        accept.ShouldThrow<ValidationException>().Property.ShouldBe("text");
    }

    [Test]
    [Property("Rule", "LD-3")]
    public void an_accept_of_an_add_past_the_limit_is_refused()
    {
        // Arrange
        var add = ProposalOf(new ProposedChange.Add(TextOf("I live in Ohio.")));

        // Act
        var accept = () => add.Accept(null, null, LifeDetail.MaxCount);

        // Assert
        accept.ShouldThrow<ValidationException>().Message.ShouldBe(LifeDetail.TooManyMessage);
    }

    [Test]
    public void an_accept_needs_the_target_that_the_proposal_names()
    {
        // Arrange
        var target = DetailOf("I work at Mercy.");
        var other = DetailOf("I live in Ohio.");
        var change = ProposalOf(new ProposedChange.Change(target.Id, TextOf("I work at Acme.")));

        // Act
        var accept = () => change.Accept(null, other, 1);

        // Assert
        accept.ShouldThrow<ArgumentException>();
        other.Text.ShouldBe("I live in Ohio.");
    }

    [Test]
    public void each_kind_of_the_closed_types_is_nested_in_its_base()
    {
        // Act & Assert
        foreach (var type in typeof(ProposedChange).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(ProposedChange)) || t.IsSubclassOf(typeof(Acceptance))))
            type.DeclaringType.ShouldBeOneOf(typeof(ProposedChange), typeof(Acceptance));
    }
}
