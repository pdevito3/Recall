namespace Recall.Server.Domain.LifeDetails;

public enum LifeDetailProposalKind
{
    Add = 0,
    Change = 1,
    Remove = 2,
}

/// <summary>
/// The change of a Life detail proposal. Each kind holds only what it needs, so a <see cref="Remove"/> has no words and
/// an <see cref="Add"/> has no target. The private constructor closes the set.
/// </summary>
public abstract record ProposedChange
{
    private ProposedChange() { }

    public abstract LifeDetailProposalKind Kind { get; }

    /// <summary>A new fact. An accept creates a Life detail.</summary>
    public sealed record Add(LifeDetailText Text) : ProposedChange
    {
        public override LifeDetailProposalKind Kind => LifeDetailProposalKind.Add;
    }

    /// <summary>New words for the target. An accept replaces its text.</summary>
    public sealed record Change(string TargetId, LifeDetailText Text) : ProposedChange
    {
        public override LifeDetailProposalKind Kind => LifeDetailProposalKind.Change;
    }

    /// <summary>A fact that is no longer true. An accept deletes the target.</summary>
    public sealed record Remove(string TargetId) : ProposedChange
    {
        public override LifeDetailProposalKind Kind => LifeDetailProposalKind.Remove;
    }
}
