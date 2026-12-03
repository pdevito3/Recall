namespace Recall.FunctionalTests.Auth;

using System.Net;
using Recall.Server.Resources.Entrypoints.Auth;
using Serilog.Events;
using Shouldly;

/// <summary>The request log is the one line of a request, so it carries no property that is the same on each line.</summary>
[NotInParallel("owner-claim-file")]
public class RequestLogLineTests
{
    [Test]
    public async Task a_request_log_has_no_thread_machine_application_or_environment_property()
    {
        // Arrange
        var host = AuthHosts.Sweep;
        var marker = $"line-{Guid.NewGuid():N}";
        using var browser = new AuthBrowser(host);

        // Act
        await browser.GetAsync($"/api/v1/sessions/{marker}");

        // Assert
        var requestLine = host.Logs.Holding(marker).Single(line => line.MessageTemplate.Text.StartsWith("HTTP ", StringComparison.Ordinal));
        requestLine.Properties.Keys.ShouldNotContain("ThreadId");
        requestLine.Properties.Keys.ShouldNotContain("MachineName");
        requestLine.Properties.Keys.ShouldNotContain("Application");
        requestLine.Properties.Keys.ShouldNotContain("Environment");
    }

    [Test]
    public async Task a_request_with_a_dead_app_token_gets_its_401_request_log_and_no_line_of_the_challenge()
    {
        // Arrange
        var host = AuthHosts.Sweep;
        var marker = $"challenge-{Guid.NewGuid():N}";
        using var browser = new AuthBrowser(host);

        // Act
        var response = await browser.GetAsync($"/api/v1/sessions/{marker}", authorization: $"Bearer {AppSessionHandler.AppTokenPrefix}dead");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        host.Logs.Holding(marker).ShouldContain(line => line.MessageTemplate.Text.StartsWith("HTTP ", StringComparison.Ordinal));
        host.Logs.All
            .Where(line => line.Level < LogEventLevel.Warning
                && line.Properties.TryGetValue("SourceContext", out var source)
                && source.ToString().Contains("AppSessionHandler", StringComparison.Ordinal))
            .Select(line => line.MessageTemplate.Text)
            .ShouldBeEmpty();
    }

    [Test]
    public async Task a_request_outside_mediatr_logs_its_user_and_the_kind_of_its_session()
    {
        // Arrange
        var host = AuthHosts.Sweep;
        using var browser = new AuthBrowser(host);
        await browser.LoginWebAsync($"subject-{Guid.NewGuid():N}");
        var userId = await browser.UserOfSessionAsync();
        var trace = browser.StartTrace();

        // Act
        await browser.PostFormAsync("/auth/sessions/revoke-others", [], csrf: true);

        // Assert
        var requestLine = host.Logs.InTrace(trace).Single(line => line.MessageTemplate.Text.StartsWith("HTTP ", StringComparison.Ordinal));
        requestLine.Properties["CallerSubject"].ToString().ShouldBe($"\"{userId}\"");
        requestLine.Properties["AuthSessionKind"].ToString().ShouldBe("\"web\"");
    }
}
