namespace Recall.FunctionalTests.Auth;

using System.Globalization;
using System.Net;
using Recall.Server.Resources.Entrypoints.Auth;
using Shouldly;

/// <summary>
/// The client address and the scheme behind a reverse proxy. <see cref="AuthHosts.Proxied"/> trusts the proxies of
/// <see cref="AuthHosts.ProxiedNetwork"/>, and <see cref="AuthHosts.Password"/> trusts no proxy.
/// </summary>
public class ForwardedHeaderTests
{
    /// <summary>The gateway of a Docker compose network, which is the peer of a proxy in the network namespace of the host.</summary>
    private const string Proxy = "172.26.0.1";

    private const string LoopbackPeer = "127.0.0.1";

    private const string WrongPassword = "a wrong password for this person";

    private static readonly (string, string) ForwardedHttps = ("X-Forwarded-Proto", "https");

    private static string NewClient() => $"100.{Random.Shared.Next(64, 128)}.{Random.Shared.Next(0, 256)}.{Random.Shared.Next(1, 255)}";

    private static string NewStranger() => $"198.18.{Random.Shared.Next(0, 256)}.{Random.Shared.Next(1, 255)}";

    private static (string, string) ForwardedFor(string client) => ("X-Forwarded-For", client);

    [Test]
    public async Task a_client_that_waits_after_wrong_tries_behind_a_trusted_proxy_leaves_another_client_free_to_sign_in()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(AuthHosts.Proxied);
        using var stranger = new AuthBrowser(AuthHosts.Proxied);
        using var owner = new AuthBrowser(AuthHosts.Proxied);
        var strangerAddress = NewClient();
        var tries = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
            tries.Add((await SignInAsync(stranger, person.LoginName, WrongPassword, Proxy, ForwardedFor(strangerAddress))).StatusCode);

        // Act
        var answer = await SignInAsync(owner, person.LoginName, person.Password, Proxy, ForwardedFor(NewClient()));

