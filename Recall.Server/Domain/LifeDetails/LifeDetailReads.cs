namespace Recall.Server.Domain.LifeDetails;

using Databases;
using Dtos;
using Microsoft.EntityFrameworkCore;
using Sessions;

/// <summary>The reads that the Life details page and the answers of its commands share.</summary>
public static class LifeDetailReads
{
    /// <summary>Each Life detail of the owner, oldest first. The prompts number them in this order.</summary>
    public static Task<List<LifeDetail>> DetailsAsync(AppDbContext dbContext, string operationName, CancellationToken cancellationToken)
        => dbContext.LifeDetails
            .TagWithOperationCallSite(operationName)
            .AsNoTracking()
            .OrderBy(d => d.Id)
            .ToListAsync(cancellationToken);

    /// <summary>The DTOs of the proposals, with the words of each target and the Journaling day of each source.</summary>
    public static async Task<List<LifeDetailProposalDto>> ProposalDtosAsync(
        AppDbContext dbContext, IReadOnlyList<LifeDetailProposal> proposals, CancellationToken cancellationToken)
    {
        var targetIds = proposals.Select(p => p.TargetId).OfType<string>().Distinct().ToList();
        var sessionIds = proposals.Select(p => p.SourceSessionId).OfType<string>().Distinct().ToList();
        var targets = await dbContext.LifeDetails
            .TagWithOperationCallSite("life_details.proposals.targets")
            .AsNoTracking()
            .Where(d => targetIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.Text, cancellationToken);
        var days = (await dbContext.Sessions
                .TagWithOperationCallSite("life_details.proposals.sources")
                .AsNoTracking()
                .Where(s => sessionIds.Contains(s.Id))
                .Select(s => new { s.Id, s.StartedAt, s.TimeZone })
                .ToListAsync(cancellationToken))
            .ToDictionary(s => s.Id, s => Session.JournalingDayOf(s.StartedAt, s.TimeZone));

        return proposals.Select(p => new LifeDetailProposalDto
        {
            Id = p.Id,
            Kind = p.Kind.ToString(),
            TargetId = p.TargetId,
            TargetText = p.TargetId is { } target ? targets.GetValueOrDefault(target) : null,
            Text = p.Text,
            SourceSessionId = p.SourceSessionId,
            SourceJournalingDay = p.SourceSessionId is { } source && days.TryGetValue(source, out var day) ? day : null,
        }).ToList();
    }
}
