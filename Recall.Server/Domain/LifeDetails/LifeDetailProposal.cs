namespace Recall.Server.Domain.LifeDetails;

using System.Diagnostics;
using Exceptions;

public class LifeDetailProposal : BaseEntity, ITenantable, IJournalOwned
{
    public const string IdPrefix = "lfdp";

    private const string TextField = "text";

    [NotSensitive] public string TenantId { get; private set; } = default!;

    [NotSensitive] public string UserId { get; private set; } = default!;

    public LifeDetailProposalKind Kind { get; private set; }

    public string? TargetId { get; private set; }

    [Sensitive] public string? Text { get; private set; }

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
        target.ApplyAcceptedChange(text);
        return new Acceptance.Changed(target);
    }

    private static LifeDetailText Edited(LifeDetailText proposed, string? editedText)
        => editedText is null ? proposed : LifeDetailText.Of(editedText, TextField);

    protected LifeDetailProposal() : base(IdPrefix) { }
}

public abstract record Acceptance
{
    private Acceptance(LifeDetail detail) => Detail = detail;

    public LifeDetail Detail { get; }

    public sealed record Added(LifeDetail Detail) : Acceptance(Detail);

    public sealed record Changed(LifeDetail Detail) : Acceptance(Detail);

    public sealed record Removed(LifeDetail Detail) : Acceptance(Detail);
}
