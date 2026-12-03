namespace Recall.FunctionalTests.Auth;

using System.Diagnostics;
using Recall.Server.Auth;
using Recall.Server.Auth.Entities;
using Serilog.Events;
using Shouldly;

/// <summary>
/// Each end of a session and each refused refresh writes one Information log with a reason from a fixed set. The Sweep host gets the
/// lines of the static logger, which the session store and the auth endpoints write to.
/// </summary>
[NotInParallel("owner-claim-file")]
public class SessionEndLogTests
{
    private static AuthFlowFactory Host => AuthHosts.Sweep;

    private static string NewSubject() => $"subject-{Guid.NewGuid():N}";

    [Test]
    public async Task a_logout_writes_one_line_with_the_logout_reason()
    {
        // Arrange
        using var phone = new AuthBrowser(Host);
        var tokens = await phone.LoginNativeAsync(NewSubject());
        var trace = phone.StartTrace();

        // Act
        await phone.PostFormAsync("/auth/logout", [("refresh_token", tokens.RefreshToken)], authorization: $"Bearer {tokens.AccessToken}");

        // Assert
        var ended = EndLines(trace).ShouldHaveSingleItem();
        ended.Level.ShouldBe(LogEventLevel.Information);
        ended.Properties["RevokeReason"].ToString().ShouldBe(nameof(RevokeReason.Logout));
    }

    [Test]
    public async Task a_logout_with_only_the_refresh_token_writes_one_line_with_the_logout_reason()
    {
        // Arrange
        using var phone = new AuthBrowser(Host);
        var tokens = await phone.LoginNativeAsync(NewSubject());
        var trace = phone.StartTrace();

        // Act
        await phone.PostFormAsync("/auth/logout", [("refresh_token", tokens.RefreshToken)]);

        // Assert
        EndLines(trace).ShouldHaveSingleItem().Properties["RevokeReason"].ToString().ShouldBe(nameof(RevokeReason.Logout));
    }

    [Test]
    public async Task revoke_others_writes_one_line_with_the_count_and_the_reason()
    {
        // Arrange
        var subject = NewSubject();
        using var kept = new AuthBrowser(Host);
        await kept.LoginWebAsync(subject);
        using var other = new AuthBrowser(Host);
        await other.LoginWebAsync(subject);
        using var phone = new AuthBrowser(Host);
        await phone.LoginNativeAsync(subject);
        var trace = kept.StartTrace();

        // Act
        await kept.PostFormAsync("/auth/sessions/revoke-others", [], csrf: true);

        // Assert
        var ended = EndLines(trace).ShouldHaveSingleItem();
        ended.Properties["SessionCount"].ToString().ShouldBe("2");
        ended.Properties["RevokeReason"].ToString().ShouldBe(nameof(RevokeReason.RevokeOthers));
    }

    [Test]
    public async Task a_refresh_with_an_unknown_token_writes_its_refusal()
    {
        // Arrange
        using var phone = new AuthBrowser(Host);
        var trace = phone.StartTrace();

        // Act
        var refused = await phone.RefreshAsync(RefreshToken.New().Encode());

        // Assert
        (await AuthBrowser.ErrorOf(refused)).ShouldBe("invalid_grant");
        RefusalOf(trace).ShouldBe("\"unknown\"");
    }

    [Test]
    public async Task a_replay_writes_its_refusal_and_the_end_of_the_session()
    {
        // Arrange
        using var phone = new AuthBrowser(Host);
        var first = await phone.LoginNativeAsync(NewSubject());
        await AuthBrowser.TokensOf(await phone.RefreshAsync(first.RefreshToken));
        var trace = phone.StartTrace();

        // Act
        await phone.RefreshAsync(first.RefreshToken);

        // Assert
        RefusalOf(trace).ShouldBe("\"replay\"");
        EndLines(trace).ShouldHaveSingleItem().Level.ShouldBe(LogEventLevel.Warning);
    }

    private static List<LogEvent> EndLines(ActivityTraceId traceId)
        => Host.Logs.InTrace(traceId).Where(line => line.MessageTemplate.Text.StartsWith("Ended ", StringComparison.Ordinal)).ToList();

    private static string RefusalOf(ActivityTraceId traceId)
        => Host.Logs.InTrace(traceId)
            .Where(line => line.MessageTemplate.Text.StartsWith("Refused a refresh", StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Properties["RefreshRefusal"].ToString();
}
