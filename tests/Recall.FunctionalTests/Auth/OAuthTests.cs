namespace Recall.FunctionalTests.Auth;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Recall.Server.Auth;
using Recall.Server.Auth.Entities;
using Recall.Server.Domain.ConnectedApps;
using Recall.Server.Domain.Users;
using Recall.Server.Resources.Entrypoints.Auth;
using Shouldly;

/// <summary>An MCP client that signs in to Recall with OAuth (docs/specs/oauth-for-mcp-clients.md).</summary>
public class OAuthTests
{
    private const string Authorize = "/oauth/authorize";
    private const string Token = "/oauth/token";
    private const string Loopback = "http://127.0.0.1:2233/callback";

    private static AuthFlowFactory Host => AuthHosts.Open;

    private static readonly string[] Loopbacks = ["http://127.0.0.1/callback", "http://[::1]/callback", "http://localhost/callback"];
    private static readonly string[] HostedCallback = ["https://claude.ai/api/mcp/auth_callback"];

    /// <summary>The apps that these tests sign in with, as an Admin adds them (OA-2). A client ID with no row gets no sign-in.</summary>
    [Before(Class)]
    public static async Task AddAppsAsync()
    {
        foreach (var host in new[] { AuthHosts.Open, AuthHosts.Password })
        {
            await host.WithDatabaseAsync(async db =>
            {
                foreach (var (id, name, uris) in new[]
                {
                    ("claude-code", "Claude Code", Loopbacks),
                    ("claude-desktop", "Claude Desktop", Loopbacks),
                    ("claude-ai", "Claude", HostedCallback),
                })
                {
                    if (!await db.ConnectedApps.AnyAsync(a => a.ClientId == id))
                        db.ConnectedApps.Add(ConnectedApp.Add(id, new ConnectedAppForm(name, uris), TimeProvider.System.GetUtcNow()));
                }
                return await db.SaveChangesAsync();
            });
        }
    }

    private sealed record App(string ClientId, string Redirect, string Verifier, string State)
    {
        public static App New(string clientId = "claude-code", string redirect = Loopback) => new(clientId, redirect, Secrets.New(), Secrets.New());

        public List<(string Name, string Value)> Fields =>
        [
            ("response_type", "code"), ("client_id", ClientId), ("redirect_uri", Redirect),
            ("code_challenge", Pkce.ChallengeOf(Verifier)), ("code_challenge_method", "S256"), ("state", State),
        ];

        public string AuthorizeUrl(params (string Name, string Value)[] overrides)
        {
            var fields = Fields.Where(f => overrides.All(o => o.Name != f.Name)).Concat(overrides).Where(f => f.Value.Length > 0);
            return Authorize + "?" + string.Join('&', fields.Select(f => $"{f.Name}={Uri.EscapeDataString(f.Value)}"));
        }
    }

    private static Task<HttpResponseMessage> PostConsentAsync(AuthBrowser browser, App app, string decision, string journal = "none", string? origin = "http://localhost",
        params string[] permissions)
    {
        IEnumerable<(string Name, string Value)> fields = [.. app.Fields, ("decision", decision), ("journal", journal), .. permissions.Select(p => ("permission", p))];
        var request = new HttpRequestMessage(HttpMethod.Post, Authorize)
        {
            Content = new FormUrlEncodedContent(fields.Select(f => KeyValuePair.Create(f.Name, f.Value))),
        };
        if (origin is not null)
            request.Headers.Add("Origin", origin);
        return browser.SendAsync(request);
    }

    private const string Apps = "/api/v1/connected-apps";

    private static async Task<HttpResponseMessage> ApiAsync(AuthBrowser browser, HttpMethod method, string url, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("X-CSRF", "1");
        request.Headers.Add(PageUserCheck.Header, await browser.UserOfSessionAsync());
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await browser.SendAsync(request);
    }

    private static Dictionary<string, string> QueryOf(Uri location)
        => QueryHelpers.ParseQuery(location.Query).ToDictionary(pair => pair.Key, pair => pair.Value.ToString());

