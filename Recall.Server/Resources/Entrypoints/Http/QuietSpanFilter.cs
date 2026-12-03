namespace Recall.Server.Resources.Entrypoints.Http;

using System.Diagnostics;
using Spa;
using OpenTelemetry;

/// <summary>
/// Keeps two kinds of span from each exporter, so the traces are mostly the requests of people:
/// <list type="bullet">
/// <item>The <c>receive</c> span of each BackWave poll that finished its claim. An idle worker polls all the time, and the
/// <c>process</c> span of a job that a poll claimed carries the job. BackWave tags <c>backwave.claimed_count</c> only
/// when the claim finished, and leaves the status unset when the claim throws, so a poll with no count keeps its span.</item>
/// <item>The request span of a file of the SPA, such as a script or the page shell, that succeeded. It has no child
/// span, and its request log has the same facts. A file that fails keeps its span.</item>
/// </list>
/// </summary>
public sealed class QuietSpanFilter : BaseProcessor<Activity>
{
    public override void OnEnd(Activity data)
    {
        if (IsQuiet(data))
            data.ActivityTraceFlags &= ~ActivityTraceFlags.Recorded;
    }

    private static bool IsQuiet(Activity span) => span.Source.Name switch
    {
        "BackWave" => span.GetTagItem("messaging.operation.name") is "receive"
            && span.GetTagItem("backwave.claimed_count") is int
            && span.Status != ActivityStatusCode.Error,
        "Microsoft.AspNetCore" => span.Kind == ActivityKind.Server
            && span.GetTagItem("url.path") is string path
            && SpaHosting.ServesFiles(path)
            && span.GetTagItem("http.response.status_code") is int status and < 400,
        _ => false,
    };
}
