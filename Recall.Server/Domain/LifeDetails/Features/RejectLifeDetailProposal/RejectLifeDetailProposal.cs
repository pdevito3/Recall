namespace Recall.Server.Domain.LifeDetails.Features;

using System.Diagnostics;
using Databases;
using Databases.Sqlite;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Serilog;

public static class RejectLifeDetailProposal
{
    public sealed record Command(string Id) : IRequest, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, WalScrub walScrub) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.life_detail_proposal_id", request.Id);

            var proposal = await dbContext.LifeDetailProposals
                .TagWithOperationCallSite("life_details.reject.load")
                .GetById(request.Id, cancellationToken);
            dbContext.LifeDetailProposals.Remove(proposal);
            await dbContext.SaveChangesAsync(cancellationToken);

            var scrubbed = await walScrub.TruncateAsync(dbContext.Database.GetConnectionString()!);
            Activity.Current?.SetTag("app.life_detail_proposal.wal_scrubbed", scrubbed);
            _logger.Here().Information("Rejected life detail proposal {LifeDetailProposalId}, WAL scrubbed {WalScrubbed}", proposal.Id, scrubbed);
        }
    }
}