    private static Task<HttpResponseMessage> RedeemAsync(AuthBrowser browser, App app, string code, string? clientId = null)
        => browser.PostFormAsync(Token,
        [
            ("grant_type", "authorization_code"), ("code", code), ("code_verifier", app.Verifier),
            ("redirect_uri", app.Redirect), ("client_id", clientId ?? app.ClientId),
        ]);

    private static async Task<string> IssuerAsync(AuthBrowser browser)
    {
        var metadata = await browser.GetAsync("/.well-known/oauth-authorization-server");
        return (await metadata.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("issuer").GetString()!;
    }

    /// <summary>A signed-in admin who allows the app, and the code that the app gets.</summary>
    private static async Task<(AuthBrowser Browser, PatPerson Admin, string Code)> AllowAsync(
        App app, string journal = "none", string? admitClient = null, params string[] permissions)
    {
        var (admin, _) = await PatPeople.AddTenantAsync(Host);
        var browser = new AuthBrowser(Host);
        await browser.LoginWebAsync(admin.Subject);
        if (admitClient is not null)
            (await ApiAsync(browser, HttpMethod.Post, Apps, new { clientId = admitClient, name = "My agent", redirectUris = Loopbacks })).EnsureSuccessStatusCode();
        var allowed = await PostConsentAsync(browser, app, "allow", journal, permissions: permissions);
        allowed.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var query = QueryOf(allowed.Headers.Location!);
        query["state"].ShouldBe(app.State);
        return (browser, admin, query["code"]);
    }

    [Test]
    [Property("Rule", "OA-1")]
    public async Task the_metadata_names_recall_as_the_first_authorization_server_of_both_mcp_paths_and_a_401_names_the_metadata()
    {
        // Arrange
        using var browser = new AuthBrowser(AuthHosts.Password);

        // Act
        var issuer = await IssuerAsync(browser);
        var server = await (await browser.GetAsync("/.well-known/oauth-authorization-server")).Content.ReadFromJsonAsync<JsonElement>();
        var mcp = await (await browser.GetAsync("/.well-known/oauth-protected-resource/mcp")).Content.ReadFromJsonAsync<JsonElement>();
        var jobs = await (await browser.GetAsync("/.well-known/oauth-protected-resource/backwave-mcp")).Content.ReadFromJsonAsync<JsonElement>();
        var mcpChallenge = await browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(new { }) });
        var jobChallenge = await browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/backwave-mcp") { Content = JsonContent.Create(new { }) });
        var apiChallenge = await browser.GetAsync("/api/v1/tenants");

