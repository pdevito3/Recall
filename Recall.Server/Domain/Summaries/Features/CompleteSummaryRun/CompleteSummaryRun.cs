namespace Recall.Server.Domain.Summaries.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Resources;
using Serilog;

/// <summary>Stores the words of a run. A run that is no longer current stores nothing.</summary>
public static class CompleteSummaryRun
{
    public sealed record Command(string SummaryId, string RunId, [property: Sensitive] string Content, SourceState Sources) : IRequest<bool>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext, TimeProvider timeProvider) : IRequestHandler<Command, bool>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<bool> Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.summary_id", request.SummaryId);
            var summary = await dbContext.Summaries
                .TagWithOperationCallSite("summaries.complete_run.load")
                .FindByIdAsync(request.SummaryId, cancellationToken);
            if (summary is null || !summary.Complete(request.RunId, request.Content, request.Sources, timeProvider.GetUtcNow()))
                return false;

            await dbContext.SaveChangesAsync(cancellationToken);
            SummaryMetrics.CountEnd(SummaryMetrics.Completed);
            _logger.Here().Information("Summary run {SummaryRunId} of summary {SummaryId} is ready from {SummarySourceCount} sources", request.RunId, summary.Id, request.Sources.Count);
            return true;
        }
    }
}
