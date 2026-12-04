namespace Recall.Server.Domain.LifeDetails;

public enum LifeDetailProposalKind
{
    Add = 0,
    Change = 1,
    Remove = 2,
}

public abstract record ProposedChange
{
    private ProposedChange() { }

    public abstract LifeDetailProposalKind Kind { get; }

    public sealed record Add(LifeDetailText Text) : ProposedChange
    {
        public override LifeDetailProposalKind Kind => LifeDetailProposalKind.Add;
    }

    public sealed record Change(string TargetId, LifeDetailText Text) : ProposedChange
    {
        public override LifeDetailProposalKind Kind => LifeDetailProposalKind.Change;
    }

    public sealed record Remove(string TargetId) : ProposedChange
    {
        public override LifeDetailProposalKind Kind => LifeDetailProposalKind.Remove;
    }
}
