namespace Recall.Server.Domain.LifeDetails.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Serilog;

public static class AcceptLifeDetailProposal
{
    public sealed record Command(string Id, LifeDetailProposalAcceptDto Dto) : IRequest, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.life_detail_proposal_id", request.Id);

            // The find gives 404 to each caller who does not own the proposal, and names the User whose lock the accept takes.
            var found = await dbContext.LifeDetailProposals
                .TagWithOperationCallSite("life_details.accept.find")
                .AsNoTracking()
                .GetById(request.Id, cancellationToken);

            // An accept of an Add counts the Life details of the User (LD-3), so it takes the lock of each add.
            var acceptance = await RootLock.LifeDetails.RunExclusiveAsync(dbContext, found.UserId, async ct =>
            {
                var proposal = await dbContext.LifeDetailProposals
                    .TagWithOperationCallSite("life_details.accept.load")
                    .GetById(request.Id, ct);
                var target = proposal.TargetId is null
                    ? null
                    : await dbContext.LifeDetails
                        .TagWithOperationCallSite("life_details.accept.target")
                        .GetById(proposal.TargetId, ct);
                var held = await dbContext.LifeDetails
                    .TagWithOperationCallSite("life_details.accept.count")
                    .CountAsync(ct);

                var accepted = proposal.Accept(request.Dto.Text, target, held);
                switch (accepted)
                {
                    case Acceptance.Added added:
                        await dbContext.LifeDetails.AddAsync(added.Detail, ct);
                        break;
                    case Acceptance.Removed removed:
                        // LD-12: each other proposal about the fact goes with it.
                        dbContext.LifeDetailProposals.RemoveRange(await dbContext.LifeDetailProposals
                            .TagWithOperationCallSite("life_details.accept.target_proposals")
                            .Where(p => p.TargetId == removed.Detail.Id && p.Id != proposal.Id)
                            .ToListAsync(ct));
                        dbContext.LifeDetails.Remove(removed.Detail);
                        break;
                }

                dbContext.LifeDetailProposals.Remove(proposal);
                await dbContext.SaveChangesAsync(ct);
                return accepted;
            }, cancellationToken);

            Activity.Current?.SetTag("app.life_detail_id", acceptance.Detail.Id);
            Activity.Current?.SetTag("app.life_detail_proposal.kind", acceptance.GetType().Name);
            _logger.Here().Information("Accepted life detail proposal {LifeDetailProposalId}: {Acceptance} life detail {LifeDetailId}", request.Id, acceptance.GetType().Name, acceptance.Detail.Id);
        }
    }
}
