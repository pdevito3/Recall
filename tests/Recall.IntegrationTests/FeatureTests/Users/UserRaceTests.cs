namespace Recall.IntegrationTests.FeatureTests.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Recall.IntegrationTests.Databases;
using Recall.Server.Auth;
using Recall.Server.Auth.Entities;
using Recall.Server.Databases;
using Recall.Server.Domain.AuditEntries;
using Recall.Server.Domain.Tenants;
using Recall.Server.Domain.Users;
using Recall.Server.Domain.Users.Features;
using Recall.Server.Resources.Entrypoints.Auth;
using Recall.SharedTestHelpers.EntityGraphs;
using Recall.SharedTestHelpers.Utilities;
using Shouldly;

/// <summary>
/// A command here sends no version. A rival commits a change to the same row after the load of the command, so the first save
/// of the command loses on the version of the row. The command then runs again on the new row. See
/// <c>docs/backend/concurrency.md</c>.
/// </summary>
public class UserRaceTests : TestBase
{
    [Test]
    [Property("Rule", "PWD-14")]
    public async Task temporary_password_issue_that_a_rival_wrong_sign_in_beat_after_the_credential_load_runs_again_and_both_save()
    {
        // Arrange
        await new TestingServiceScope().StartGraph(out _)
            .AddUsers(out var users, u => u.Roles = ["Admin"], u => u.Roles = [])
            .BuildAsync();
        var (admin, person) = (users[0], users[1]);
        var first = await AdminScope(admin).SendAsync(new IssueTemporaryPassword.Command(person.Id, $"ada-{person.Id}"));
        var before = await CredentialAsync(person.Id);
        var pause = PauseAtQuery.After("users.issue_temporary_password.credential");
        await using var services = pause.BuildServices();
        var rival = new TestingServiceScope();

        // Act
        var issue = AdminScope(admin, services).SendAsync(new IssueTemporaryPassword.Command(person.Id, null));
        await pause.ReachedAsync();
        var wrong = await SignInOf(rival).SignInAsync(first.LoginName, "not the password", null, temporaryOnly: false, CancellationToken.None);
        var afterWrongTry = await CredentialAsync(person.Id);
        pause.Release();

        // Assert
        var issued = await issue;
        wrong.ShouldBeOfType<PasswordOutcome.Refused>();
        afterWrongTry.FailedCount.ShouldBe(1);
        var stored = await CredentialAsync(person.Id);
        stored.Version.ShouldBe(before.Version + 2);
        stored.FailedCount.ShouldBe(0);
        stored.State.ShouldBe(PasswordState.Temporary);
        stored.PasswordHash.ShouldNotBe(before.PasswordHash);
        issued.LoginName.ShouldBe(first.LoginName);
        await using var system = TestFixture.BaseScopeFactory.CreateSystemScope();
        (await system.ServiceProvider.GetRequiredService<AppDbContext>().AuditEntries.AsNoTracking()
            .CountAsync(e => e.RootId == person.Id && e.Kind == AuditEntryKind.Action && e.Action == "temporary_password_issued"))
            .ShouldBe(2);
    }

    private static TestingServiceScope AdminScope(User admin, IServiceProvider? services = null)
    {
        var scope = services is null ? new TestingServiceScope() : new TestingServiceScope(services);
        scope.SetDelegatedClient(admin.Identifier, FirstPartyClientOptions.AppClientId);
        scope.GetService<ICurrentUserService>().GetClaimValue(AppSessionHandler.SessionIdClaim).Returns((string?)null);
        return scope;
    }

    /// <summary>The sign-in of the password page. Only the web host registers it, and a sign-in reads no claim-owner file.</summary>
    private static PasswordLogin SignInOf(TestingServiceScope scope)
        => ActivatorUtilities.CreateInstance<PasswordLogin>(scope.GetService<IServiceProvider>(),
            new OwnerClaim(Path.Combine(Path.GetTempPath(), $"no-claim-{Guid.NewGuid():N}"), TimeProvider.System));

    private static Task<PasswordCredential> CredentialAsync(string userId)
        => new TestingServiceScope().ExecuteDbContextAsync(db => db.Set<PasswordCredential>().AsNoTracking().SingleAsync(c => c.UserId == userId));
}
