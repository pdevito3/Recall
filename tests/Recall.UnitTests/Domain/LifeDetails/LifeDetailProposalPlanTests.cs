namespace Recall.UnitTests.Domain.LifeDetails;

using Recall.Server.Domain.LifeDetails;
using Shouldly;

public class LifeDetailProposalPlanTests
{
    private const string Session = "ses_1";
    private const string OtherSession = "ses_2";

    private static LifeDetailText TextOf(string words) => LifeDetailText.Of(words, "text");

    private static LifeDetail DetailOf(string words) => LifeDetail.Create("ten_1", "usr_1", TextOf(words), 0);

    private static LifeDetailProposal Open(ProposedChange change, string? source) => LifeDetailProposal.Create("ten_1", "usr_1", change, source);

    [Test]
    [Property("Rule", "LD-10")]
    public void a_new_cleanup_replaces_each_open_proposal_of_its_session_and_keeps_the_others()
    {
        // Arrange
        var work = DetailOf("I work at Mercy.");
        var ofThisSession = Open(new ProposedChange.Remove(work.Id), Session);
        var ofAnotherSession = Open(new ProposedChange.Add(TextOf("I live in Ohio.")), OtherSession);
        var ofAnUpdate = Open(new ProposedChange.Add(TextOf("I run on Sundays.")), null);

        // Act
        var plan = LifeDetailProposalPlan.Of(Session, [work], [ofThisSession, ofAnotherSession, ofAnUpdate], []);

        // Assert
        plan.Replaced.ShouldBe([ofThisSession]);
        plan.Proposed.ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "LD-10")]
    public void an_update_replaces_no_open_proposal()
    {
        // Arrange
        var ofAnUpdate = Open(new ProposedChange.Add(TextOf("I run on Sundays.")), null);

        // Act
        var plan = LifeDetailProposalPlan.Of(null, [], [ofAnUpdate], [new ProposedChange.Add(TextOf("I live in Ohio."))]);

        // Assert
        plan.Replaced.ShouldBeEmpty();
        plan.Proposed.ShouldBe([new ProposedChange.Add(TextOf("I live in Ohio."))]);
    }

    [Test]
    [Property("Rule", "LD-9")]
    [Arguments("I work at Mercy.")]
    [Arguments("  i WORK at mercy.  ")]
    public void an_add_of_a_fact_that_is_a_life_detail_is_dropped_in_any_case_and_with_spaces_at_the_ends(string words)
    {
        // Arrange
        var work = DetailOf("I work at Mercy.");

        // Act
        var plan = LifeDetailProposalPlan.Of(Session, [work], [], [new ProposedChange.Add(TextOf(words))]);

        // Assert
        plan.Proposed.ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "LD-9")]
    public void an_add_of_a_fact_that_an_open_add_holds_is_dropped_also_an_add_twice_in_one_answer()
    {
        // Arrange
        var openAdd = Open(new ProposedChange.Add(TextOf("I live in Ohio.")), OtherSession);

        // Act
        var plan = LifeDetailProposalPlan.Of(Session, [], [openAdd],
        [
            new ProposedChange.Add(TextOf("I LIVE IN OHIO.")),
            new ProposedChange.Add(TextOf("I have a dog.")),
            new ProposedChange.Add(TextOf("i have a dog.")),
        ]);

        // Assert
        plan.Proposed.ShouldBe([new ProposedChange.Add(TextOf("I have a dog."))]);
    }

    [Test]
    [Property("Rule", "LD-9")]
    [Property("Rule", "LD-10")]
    public void the_open_add_of_the_same_session_is_replaced_so_the_new_reading_proposes_it_again()
    {
        // Arrange
        var openAdd = Open(new ProposedChange.Add(TextOf("I live in Ohio.")), Session);

        // Act
        var plan = LifeDetailProposalPlan.Of(Session, [], [openAdd], [new ProposedChange.Add(TextOf("I live in Ohio."))]);

        // Assert
        plan.Replaced.ShouldBe([openAdd]);
        plan.Proposed.ShouldBe([new ProposedChange.Add(TextOf("I live in Ohio."))]);
    }

    [Test]
    [Property("Rule", "LD-9")]
    public void one_answer_makes_at_most_one_proposal_on_a_target()
    {
        // Arrange
        var work = DetailOf("I work at Mercy.");

        // Act
        var plan = LifeDetailProposalPlan.Of(Session, [work], [],
        [
            new ProposedChange.Change(work.Id, TextOf("I work at Acme.")),
            new ProposedChange.Remove(work.Id),
            new ProposedChange.Change(work.Id, TextOf("I work at Initech.")),
        ]);

        // Assert
        plan.Proposed.ShouldBe([new ProposedChange.Change(work.Id, TextOf("I work at Acme."))]);
    }

    [Test]
    [Property("Rule", "LD-9")]
    public void a_change_to_the_words_that_the_target_already_has_is_dropped_and_leaves_the_target_free()
    {
        // Arrange
        var work = DetailOf("I work at Mercy.");

        // Act
        var plan = LifeDetailProposalPlan.Of(Session, [work], [],
        [
            new ProposedChange.Change(work.Id, TextOf(" i work at MERCY. ")),
            new ProposedChange.Remove(work.Id),
        ]);

        // Assert
        plan.Proposed.ShouldBe([new ProposedChange.Remove(work.Id)]);
    }

    [Test]
    [Property("Rule", "LD-9")]
    public void a_target_with_an_open_proposal_of_another_source_can_get_a_proposal()
    {
        // Arrange
        var work = DetailOf("I work at Mercy.");
        var fromAnUpdate = Open(new ProposedChange.Remove(work.Id), null);

        // Act
        var plan = LifeDetailProposalPlan.Of(Session, [work], [fromAnUpdate], [new ProposedChange.Change(work.Id, TextOf("I work at Acme."))]);

        // Assert
        plan.Proposed.ShouldBe([new ProposedChange.Change(work.Id, TextOf("I work at Acme."))]);
    }

    [Test]
    [Property("Rule", "LD-9")]
    public void a_change_or_a_remove_that_an_open_proposal_already_makes_on_its_target_is_dropped()
    {
        // Arrange
        var work = DetailOf("I work at Mercy.");
        var home = DetailOf("I live in Ohio.");
        LifeDetailProposal[] open =
        [
            Open(new ProposedChange.Change(work.Id, TextOf("I work at Acme.")), null),
            Open(new ProposedChange.Remove(home.Id), OtherSession),
        ];

        // Act
        var plan = LifeDetailProposalPlan.Of(null, [work, home], open,
        [
            new ProposedChange.Change(work.Id, TextOf(" i work at ACME. ")),
            new ProposedChange.Remove(home.Id),
        ]);

        // Assert
        plan.Proposed.ShouldBeEmpty();
    }

    [Test]
    [Property("Rule", "LD-9")]
    public void a_change_with_other_words_than_the_open_change_of_its_target_is_proposed()
    {
        // Arrange
        var work = DetailOf("I work at Mercy.");
        var open = Open(new ProposedChange.Change(work.Id, TextOf("I work at Acme.")), null);

        // Act
        var plan = LifeDetailProposalPlan.Of(null, [work], [open], [new ProposedChange.Change(work.Id, TextOf("I work at Initech."))]);

        // Assert
        plan.Proposed.ShouldBe([new ProposedChange.Change(work.Id, TextOf("I work at Initech."))]);
    }

    [Test]
    public void a_change_of_a_target_that_is_gone_is_dropped()
    {
        // Arrange
        var deleted = DetailOf("I work at Mercy.");

        // Act
        var plan = LifeDetailProposalPlan.Of(Session, [], [], [new ProposedChange.Change(deleted.Id, TextOf("I work at Acme.")), new ProposedChange.Remove(deleted.Id)]);

        // Assert
        plan.Proposed.ShouldBeEmpty();
    }
}
