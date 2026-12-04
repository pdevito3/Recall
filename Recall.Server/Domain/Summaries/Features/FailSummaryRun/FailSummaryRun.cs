namespace Recall.Server.Domain.Summaries.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Resources;
using Serilog;

/// <summary>Ends a run with no words. A run that is no longer current changes nothing.</summary>
public static class FailSummaryRun
{
    public sealed record Command(string SummaryId, string RunId, SummaryFailure Failure) : IRequest, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.summary_id", request.SummaryId);
            var summary = await dbContext.Summaries
                .TagWithOperationCallSite("summaries.fail_run.load")
                .FindByIdAsync(request.SummaryId, cancellationToken);
            if (summary is null || !summary.Fail(request.RunId, request.Failure))
                return;

            await dbContext.SaveChangesAsync(cancellationToken);
            SummaryMetrics.CountEnd(request.Failure.ToString());
            _logger.Here().Warning("Summary run {SummaryRunId} of summary {SummaryId} failed, reason {SummaryFailure}", request.RunId, summary.Id, request.Failure);
        }
    }
}
