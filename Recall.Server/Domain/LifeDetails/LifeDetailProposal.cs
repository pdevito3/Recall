namespace Recall.Server.Domain.LifeDetails;

using System.Diagnostics;
using Exceptions;

/// <summary>
/// A change to the Life details that AI proposes. It waits for the User: an accept applies it and a reject drops it, and
/// either one deletes it (LD-11).
/// </summary>
public class LifeDetailProposal : BaseEntity, ITenantable, IJournalOwned
{
    public const string IdPrefix = "lfdp";

    private const string TextField = "text";

    [NotSensitive] public string TenantId { get; private set; } = default!;

    [NotSensitive] public string UserId { get; private set; } = default!;

    public LifeDetailProposalKind Kind { get; private set; }

    /// <summary>The Life detail that a <see cref="ProposedChange.Change"/> or a <see cref="ProposedChange.Remove"/> is about.</summary>
    public string? TargetId { get; private set; }

    [Sensitive] public string? Text { get; private set; }

    /// <summary>The Session that the Cleanup read, or null for an update on the Life details page.</summary>
    public string? SourceSessionId { get; private set; }

    public ProposedChange Change => Kind switch
    {
        LifeDetailProposalKind.Add => new ProposedChange.Add(LifeDetailText.Stored(Text!)),
        LifeDetailProposalKind.Change => new ProposedChange.Change(TargetId!, LifeDetailText.Stored(Text!)),
        LifeDetailProposalKind.Remove => new ProposedChange.Remove(TargetId!),
        _ => throw new UnreachableException(),
    };

    public static LifeDetailProposal Create(string tenantId, string userId, ProposedChange change, string? sourceSessionId)
    {
        var (targetId, text) = change switch
        {
            ProposedChange.Add add => (null, add.Text.Value),
            ProposedChange.Change edit => (edit.TargetId, edit.Text.Value),
            ProposedChange.Remove remove => (remove.TargetId, (string?)null),
            _ => throw new UnreachableException(),
        };
        return new LifeDetailProposal
        {
            TenantId = tenantId,
            UserId = userId,
            Kind = change.Kind,
            TargetId = targetId,
            Text = text,
            SourceSessionId = sourceSessionId,
        };
    }

    /// <summary>
    /// LD-11 and LD-13: applies the proposal, with the words that the User edited, if any. <paramref name="target"/> is the
    /// Life detail of <see cref="TargetId"/>, and <paramref name="heldCount"/> is the count of Life details that the User
    /// keeps now. The caller saves the result and deletes this proposal in the same save.
    /// </summary>
    public Acceptance Accept(string? editedText, LifeDetail? target, int heldCount)
    {
        if (target?.Id != TargetId)
            throw new ArgumentException("Give the Life detail that the proposal targets.", nameof(target));

        return (Change, editedText) switch
        {
            (ProposedChange.Remove, not null) => throw new ValidationException(TextField, "A proposal to remove a life detail has no words to edit."),
            (ProposedChange.Remove, null) => new Acceptance.Removed(target!),
            (ProposedChange.Add add, _) => new Acceptance.Added(
                LifeDetail.Create(TenantId, UserId, Edited(add.Text, editedText), heldCount)),
            (ProposedChange.Change edit, _) => Changed(target!, Edited(edit.Text, editedText)),
            _ => throw new UnreachableException(),
        };
    }

    private static Acceptance.Changed Changed(LifeDetail target, LifeDetailText text)
    {
        target.Take(text);
        return new Acceptance.Changed(target);
    }

    private static LifeDetailText Edited(LifeDetailText proposed, string? editedText)
        => editedText is null ? proposed : LifeDetailText.Of(editedText, TextField);

    protected LifeDetailProposal() : base(IdPrefix) { }
}

/// <summary>What an accept did to the Life details. The handler adds an added one and deletes a removed one.</summary>
public abstract record Acceptance
{
    private Acceptance(LifeDetail detail) => Detail = detail;

    public LifeDetail Detail { get; }

    public sealed record Added(LifeDetail Detail) : Acceptance(Detail);

    public sealed record Changed(LifeDetail Detail) : Acceptance(Detail);

    public sealed record Removed(LifeDetail Detail) : Acceptance(Detail);
}
