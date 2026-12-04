namespace Recall.Server.Domain.Summaries.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Resources;
using Serilog;

/// <summary>Removes the Summary of a period that has no sources now, because such a period has no Summary.</summary>
public static class RemoveSummaryWithNoSources
{
    public sealed record Command(PeriodKey Key) : IRequest, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            var summary = await dbContext.Summaries
                .TagWithOperationCallSite("summaries.remove.load")
                .FindAsync(request.Key, cancellationToken);
            if (summary is null)
                return;

            Activity.Current?.SetTag("app.summary_id", summary.Id);
            dbContext.Summaries.Remove(summary);
            await dbContext.SaveChangesAsync(cancellationToken);
            _logger.Here().Information("Removed summary {SummaryId}, because its period has no sources", summary.Id);
        }
    }
}
