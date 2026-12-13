namespace Recall.UnitTests.Auth;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Recall.Server.Auth;
using Recall.Server.Auth.Entities;
using Recall.Server.Resources.Entrypoints.Auth;
using Shouldly;

public sealed class KnownBrowserTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 10, 0, 0, TimeSpan.Zero);

    private static LoginName Name(string typed)
    {
        LoginName.TryOf(typed, out var name).ShouldBeTrue(typed);
        return name;
    }

    private static KnownBrowser BrowserOf(string users)
        => new("browser-1", [.. users.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(user => new KnownSignIn(user, Now))]);

    [Test]
    [Property("Rule", "PWD-24")]
    [Arguments("", "usr_new", "usr_new")]
    [Arguments("usr_a usr_b", "usr_new", "usr_new usr_a usr_b")]
    [Arguments("usr_a usr_b usr_c", "usr_b", "usr_b usr_a usr_c")]
    [Arguments("usr_a usr_b usr_c usr_d usr_e", "usr_new", "usr_new usr_a usr_b usr_c usr_d")]
    [Arguments("usr_a usr_b usr_c usr_d usr_e", "usr_e", "usr_e usr_a usr_b usr_c usr_d")]
    public void a_sign_in_puts_its_person_first_and_keeps_the_5_newest(string before, string userId, string after)
    {
        // Act
        var browser = BrowserOf(before).With(new KnownSignIn(userId, Now));

        // Assert
        string.Join(' ', browser.SignIns.Select(signIn => signIn.UserId)).ShouldBe(after);
        browser.Id.ShouldBe("browser-1");
    }

    [Test]
    [Property("Rule", "PWD-24")]
    public void a_browser_knows_a_credential_only_until_its_password_changes()
    {
        // Arrange
        var credential = PasswordCredential.Choose("usr_1", Name("ada"), "hash", Now.AddTicks(7));
        var browser = BrowserOf("").With(credential.SignIn);

        // Act
        var before = browser.Knows(credential);
        credential.Change("new hash", Now.AddMinutes(1));
        var after = browser.Knows(credential);

        // Assert
        before.ShouldBeTrue();
        after.ShouldBeFalse();
    }

    [Test]
    [Property("Rule", "PWD-24")]
    public void a_browser_knows_the_credential_that_its_sign_in_saved_also_after_a_load_that_keeps_microseconds()
    {
        // Arrange
        var signedIn = PasswordCredential.Choose("usr_1", Name("ada"), "hash", Now.AddTicks(7));
        var loaded = PasswordCredential.Choose("usr_1", Name("ada"), "hash", Now);
        var browser = BrowserOf("").With(signedIn.SignIn);

        // Act
        var knows = browser.Knows(loaded);

        // Assert
        knows.ShouldBeTrue();
    }

    [Test]
    [Property("Rule", "PWD-24")]
    public void a_cookie_reads_back_as_the_browser_that_wrote_it_and_a_second_sign_in_keeps_its_id()
    {
        // Arrange
        var cookie = new KnownBrowserCookie(new EphemeralDataProtectionProvider(), TimeProvider.System);
        var first = new DefaultHttpContext();
        cookie.Write(first.Response, first.Request, new KnownSignIn("usr_a", Now));
        var second = WithCookieOf(first);
        cookie.Write(second.Response, second.Request, new KnownSignIn("usr_b", Now.AddDays(3)));

        // Act
        var before = cookie.Read(second.Request);
        var after = cookie.Read(WithCookieOf(second).Request);

        // Assert
        before.ShouldNotBeNull();
        after.ShouldNotBeNull();
        after.Id.ShouldBe(before.Id);
        after.SignIns.ShouldBe([new KnownSignIn("usr_b", Now.AddDays(3)), new KnownSignIn("usr_a", Now)]);
    }

    private static DefaultHttpContext WithCookieOf(DefaultHttpContext answered)
    {
        var next = new DefaultHttpContext();
        next.Request.Headers.Cookie = answered.Response.Headers.SetCookie.ToString().Split(';')[0];
        return next;
    }
}
