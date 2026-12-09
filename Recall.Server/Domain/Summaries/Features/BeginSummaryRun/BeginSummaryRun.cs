namespace Recall.Server.Domain.Summaries.Features;

using System.Diagnostics;
using Databases;
using MediatR;
using Resources;
using Serilog;

/// <summary>Begins the run of a job on a period. A run that a request began and that is still current goes on with the job.</summary>
public static class BeginSummaryRun
{
    public sealed record Command(PeriodKey Key, string? RequestedRunId, Guid JobId) : IRequest<Result>, IRunsAgainWhenRaced;

    public sealed record Result(string SummaryId, string RunId);

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, Result>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<Result> Handle(Command request, CancellationToken cancellationToken)
        {
            var owner = dbContext.RequireJournalOwner();
            var summary = await dbContext.Summaries
                .TagWithOperationCallSite("summaries.begin_run.load")
                .FindAsync(request.Key, cancellationToken);

            string runId;
            if (summary is null)
            {
                summary = Summary.WithFirstRun(owner.TenantId, owner.UserId, request.Key, request.JobId);
                runId = summary.RunId!;
                await dbContext.Summaries.AddAsync(summary, cancellationToken);
            }
            else if (request.RequestedRunId is { } requested && summary.TakeRun(requested, request.JobId))
            {
                runId = requested;
            }
            else
            {
                runId = summary.BeginRun(request.JobId);
            }

            Activity.Current?.SetTag("app.summary_id", summary.Id);
            await dbContext.SaveChangesAsync(cancellationToken);
            _logger.Here().Information("Began summary run {SummaryRunId} of summary {SummaryId} in job {JobId}", runId, summary.Id, request.JobId);
            return new Result(summary.Id, runId);
        }
    }
}
