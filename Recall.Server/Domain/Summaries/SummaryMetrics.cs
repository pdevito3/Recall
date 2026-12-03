namespace Recall.Server.Domain.Summaries;

using System.Diagnostics.Metrics;
using Resources;

public static class SummaryMetrics
{
    public const string Completed = "Completed";

    public static readonly Counter<long> Ended = Telemetry.Meter.CreateCounter<long>(
        "app.summaries.ended",
        unit: "{run}",
        description: "Number of Summary runs that ended, tagged with app.summary.outcome: Completed or the SummaryFailure");

    public static void CountEnd(string outcome, int runs = 1)
        => Ended.Add(runs, new KeyValuePair<string, object?>("app.summary.outcome", outcome));
}
