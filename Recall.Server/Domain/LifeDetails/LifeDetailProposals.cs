namespace Recall.Server.Domain.LifeDetails;

using Databases;
using Microsoft.EntityFrameworkCore;

/// <summary>The shell of <see cref="LifeDetailProposalPlan"/>: it reads the rows of the owner and gives the plan to the context.</summary>
public static class LifeDetailProposals
{
    /// <summary>
    /// Removes each open proposal that the answer replaces and adds each new one. The caller saves, so the proposals change
    /// in the save of the Cleanup or of the update. It returns the added proposals.
    /// </summary>
    public static async Task<IReadOnlyList<LifeDetailProposal>> StoreAsync(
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
