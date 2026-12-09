// Each type in this file is a fixture for ForwardedHeaderOptionsTests. A type named "Clean..." breaks no rule. Each
// other type reads the client address from a proxy header in one way. Do not fix the violations.

namespace Recall.ArchitectureFixtures.Resources.Entrypoints.ForwardedHeaderReads;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;

public static class ReadsTheHeaderByName
{
    public static string Address(HttpContext http) => http.Request.Headers["x-forwarded-for"].ToString();
}

public static class ReadsTheHeaderName
{
    public static string Address(HttpContext http) => http.Request.Headers[ForwardedHeadersDefaults.XForwardedForHeaderName].ToString();
}

public static class CleanReadsTheConnection
{
    public static string Address(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
}
