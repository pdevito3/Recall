namespace Recall.Server.Domain.LifeDetails.Features;

using System.Diagnostics;
using Databases;
using Databases.Sqlite;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Serilog;

public static class DeleteLifeDetail
{
    /// <summary>
    /// A Cleanup can add a proposal on the Life detail during the delete, so a lost race runs it again. <c>IfVersion</c> is the
    /// version of the Life detail that the caller saw, and it gives 409 when an edit moved it.
    /// </summary>
    public sealed record Command(string Id, uint? IfVersion) : IRequest, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, WalScrub walScrub) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.life_detail_id", request.Id);

            var detail = await dbContext.LifeDetails
                .TagWithOperationCallSite("life_details.delete.load")
                .GetById(request.Id, cancellationToken);
            detail.GuardDelete(request.IfVersion);

            var proposals = await dbContext.LifeDetailProposals
                .TagWithOperationCallSite("life_details.delete.proposals")
                .Where(p => p.TargetId == detail.Id)
                .ToListAsync(cancellationToken);
            dbContext.LifeDetailProposals.RemoveRange(proposals);
            dbContext.LifeDetails.Remove(detail);
            await dbContext.SaveChangesAsync(cancellationToken);

            var scrubbed = await walScrub.TruncateAsync(dbContext.Database.GetConnectionString()!);
            Activity.Current?.SetTag("app.life_detail.wal_scrubbed", scrubbed);
            _logger.Here().Information("Deleted life detail {LifeDetailId} and {ProposalCount} proposals, WAL scrubbed {WalScrubbed}", detail.Id, proposals.Count, scrubbed);
        }
    }
}
