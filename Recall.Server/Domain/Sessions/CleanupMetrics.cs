namespace Recall.Server.Domain.Sessions;

using System.Diagnostics.Metrics;
using Resources;

public static class CleanupMetrics
{
    public const string Completed = "Completed";

    public static readonly Counter<long> Ended = Telemetry.Meter.CreateCounter<long>(
        "app.cleanups.ended",
        unit: "{run}",
        description: "Number of Cleanup runs that ended, tagged with app.cleanup.outcome: Completed or the CleanupFailure");

    /// <summary>Counts the end of the run after its save, from the state that the save stored.</summary>
    public static void CountEnd(Session session)
        => Ended.Add(1, new KeyValuePair<string, object?>("app.cleanup.outcome", session.CleanupRun == CleanupRunState.Clean ? Completed : session.CleanupFailure.ToString()));
}