        // Assert
        server.GetProperty("authorization_endpoint").GetString().ShouldBe(issuer + Authorize);
        server.GetProperty("token_endpoint").GetString().ShouldBe(issuer + Token);
        server.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(e => e.GetString()).ShouldBe(["S256"]);
        server.GetProperty("token_endpoint_auth_methods_supported").EnumerateArray().Select(e => e.GetString()).ShouldBe(["none"]);
        mcp.GetProperty("resource").GetString().ShouldBe(issuer + "/mcp");
        mcp.GetProperty("authorization_servers")[0].GetString().ShouldBe(issuer);
        jobs.GetProperty("resource").GetString().ShouldBe(issuer + "/backwave-mcp");
        jobs.GetProperty("authorization_servers")[0].GetString().ShouldBe(issuer);
        mcpChallenge.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        mcpChallenge.Headers.WwwAuthenticate.ToString().ShouldBe($"Bearer resource_metadata=\"{issuer}/.well-known/oauth-protected-resource/mcp\"");
        jobChallenge.Headers.WwwAuthenticate.ToString().ShouldBe($"Bearer resource_metadata=\"{issuer}/.well-known/oauth-protected-resource/backwave-mcp\"");
        apiChallenge.Headers.WwwAuthenticate.ToString().ShouldBe("Bearer");
    }

    [Test]
    [Property("Rule", "OA-2")]
    [Arguments("unknown-app", Loopback)]
    [Arguments("claude-code", "http://192.168.1.10:2233/callback")]
    [Arguments("claude-code", "https://evil.test/callback")]
    [Arguments("claude-ai", Loopback)]
    [Arguments("claude-ai", "https://claude.ai/api/mcp/auth_callback/x")]
    public async Task an_unknown_client_or_a_redirect_that_its_client_does_not_allow_gets_an_error_page_and_no_redirect(string clientId, string redirect)
    {
        // Arrange
        using var browser = new AuthBrowser(Host);

        // Act
        var response = await browser.GetAsync(App.New(clientId, redirect).AuthorizeUrl());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Headers.Location.ShouldBeNull();
        (await response.Content.ReadAsStringAsync()).ShouldContain(AuthPages.UnknownOAuthClientMessage);
    }

    [Test]
    [Property("Rule", "OA-2")]
    [Arguments("claude-code", "http://localhost:51234/callback")]
    [Arguments("claude-desktop", "http://127.0.0.1:53280/callback")]
    [Arguments("claude-desktop", "http://[::1]:53280/callback")]
    [Arguments("claude-ai", "https://claude.ai/api/mcp/auth_callback")]
    public async Task a_known_client_with_a_redirect_that_it_allows_gets_the_consent_page(string clientId, string redirect)
    {
        // Arrange
        var (admin, _) = await PatPeople.AddTenantAsync(Host);
        using var browser = new AuthBrowser(Host);
        await browser.LoginWebAsync(admin.Subject);

        // Act
        var response = await browser.GetAsync(App.New(clientId, redirect).AuthorizeUrl());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldContain($"action=\"{Authorize}\"");
    }

    [Test]
    [Property("Rule", "OA-3")]
    [Arguments("code_challenge_method", "plain", "invalid_request")]
    [Arguments("code_challenge", "", "invalid_request")]
    [Arguments("response_type", "token", "unsupported_response_type")]
    [Arguments("resource", "https://elsewhere.test/mcp", "invalid_target")]
    public async Task a_bad_authorization_request_redirects_to_the_client_with_the_error_and_the_state(string name, string value, string error)
    {
        // Arrange
        using var browser = new AuthBrowser(Host);
        var app = App.New();

        // Act
        var response = await browser.GetAsync(app.AuthorizeUrl((name, value)));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.GetLeftPart(UriPartial.Path).ShouldBe(Loopback);
        var query = QueryOf(response.Headers.Location!);
        query["error"].ShouldBe(error);
        query["state"].ShouldBe(app.State);
    }

    [Test]
    [Property("Rule", "OA-3")]
    public async Task a_resource_of_this_server_passes()
    {
        // Arrange
        var (admin, _) = await PatPeople.AddTenantAsync(Host);
        using var browser = new AuthBrowser(Host);
        await browser.LoginWebAsync(admin.Subject);
        var issuer = await IssuerAsync(browser);

        // Act
        var response = await browser.GetAsync(App.New().AuthorizeUrl(("resource", issuer + "/mcp")));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    [Property("Rule", "OA-4")]
    public async Task with_no_session_the_request_loads_again_from_recall_then_goes_to_the_login_and_a_post_needs_the_session_and_the_origin()
    {
        // Arrange
        var (admin, _) = await PatPeople.AddTenantAsync(Host);
        using var visitor = new AuthBrowser(Host);
        using var person = new AuthBrowser(Host);
        await person.LoginWebAsync(admin.Subject);
        var app = App.New();

        // Act
        var first = await visitor.GetAsync(app.AuthorizeUrl());
        var again = await visitor.GetAsync(app.AuthorizeUrl() + "&again=1");
        var postWithNoSession = await PostConsentAsync(visitor, app, "allow");
        var postWithNoOrigin = await PostConsentAsync(person, app, "allow", origin: null);
        var postFromAnotherOrigin = await PostConsentAsync(person, app, "allow", origin: "http://other.localhost");

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await first.Content.ReadAsStringAsync()).ShouldContain("again=1");
        again.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var login = again.Headers.Location!.OriginalString;
        login.ShouldStartWith($"{AuthRoutes.Login}?returnUrl=");
        Uri.UnescapeDataString(login[(login.IndexOf('=') + 1)..]).ShouldBe(app.AuthorizeUrl());
        foreach (var refused in new[] { postWithNoSession, postWithNoOrigin, postFromAnotherOrigin })
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            refused.Headers.Location.ShouldBeNull();
        }
    }

    [Test]
    [Property("Rule", "OA-5")]
    public async Task the_consent_page_offers_only_what_the_person_holds_and_deny_or_a_grant_beyond_it_gives_no_code()
    {
        // Arrange
        var host = Host;
        var tenantId = (await PatPeople.AddTenantAsync(host)).Admin.TenantId;
        var member = await PatPeople.AddPersonAsync(host, tenantId, [], Permission.ReadUsers());
        using var browser = new AuthBrowser(host);
        await browser.LoginWebAsync(member.Subject);
        var app = App.New();

        // Act
        var page = await (await browser.GetAsync(app.AuthorizeUrl())).Content.ReadAsStringAsync();
        var denied = await PostConsentAsync(browser, app, "deny");
        var beyond = await PostConsentAsync(browser, app, "allow", permissions: Permission.ManageTenant().Value);
        var codes = await host.WithDatabaseAsync(db => db.Set<AppCode>().CountAsync(c => c.UserId == member.UserId));

        // Assert
        page.ShouldContain(AuthPages.ConsentMessage("Claude Code", "Ada Lovelace"));
        page.ShouldContain($"value=\"{Permission.ReadUsers().Value}\"");
        page.ShouldNotContain($"value=\"{Permission.ManageTenant().Value}\"");
        page.ShouldNotContain("job_tools");
        denied.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var deniedQuery = QueryOf(denied.Headers.Location!);
        deniedQuery["error"].ShouldBe("access_denied");
        deniedQuery["state"].ShouldBe(app.State);
        deniedQuery.ShouldNotContainKey("code");
        beyond.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        codes.ShouldBe(0);
    }

    [Test]
    [Property("Rule", "OA-6")]
    public async Task a_code_redeems_once_only_at_oauth_token_with_its_client_and_a_native_code_does_not_redeem_there()
    {
        // Arrange
        var app = App.New();
        var (browser, admin, code) = await AllowAsync(app);
        var (_, _, otherCode) = await AllowAsync(app);
        var (_, _, nativeCandidate) = await AllowAsync(app);
        var native = NativeApp.New();
        var nativeCode = await browser.PendingCodeAsync(native, admin.Subject);

        // Act
        var wrongClient = await RedeemAsync(browser, app, otherCode, clientId: "claude-desktop");
        var atAuthToken = await browser.ExchangeAsync(nativeCandidate, app.Verifier, app.Redirect);
        var nativeHere = await browser.PostFormAsync(Token,
            [("grant_type", "authorization_code"), ("code", nativeCode), ("code_verifier", native.Verifier), ("redirect_uri", native.Redirect), ("client_id", "claude-code")]);
        var first = await RedeemAsync(browser, app, code);
        var second = await RedeemAsync(browser, app, code);

        // Assert
        (await AuthBrowser.ErrorOf(wrongClient)).ShouldBe("invalid_grant");
        (await AuthBrowser.ErrorOf(atAuthToken)).ShouldBe("invalid_grant");
        (await AuthBrowser.ErrorOf(nativeHere)).ShouldBe("invalid_grant");
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AuthBrowser.ErrorOf(second)).ShouldBe("invalid_grant");
        browser.Dispose();
    }

    [Test]
    [Property("Rule", "OA-7")]
    public async Task the_token_is_a_short_pat_with_a_refresh_token_that_rotates_and_a_replay_ends_the_sign_in()
    {
        // Arrange
        var app = App.New();
        var (browser, _, code) = await AllowAsync(app);

        // Act
        var first = await AuthBrowser.TokensOf(await RedeemAsync(browser, app, code));
        var nativeRefresh = await browser.RefreshAsync(first.RefreshToken);
        var second = await AuthBrowser.TokensOf(await browser.PostFormAsync(Token, [("grant_type", "refresh_token"), ("refresh_token", first.RefreshToken)]));
        var secondWorks = await browser.GetAsync("/auth/me", authorization: $"Bearer {second.AccessToken}");
        var replay = await browser.PostFormAsync(Token, [("grant_type", "refresh_token"), ("refresh_token", first.RefreshToken)]);
        var afterReplay = await browser.GetAsync("/auth/me", authorization: $"Bearer {second.AccessToken}");

        // Assert
        first.AccessToken.ShouldStartWith("rcl_pat_");
        first.RefreshToken.ShouldStartWith("rcl_rt_");
        first.ExpiresIn.ShouldBeInRange(890, 900);
        (await AuthBrowser.ErrorOf(nativeRefresh)).ShouldBe("invalid_grant");
        second.AccessToken.ShouldNotBe(first.AccessToken);
        secondWorks.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AuthBrowser.ErrorOf(replay)).ShouldBe("invalid_grant");
        afterReplay.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        browser.Dispose();
    }

    [Test]
    [Property("Rule", "OA-8")]
    public async Task the_token_lists_only_the_tools_of_its_grant()
    {
        // Arrange
        var manageApp = App.New();
        var plainApp = App.New();
        var (browser, _, manageCode) = await AllowAsync(manageApp, "read", null, Permission.ManageTenant().Value);
        var plainCode = QueryOf((await PostConsentAsync(browser, plainApp, "allow")).Headers.Location!)["code"];

        // Act
        var manage = await AuthBrowser.TokensOf(await RedeemAsync(browser, manageApp, manageCode));
        var plain = await AuthBrowser.TokensOf(await RedeemAsync(browser, plainApp, plainCode));
        var manageTools = await ToolsOfAsync(manage.AccessToken);
        var plainTools = await ToolsOfAsync(plain.AccessToken);

        // Assert
        manageTools.ShouldContain("update_tenant");
        manageTools.ShouldContain("list_import_entries");
        plainTools.ShouldContain("get_tenant");
        plainTools.ShouldNotContain("update_tenant");
        plainTools.ShouldNotContain("list_import_entries");
        browser.Dispose();
    }

    [Test]
    [Property("Rule", "OA-9")]
    public async Task the_connected_app_is_in_the_token_list_under_its_client_name_and_a_revoke_ends_it()
    {
        // Arrange
        var app = App.New();
        var (browser, admin, code) = await AllowAsync(app);
        var tokens = await AuthBrowser.TokensOf(await RedeemAsync(browser, app, code));

        // Act
        var list = await (await browser.GetAsync("/api/v1/personal-access-tokens", csrf: true)).Content.ReadFromJsonAsync<JsonElement>();
        var row = list.EnumerateArray().ShouldHaveSingleItem();
        var revokeRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/personal-access-tokens/{row.GetProperty("id").GetString()}/revoke");
        revokeRequest.Headers.Add("X-CSRF", "1");
        revokeRequest.Headers.Add(PageUserCheck.Header, admin.UserId);
        var revoke = await browser.SendAsync(revokeRequest);
        var after = await browser.GetAsync("/auth/me", authorization: $"Bearer {tokens.AccessToken}");
        var refresh = await browser.PostFormAsync(Token, [("grant_type", "refresh_token"), ("refresh_token", tokens.RefreshToken)]);
        var actions = await Host.WithDatabaseAsync(db => db.AuditEntries.IgnoreQueryFilters()
            .CountAsync(e => e.EntityId == admin.UserId && e.Action == "access_token_created"));

        // Assert
        row.GetProperty("name").GetString().ShouldBe("Claude Code");
        revoke.StatusCode.ShouldBe(HttpStatusCode.NoContent, await revoke.Content.ReadAsStringAsync());
        after.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await AuthBrowser.ErrorOf(refresh)).ShouldBe("invalid_grant");
        actions.ShouldBe(1);
        browser.Dispose();
    }

    private static async Task<List<string>> ToolsOfAsync(string accessToken)
    {
        using var client = PatPeople.ClientWith(Host, accessToken);
        await using var mcp = await PatPeople.McpAsync(client);
        return (await mcp.ListToolsAsync()).Select(tool => tool.Name).ToList();
    }

    [Test]
    [Property("Rule", "OA-10")]
    [Property("Rule", "OA-2")]
    public async Task an_admin_adds_an_app_and_only_then_it_gets_the_consent_page_and_a_member_without_the_permission_cannot()
    {
        // Arrange
        var host = Host;
        var (admin, _) = await PatPeople.AddTenantAsync(host);
        var member = await PatPeople.AddPersonAsync(host, admin.TenantId, [], Permission.ReadUsers());
        using var adminBrowser = new AuthBrowser(host);
        await adminBrowser.LoginWebAsync(admin.Subject);
        using var memberBrowser = new AuthBrowser(host);
        await memberBrowser.LoginWebAsync(member.Subject);
        var clientId = "app-" + Guid.NewGuid().ToString("N")[..12];
        var app = App.New(clientId, "http://127.0.0.1:41234/cb");
        var body = new { clientId, name = "My agent", redirectUris = new[] { "http://127.0.0.1/cb", "https://agent.example/cb" } };

        // Act
        var before = await adminBrowser.GetAsync(app.AuthorizeUrl());
        var byMember = await ApiAsync(memberBrowser, HttpMethod.Post, Apps, body);
        var added = await ApiAsync(adminBrowser, HttpMethod.Post, Apps, body);
        var again = await ApiAsync(adminBrowser, HttpMethod.Post, Apps, body);
        var after = await adminBrowser.GetAsync(app.AuthorizeUrl());
        var otherPath = await adminBrowser.GetAsync(App.New(clientId, "http://127.0.0.1:41234/other").AuthorizeUrl());
        var list = await (await ApiAsync(adminBrowser, HttpMethod.Get, Apps)).Content.ReadFromJsonAsync<JsonElement>();
        var memberList = await ApiAsync(memberBrowser, HttpMethod.Get, Apps);
        var actions = await host.WithDatabaseAsync(db => db.AuditEntries.IgnoreQueryFilters().CountAsync(e => e.Action == "connected_app_added" && e.Data.Contains(clientId)));

        // Assert
        before.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        byMember.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        added.StatusCode.ShouldBe(HttpStatusCode.OK, await added.Content.ReadAsStringAsync());
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        after.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await after.Content.ReadAsStringAsync()).ShouldContain(AuthPages.ConsentMessage("My agent", "Ada Lovelace"));
        otherPath.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        list.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("clientId").GetString()).ShouldContain(clientId);
        list.GetProperty("presets").EnumerateArray().Select(p => p.GetProperty("clientId").GetString()).ShouldBe(["claude", "codex", "vscode"]);
        list.GetProperty("mcpUrl").GetString().ShouldEndWith("/mcp");
        memberList.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        actions.ShouldBe(1);
    }

    [Test]
    [Property("Rule", "OA-9")]
    [Property("Rule", "OA-10")]
    public async Task a_change_of_an_app_keeps_its_sign_ins_and_a_delete_ends_them_and_its_codes()
    {
        // Arrange
        var clientId = "app-" + Guid.NewGuid().ToString("N")[..12];
        var app = App.New(clientId);
        var (browser, _, code) = await AllowAsync(app, admitClient: clientId);
        var tokens = await AuthBrowser.TokensOf(await RedeemAsync(browser, app, code));
        var unused = QueryOf((await PostConsentAsync(browser, app, "allow")).Headers.Location!)["code"];
        var version = (await (await ApiAsync(browser, HttpMethod.Get, Apps)).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("items").EnumerateArray().Single(i => i.GetProperty("clientId").GetString() == clientId).GetProperty("version").GetUInt32();

        // Act
        var changed = await ApiAsync(browser, HttpMethod.Put, $"{Apps}/{clientId}", new { name = "Renamed", redirectUris = new[] { Loopback }, version });
        var afterChange = await browser.GetAsync("/auth/me", authorization: $"Bearer {tokens.AccessToken}");
        var deleted = await ApiAsync(browser, HttpMethod.Delete, $"{Apps}/{clientId}");
        var afterDelete = await browser.GetAsync("/auth/me", authorization: $"Bearer {tokens.AccessToken}");
        var refresh = await browser.PostFormAsync(Token, [("grant_type", "refresh_token"), ("refresh_token", tokens.RefreshToken)]);
        var redeem = await RedeemAsync(browser, app, unused);
        var authorize = await browser.GetAsync(app.AuthorizeUrl());

        // Assert
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync());
        afterChange.StatusCode.ShouldBe(HttpStatusCode.OK);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        afterDelete.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await AuthBrowser.ErrorOf(refresh)).ShouldBe("invalid_grant");
        (await AuthBrowser.ErrorOf(redeem)).ShouldBe("invalid_grant");
        authorize.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        browser.Dispose();
    }
}
