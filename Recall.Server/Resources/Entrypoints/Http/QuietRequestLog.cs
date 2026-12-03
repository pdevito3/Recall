namespace Recall.Server.Resources.Entrypoints.Http;

/// <summary>
/// Marks an endpoint that a client calls many times for one action, such as each slice of a recording. Its request log
/// that succeeds is Debug, so the log of the action is the one line of its last call. A failure keeps its level.
/// </summary>
public sealed class QuietRequestLog
{
    public static readonly QuietRequestLog Instance = new();

    private QuietRequestLog()
    {
    }
}
