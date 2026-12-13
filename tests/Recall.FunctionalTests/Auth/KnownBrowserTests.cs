namespace Recall.FunctionalTests.Auth;

using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Recall.Server.Auth;
using Recall.Server.Auth.Entities;
using Recall.Server.Resources.Entrypoints.Auth;
using Shouldly;

public class KnownBrowserTests
{
    private const string PlainCookie = "recall_known_browser";
    private const string SecureCookie = "__Host-recall_known_browser";
    private const string WrongPassword = "a wrong password for this person";

    private static AuthFlowFactory Host => AuthHosts.Password;

    private static string NewAddress() => $"2001:db8:{Random.Shared.Next(1, 0xffff):x}:{Random.Shared.Next(1, 0xffff):x}::1";

    [Test]
    [Property("Rule", "PWD-24")]
    public async Task a_browser_where_the_user_signed_in_before_signs_in_to_the_stopped_account_and_the_wrong_tries_start_again_from_0()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(Host);
        using var browser = new AuthBrowser(Host);
        await SignInAndOutAsync(browser, person);
        await StopAsync(Host, person);

        // Act
        var answer = await browser.SignInAsync(person.LoginName, person.Password, NewAddress());

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        browser.SessionCookie.ShouldNotBeNull();
        (await PasswordPeople.CredentialOfAsync(Host, person.UserId)).FailedCount.ShouldBe(0);
    }

    [Test]
    [Property("Rule", "PWD-24")]
    public async Task a_wrong_password_on_a_browser_where_the_user_signed_in_before_gets_the_wrong_password_message()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(Host);
        using var browser = new AuthBrowser(Host);
        await SignInAndOutAsync(browser, person);
        await StopAsync(Host, person);

        // Act
        var answer = await browser.SignInAsync(person.LoginName, WrongPassword, NewAddress());

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var page = await answer.Content.ReadAsStringAsync();
        page.ShouldContain(PasswordLogin.WrongMessage);
        page.ShouldNotContain(PasswordLogin.StoppedMessage);
    }

    [Test]
    [Property("Rule", "PWD-24")]
    public async Task wrong_passwords_from_a_new_address_on_each_try_on_a_browser_where_the_user_signed_in_before_still_wait()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(Host);
        using var browser = new AuthBrowser(Host);
        await SignInAndOutAsync(browser, person);
        await StopAsync(Host, person);
        var tries = new List<HttpStatusCode>();

        // Act
        for (var i = 0; i < PasswordBackoff.FreeTries + 1; i++)
            tries.Add((await browser.SignInAsync(person.LoginName, WrongPassword, NewAddress())).StatusCode);

        // Assert
        tries.ShouldBe([.. Enumerable.Repeat(HttpStatusCode.Unauthorized, PasswordBackoff.FreeTries), HttpStatusCode.TooManyRequests]);
    }

    [Test]
    [Property("Rule", "PWD-24")]
    public async Task a_new_browser_gets_the_stopped_message_with_the_right_password()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(Host);
        using var known = new AuthBrowser(Host);
        await SignInAndOutAsync(known, person);
        await StopAsync(Host, person);
        using var browser = new AuthBrowser(Host);

        // Act
        var answer = await browser.SignInAsync(person.LoginName, person.Password, NewAddress());

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await answer.Content.ReadAsStringAsync()).ShouldContain(PasswordLogin.StoppedMessage);
        browser.SessionCookie.ShouldBeNull();
        (await PasswordPeople.CredentialOfAsync(Host, person.UserId)).State.ShouldBe(PasswordState.Stopped);
    }

    [Test]
    [Property("Rule", "PWD-24")]
    public async Task a_browser_where_only_another_user_signed_in_gets_the_stopped_message_with_the_right_password()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(Host);
        var other = await PasswordPeople.AddAsync(Host, sameTenantAs: person);
        using var browser = new AuthBrowser(Host);
        await SignInAndOutAsync(browser, other);
        await StopAsync(Host, person);

        // Act
        var answer = await browser.SignInAsync(person.LoginName, person.Password, NewAddress());

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await answer.Content.ReadAsStringAsync()).ShouldContain(PasswordLogin.StoppedMessage);
        browser.SessionCookie.ShouldBeNull();
    }

    [Test]
    [Property("Rule", "PWD-24")]
    [Arguments("a password change")]
    [Arguments("a temporary password")]
    [Arguments("the owner claim")]
    public async Task a_browser_where_the_user_signed_in_before_a_new_password_gets_the_stopped_message(string change)
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(Host);
        using var browser = new AuthBrowser(Host);
        await SignInAndOutAsync(browser, person);
        var newPassword = $"a new journal passphrase {Guid.NewGuid():N}";
        await Host.WithDatabaseAsync(async db =>
        {
            var credential = await db.Set<PasswordCredential>().SingleAsync(p => p.UserId == person.UserId);
            var hash = PasswordPeople.HashOf(newPassword);
            switch (change)
            {
                case "a password change":
                    credential.Change(hash, DateTimeOffset.UtcNow);
                    break;
                case "a temporary password":
                    credential.IssueTemporary(hash, DateTimeOffset.UtcNow);
                    break;
                default:
                    credential.ClaimForOwner(credential.LoginName, hash, DateTimeOffset.UtcNow);
                    break;
            }

            return await db.SaveChangesAsync();
        });
        await StopAsync(Host, person);

        // Act
        var answer = await browser.SignInAsync(person.LoginName, newPassword, NewAddress());

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await answer.Content.ReadAsStringAsync()).ShouldContain(PasswordLogin.StoppedMessage);
        browser.SessionCookie.ShouldBeNull();
    }

    [Test]
    public async Task a_known_browser_cookie_that_does_not_unprotect_counts_as_no_cookie()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(Host);
        await StopAsync(Host, person);
        using var browser = new AuthBrowser(Host);
        browser.SetCookie(PlainCookie, "not-a-protected-value", "/auth");

        // Act
        var answer = await browser.SignInAsync(person.LoginName, person.Password, NewAddress());

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await answer.Content.ReadAsStringAsync()).ShouldContain(PasswordLogin.StoppedMessage);
    }

    [Test]
    [Property("Rule", "PWD-24")]
    public async Task a_browser_on_https_where_the_user_signed_in_before_signs_in_to_the_stopped_account()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(AuthHosts.Proxied);
        using var browser = new AuthBrowser(AuthHosts.Proxied, tls: true);
        (await browser.SignInAsync(person.LoginName, person.Password)).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        (await browser.PostFormAsync("/auth/logout", [], csrf: true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await StopAsync(AuthHosts.Proxied, person);

        // Act
        var answer = await browser.SignInAsync(person.LoginName, person.Password);

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        browser.Cookies.Keys.ShouldContain(SecureCookie);
        browser.SessionCookie.ShouldNotBeNull();
    }

    [Test]
    [Property("Rule", "PWD-24")]
    [Arguments(false, PlainCookie, "path=/auth")]
    [Arguments(true, SecureCookie, "path=/")]
    public async Task a_password_sign_in_writes_the_known_browser_cookie_for_400_days(bool tls, string name, string path)
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(AuthHosts.Proxied);
        using var browser = new AuthBrowser(AuthHosts.Proxied, tls);

        // Act
        var answer = await browser.SignInAsync(person.LoginName, person.Password);

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var line = browser.SetCookieLines.Where(line => line.StartsWith($"{name}=", StringComparison.Ordinal)).ShouldHaveSingleItem();
        var attributes = line.Split(';', StringSplitOptions.TrimEntries).Skip(1).Select(attribute => attribute.ToLowerInvariant()).ToList();
        attributes.ShouldContain("httponly");
        attributes.ShouldContain("samesite=lax");
        attributes.ShouldContain(path);
        attributes.Contains("secure").ShouldBe(tls);
        var expires = DateTimeOffset.Parse(attributes.Single(attribute => attribute.StartsWith("expires=", StringComparison.Ordinal))[8..], CultureInfo.InvariantCulture);
        expires.ShouldBeInRange(DateTimeOffset.UtcNow.AddDays(399), DateTimeOffset.UtcNow.AddDays(401));
    }

    [Test]
    [Property("Rule", "PWD-24")]
    public async Task the_browser_that_changed_the_password_stays_known_to_the_stopped_account()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(Host);
        using var browser = new AuthBrowser(Host);
        (await browser.SignInAsync(person.LoginName, person.Password, NewAddress())).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        const string next = "a new long passphrase that this person picked";
        (await browser.PostFormAsync(AuthRoutes.PasswordChange, [("currentPassword", person.Password), ("newPassword", next)], csrf: true))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await browser.PostFormAsync("/auth/logout", [], csrf: true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await StopAsync(Host, person);

        // Act
        var answer = await browser.SignInAsync(person.LoginName, next, NewAddress());

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        browser.SessionCookie.ShouldNotBeNull();
    }

    private static async Task SignInAndOutAsync(AuthBrowser browser, PasswordPerson person)
    {
        (await browser.SignInAsync(person.LoginName, person.Password, NewAddress())).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        (await browser.PostFormAsync("/auth/logout", [], csrf: true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        browser.SessionCookie.ShouldBeNull();
    }

    private static Task<int> StopAsync(AuthFlowFactory host, PasswordPerson person) => host.WithDatabaseAsync(async db =>
    {
        var credential = await db.Set<PasswordCredential>().SingleAsync(p => p.UserId == person.UserId);
        for (var i = 0; i < PasswordCredential.StopAt; i++)
            credential.NoteFailure();
        return await db.SaveChangesAsync();
    });
}
