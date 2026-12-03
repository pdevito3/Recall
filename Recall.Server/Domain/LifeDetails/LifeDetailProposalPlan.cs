namespace Recall.Server.Domain.LifeDetails;

using System.Diagnostics;

/// <summary>
/// What an answer of a model does to the open proposals of a User: the proposals that it replaces (LD-10), and the
/// changes that become new proposals because they are not already true (LD-9). It reads no database, so a test calls it
/// with the rows that it makes.
/// </summary>
public sealed record LifeDetailProposalPlan(IReadOnlyList<LifeDetailProposal> Replaced, IReadOnlyList<ProposedChange> Proposed)
{
    /// <param name="sourceSessionId">The Session that a Cleanup read, or null for an update on the Life details page.</param>
    /// <param name="details">Each Life detail of the User now.</param>
    /// <param name="open">Each open proposal of the User now.</param>
    /// <param name="answer">The changes of the answer, in its order. A target that is gone drops its change.</param>
    public static LifeDetailProposalPlan Of(
        string? sourceSessionId,
        IReadOnlyCollection<LifeDetail> details,
        IReadOnlyCollection<LifeDetailProposal> open,
        IEnumerable<ProposedChange> answer)
    {
        IReadOnlyList<LifeDetailProposal> replaced = sourceSessionId is null ? [] : open.Where(p => p.SourceSessionId == sourceSessionId).ToList();
        var openAdds = open.Except(replaced).Select(p => p.Change).OfType<ProposedChange.Add>().ToList();
        var textOf = details.ToDictionary(d => d.Id, d => d.Text, StringComparer.Ordinal);
        var targeted = new HashSet<string>(StringComparer.Ordinal);
        var proposed = new List<ProposedChange>();

        bool IsKnown(LifeDetailText text)
            => details.Any(d => text.IsSameFactAs(d.Text))
               || openAdds.Concat(proposed.OfType<ProposedChange.Add>()).Any(add => text.IsSameFactAs(add.Text.Value));

        foreach (var change in answer)
        {
            var isNew = change switch
            {
                ProposedChange.Add add => !IsKnown(add.Text),
                ProposedChange.Change edit => textOf.TryGetValue(edit.TargetId, out var now) && !edit.Text.IsSameFactAs(now) && targeted.Add(edit.TargetId),
                ProposedChange.Remove remove => textOf.ContainsKey(remove.TargetId) && targeted.Add(remove.TargetId),
                _ => throw new UnreachableException(),
            };
            if (isNew)
                proposed.Add(change);
        }

        return new LifeDetailProposalPlan(replaced, proposed);
    }
}
