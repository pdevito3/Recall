namespace Recall.Server.Domain.Summaries.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Serilog;

/// <summary>
/// Ends each run that a job still holds, as <see cref="SummaryFailure.Interrupted"/>. A job calls it at its end, and the watch
/// calls it for a job that ended with no result, so no Summary stays <c>Generating</c>.
/// </summary>
public static class EndSummaryRunsOfJob
{
    public sealed record Command(Guid JobId) : IRequest<int>, IRunsAgainWhenRaced;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, int>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<int> Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.job_id", request.JobId);
            var held = await dbContext.Summaries
                .TagWithOperationCallSite("summaries.end_runs_of_job.load")
                .Where(s => s.RunJobId == request.JobId && s.RunState == SummaryRunState.Generating)
                .ToListAsync(cancellationToken);
            foreach (var summary in held)
                summary.Fail(summary.RunId!, SummaryFailure.Interrupted);
            if (held.Count == 0)
                return 0;

            await dbContext.SaveChangesAsync(cancellationToken);
            SummaryMetrics.CountEnd(nameof(SummaryFailure.Interrupted), held.Count);
            _logger.Here().Warning("Ended {SummaryCount} summary runs of job {JobId} as interrupted", held.Count, request.JobId);
            return held.Count;
        }
    }
}
