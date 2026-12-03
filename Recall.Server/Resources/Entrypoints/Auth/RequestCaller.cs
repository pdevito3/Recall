namespace Recall.Server.Resources.Entrypoints.Auth;

using Microsoft.AspNetCore.Http.Features;
using Serilog;

/// <summary>
/// Puts the user and the kind of session of a request on its request log and its HTTP span. A route outside MediatR,
/// such as the revoke of the other sessions, has no feature span, so without this nothing names who called it. The values are
/// ids and a fixed kind only (see the privacy rule in <see cref="Telemetry"/>).
/// </summary>
public static class RequestCaller
{
    public static void Enrich(IDiagnosticContext diagnosticContext, HttpContext httpContext)
    {
        if (httpContext.User.FindFirst("sub")?.Value is not { } subject)
            return;

        var span = httpContext.Features.Get<IHttpActivityFeature>()?.Activity;
        diagnosticContext.Set("CallerSubject", subject);
        span?.SetTag("app.caller.subject", subject);
        if (httpContext.User.FindFirst(AppSessionHandler.ClientKindClaim)?.Value is { } kind)
        {
            diagnosticContext.Set("AuthSessionKind", kind);
            span?.SetTag("app.auth_session.kind", kind);
        }
    }
}
