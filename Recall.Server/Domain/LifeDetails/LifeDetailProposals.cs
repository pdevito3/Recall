namespace Recall.Server.Domain.LifeDetails;

using Databases;
using Microsoft.EntityFrameworkCore;

public static class LifeDetailProposals
{
    /// <summary>Removes the replaced proposals and adds the new ones to the context. The caller saves them.</summary>
    public static async Task<IReadOnlyList<LifeDetailProposal>> StageAsync(
        AppDbContext dbContext,
        JournalOwner owner,
        string? sourceSessionId,
        IReadOnlyList<ProposedChange> answer,
        CancellationToken cancellationToken)
    {
        var details = await dbContext.LifeDetails
            .TagWithOperationCallSite("life_details.propose.details")
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var open = await dbContext.LifeDetailProposals
            .TagWithOperationCallSite("life_details.propose.open")
            .ToListAsync(cancellationToken);

        var plan = LifeDetailProposalPlan.Of(sourceSessionId, details, open, answer);
        var added = plan.Proposed.Select(change => LifeDetailProposal.Create(owner.TenantId, owner.UserId, change, sourceSessionId)).ToList();
        dbContext.LifeDetailProposals.RemoveRange(plan.Replaced);
        await dbContext.LifeDetailProposals.AddRangeAsync(added, cancellationToken);
        return added;
    }
}
