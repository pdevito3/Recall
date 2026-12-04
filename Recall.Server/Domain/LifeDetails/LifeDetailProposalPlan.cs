namespace Recall.Server.Domain.LifeDetails;

using System.Diagnostics;

public sealed record LifeDetailProposalPlan(IReadOnlyList<LifeDetailProposal> Replaced, IReadOnlyList<ProposedChange> Proposed)
{
    public static LifeDetailProposalPlan Of(
        string? sourceSessionId,
        IReadOnlyCollection<LifeDetail> details,
        IReadOnlyCollection<LifeDetailProposal> open,
        IEnumerable<ProposedChange> answer)
    {
        IReadOnlyList<LifeDetailProposal> replaced = sourceSessionId is null ? [] : open.Where(p => p.SourceSessionId == sourceSessionId).ToList();
        var kept = open.Except(replaced).Select(p => p.Change).ToList();
        var openAdds = kept.OfType<ProposedChange.Add>().ToList();
        var textOf = details.ToDictionary(d => d.Id, d => d.Text, StringComparer.Ordinal);
        var targeted = new HashSet<string>(StringComparer.Ordinal);
        var proposed = new List<ProposedChange>();

        bool IsKnown(LifeDetailText text)
            => details.Any(d => text.IsSameFactAs(d.Text))
               || openAdds.Concat(proposed.OfType<ProposedChange.Add>()).Any(add => text.IsSameFactAs(add.Text.Value));

        bool IsOpen(ProposedChange change)
            => kept.Any(other => (change, other) switch
            {
                (ProposedChange.Change edit, ProposedChange.Change open) => edit.TargetId == open.TargetId && edit.Text.IsSameFactAs(open.Text.Value),
                (ProposedChange.Remove remove, ProposedChange.Remove open) => remove.TargetId == open.TargetId,
                _ => false,
            });

        foreach (var change in answer)
        {
            var isNew = change switch
            {
                ProposedChange.Add add => !IsKnown(add.Text),
                ProposedChange.Change edit => textOf.TryGetValue(edit.TargetId, out var now) && !edit.Text.IsSameFactAs(now) && !IsOpen(edit) && targeted.Add(edit.TargetId),
                ProposedChange.Remove remove => textOf.ContainsKey(remove.TargetId) && !IsOpen(remove) && targeted.Add(remove.TargetId),
                _ => throw new UnreachableException(),
            };
            if (isNew)
                proposed.Add(change);
        }

        return new LifeDetailProposalPlan(replaced, proposed);
    }
}