        // Assert
        tries[^1].ShouldBe(HttpStatusCode.TooManyRequests);
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        owner.SessionCookie.ShouldNotBeNull();
    }

    [Test]
    public async Task a_burst_of_login_posts_from_one_client_behind_a_trusted_proxy_leaves_another_client_free_to_sign_in()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(AuthHosts.Proxied);
        var strangerAddress = NewClient();
        using var client = AuthHosts.Proxied.NewClient();
        using var owner = new AuthBrowser(AuthHosts.Proxied);
        var burst = new List<HttpStatusCode>();
        for (var i = 0; i < 45; i++)
            burst.Add((await client.SendAsync(Request(HttpMethod.Post, "/auth/password/login", Proxy, ForwardedFor(strangerAddress)))).StatusCode);

        // Act
        var answer = await SignInAsync(owner, person.LoginName, person.Password, Proxy, ForwardedFor(NewClient()));

        // Assert
        burst.ShouldContain(HttpStatusCode.TooManyRequests);
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task a_trusted_proxy_that_dual_stack_kestrel_sees_as_an_ipv4_mapped_address_still_gives_each_client_its_own_wait()
    {
        // Arrange
        var mappedProxy = $"::ffff:{Proxy}";
        var person = await PasswordPeople.AddAsync(AuthHosts.Proxied);
        using var stranger = new AuthBrowser(AuthHosts.Proxied);
        using var owner = new AuthBrowser(AuthHosts.Proxied);
        var strangerAddress = NewClient();
        for (var i = 0; i < 6; i++)
            await SignInAsync(stranger, person.LoginName, WrongPassword, mappedProxy, ForwardedFor(strangerAddress));

        // Act
        var answer = await SignInAsync(owner, person.LoginName, person.Password, mappedProxy, ForwardedFor(NewClient()));

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task https_from_a_trusted_proxy_gives_the_host_only_session_cookie()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(AuthHosts.Proxied);
        using var browser = new AuthBrowser(AuthHosts.Proxied);

        // Act
        var answer = await SignInAsync(browser, person.LoginName, person.Password, Proxy, ForwardedHttps, ForwardedFor(NewClient()));

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        browser.Cookies.Keys.ShouldContain(SessionCookie.SecureName);
        browser.Cookies.Keys.ShouldNotContain(SessionCookie.PlainName);
    }

    [Test]
    public async Task a_new_forwarded_address_on_each_try_from_a_peer_that_is_not_trusted_does_not_escape_the_wait()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(AuthHosts.Proxied);
        using var browser = new AuthBrowser(AuthHosts.Proxied);
        var peer = NewStranger();
        var tries = new List<HttpStatusCode>();

        // Act
        for (var i = 0; i < 6; i++)
            tries.Add((await SignInAsync(browser, person.LoginName, WrongPassword, peer, ForwardedFor(NewClient()))).StatusCode);

        // Assert
        tries.ShouldBe([.. Enumerable.Repeat(HttpStatusCode.Unauthorized, 5), HttpStatusCode.TooManyRequests]);
    }

    [Test]
    public async Task https_from_a_peer_that_is_not_trusted_gives_the_plain_session_cookie()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(AuthHosts.Proxied);
        using var browser = new AuthBrowser(AuthHosts.Proxied);

        // Act
        var answer = await SignInAsync(browser, person.LoginName, person.Password, NewStranger(), ForwardedHttps);

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        browser.Cookies.Keys.ShouldContain(SessionCookie.PlainName);
        browser.Cookies.Keys.ShouldNotContain(SessionCookie.SecureName);
    }

    [Test]
    public async Task a_session_on_https_is_not_read_through_a_proxy_that_is_not_trusted_as_after_an_upgrade_with_no_trusted_proxies()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(AuthHosts.Proxied);
        using var browser = new AuthBrowser(AuthHosts.Proxied, tls: true);
        (await browser.SignInAsync(person.LoginName, person.Password)).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var throughTrustedProxy = await browser.SendAsync(Request(HttpMethod.Get, "/auth/me", AuthFlowFactory.TlsProxy, ("X-CSRF", "1")));

        // Act
        var throughOtherProxy = await browser.SendAsync(Request(HttpMethod.Get, "/auth/me", NewStranger(), ("X-CSRF", "1")));

        // Assert
        throughTrustedProxy.StatusCode.ShouldBe(HttpStatusCode.OK);
        throughOtherProxy.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task with_no_trusted_proxy_a_forwarded_scheme_from_loopback_is_ignored()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(AuthHosts.Password);
        using var browser = new AuthBrowser(AuthHosts.Password);

        // Act
        var answer = await SignInAsync(browser, person.LoginName, person.Password, LoopbackPeer, ForwardedHttps, ForwardedFor(NewClient()));

        // Assert
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        browser.Cookies.Keys.ShouldContain(SessionCookie.PlainName);
        browser.Cookies.Keys.ShouldNotContain(SessionCookie.SecureName);
    }

    [Test]
    public async Task with_no_trusted_proxy_a_new_forwarded_address_on_each_try_from_loopback_does_not_escape_the_wait()
    {
        // Arrange
        var person = await PasswordPeople.AddAsync(AuthHosts.Password);
        using var browser = new AuthBrowser(AuthHosts.Password);
        var tries = new List<HttpStatusCode>();

        // Act
        for (var i = 0; i < 6; i++)
            tries.Add((await SignInAsync(browser, person.LoginName, WrongPassword, LoopbackPeer, ForwardedFor(NewClient()))).StatusCode);

        // Assert
        tries.ShouldBe([.. Enumerable.Repeat(HttpStatusCode.Unauthorized, 5), HttpStatusCode.TooManyRequests]);
    }

    [Test]
    public async Task a_forwarded_header_from_a_peer_that_is_not_trusted_logs_one_warning_that_names_the_peer_and_the_setting()
    {
        // Arrange
        using var client = AuthHosts.Password.NewClient();

        // Act
        await client.SendAsync(Request(HttpMethod.Get, "/auth/login", LoopbackPeer, ForwardedFor(NewClient())));
        await client.SendAsync(Request(HttpMethod.Get, "/auth/login", LoopbackPeer, ForwardedHttps));

        // Assert
        var warning = AuthHosts.Password.Logs.Holding("TrustedProxies").ShouldHaveSingleItem();
        warning.Level.ShouldBe(Serilog.Events.LogEventLevel.Warning);
        warning.RenderMessage(CultureInfo.InvariantCulture).ShouldContain(LoopbackPeer,
            customMessage: $"The Server warns once each time it starts, so each test that sends a forwarded header to AuthHosts.Password must send it from {nameof(LoopbackPeer)}.");
    }

    private static HttpRequestMessage Request(HttpMethod method, string url, string peer, params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add(AuthFlowFactory.ConnectionAddressHeader, peer);
        foreach (var (name, value) in headers)
            request.Headers.Add(name, value);
        return request;
    }

    private static async Task<HttpResponseMessage> SignInAsync(
        AuthBrowser browser, string loginName, string password, string peer, params (string Name, string Value)[] headers)
    {
        var page = await browser.SendAsync(Request(HttpMethod.Get, "/auth/login", peer, headers));
        page.StatusCode.ShouldBe(HttpStatusCode.OK);
        var post = Request(HttpMethod.Post, "/auth/password/login", peer, headers);
        post.Content = new FormUrlEncodedContent(
        [
            KeyValuePair.Create("state", PasswordPeople.StateIn(await page.Content.ReadAsStringAsync())),
            KeyValuePair.Create("loginName", loginName),
            KeyValuePair.Create("password", password),
        ]);
        return await browser.SendAsync(post);
    }
}
