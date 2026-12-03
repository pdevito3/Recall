namespace Recall.UnitTests.Resources;

using Recall.Server.Resources.Extensions;
using Microsoft.AspNetCore.Http;
using Serilog.Events;
using Shouldly;

public class RequestLogLevelTests
{
    [Test]
    [Arguments("/health", 200, LogEventLevel.Verbose)]
    [Arguments("/alive", 200, LogEventLevel.Verbose)]
    [Arguments("/health", 503, LogEventLevel.Error)]
    [Arguments("/api/v1/tenants", 200, LogEventLevel.Information)]
    [Arguments("/api/v1/tenants", 404, LogEventLevel.Information)]
    [Arguments("/api/v1/tenants", 500, LogEventLevel.Error)]
    [Arguments("/", 200, LogEventLevel.Verbose)]
    [Arguments("/sessions/ses_01", 200, LogEventLevel.Verbose)]
    [Arguments("/assets/index-abc.js", 304, LogEventLevel.Verbose)]
    [Arguments("/assets/missing.js", 404, LogEventLevel.Information)]
    [Arguments("/assets/index-abc.js", 500, LogEventLevel.Error)]
    [Arguments("/auth/me", 200, LogEventLevel.Information)]
    [Arguments("/mcp", 200, LogEventLevel.Information)]
    [Arguments("/backwave", 200, LogEventLevel.Information)]
    [Arguments("/backwave-mcp", 200, LogEventLevel.Information)]
    public void level_depends_on_the_path_and_the_status(string path, int statusCode, LogEventLevel expected)
    {
        // Arrange
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = path;
        httpContext.Response.StatusCode = statusCode;

        // Act
        var level = HostExtensions.RequestLogLevel(httpContext, 1, null);

        // Assert
        level.ShouldBe(expected);
    }

    [Test]
    public void an_exception_is_an_error_even_for_a_health_probe()
    {
        // Arrange
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/health";

        // Act
        var level = HostExtensions.RequestLogLevel(httpContext, 1, new InvalidOperationException("boom"));

        // Assert
        level.ShouldBe(LogEventLevel.Error);
    }
}
