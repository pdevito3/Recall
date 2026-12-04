namespace Recall.Server.Domain.LifeDetails.Features;

using Databases;
using Dtos;
using Mappings;
using MediatR;
using Microsoft.EntityFrameworkCore;

public static class GetLifeDetails
{
    public sealed record Query : IRequest<LifeDetailsDto>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, LifeDetailsDto>
    {
        public async Task<LifeDetailsDto> Handle(Query request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalOwner();

            var details = await LifeDetailReads.DetailsAsync(dbContext, "life_details.list", cancellationToken);
            var proposals = await dbContext.LifeDetailProposals
                .TagWithOperationCallSite("life_details.list.proposals")
                .AsNoTracking()
                .OrderBy(p => p.Id)
                .ToListAsync(cancellationToken);
            return new LifeDetailsDto
            {
                Details = details.Select(d => d.ToLifeDetailDto()).ToList(),
                Proposals = await LifeDetailReads.ProposalDtosAsync(dbContext, proposals, cancellationToken),
            };
        }
    }
}
