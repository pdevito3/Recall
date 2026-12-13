namespace Recall.UnitTests.Domain.ConnectedApps;

using Recall.Server.Domain.ConnectedApps;
using Recall.Server.Exceptions;
using Shouldly;

public class ConnectedAppTests
{
    private static ConnectedApp App(params string[] uris) => ConnectedApp.Add("app", new ConnectedAppForm("App", uris), DateTimeOffset.UnixEpoch);

    [Test]
    [Property("Rule", "OA-2")]
    [Arguments("http://127.0.0.1/callback", "http://127.0.0.1:53280/callback", true)]
    [Arguments("http://localhost/callback", "http://localhost:3118/callback", true)]
    [Arguments("http://127.0.0.1/", "http://127.0.0.1:33418/", true)]
    [Arguments("http://127.0.0.1:8080/callback", "http://127.0.0.1:9090/callback", true)]
    [Arguments("https://claude.ai/api/mcp/auth_callback", "https://claude.ai/api/mcp/auth_callback", true)]
    // A loopback URI matches on the port only: another host, another path, or no port is refused.
    [Arguments("http://127.0.0.1/callback", "http://localhost:53280/callback", false)]
    [Arguments("http://127.0.0.1/callback", "http://127.0.0.1:53280/callback/x", false)]
    [Arguments("http://127.0.0.1/callback", "http://127.0.0.1/callback/", false)]
    [Arguments("http://127.0.0.1/callback", "http://127.0.0.1:70000/callback", false)]
    [Arguments("http://127.0.0.1/callback", "http://192.168.1.10:53280/callback", false)]
    // An https URI matches only exactly.
    [Arguments("https://claude.ai/api/mcp/auth_callback", "https://claude.ai/api/mcp/auth_callback/x", false)]
    [Arguments("https://claude.ai/api/mcp/auth_callback", "https://claude.ai:8443/api/mcp/auth_callback", false)]
    public void a_redirect_matches_a_uri_of_the_app_exactly_or_on_another_loopback_port(string allowed, string redirect, bool matches)
    {
        // Arrange
        var app = App(allowed);

        // Act
        var allows = app.Allows(redirect);

        // Assert
        allows.ShouldBe(matches);
    }

    [Test]
    [Property("Rule", "OA-10")]
    [Arguments("http://app.example/callback")]
    [Arguments("javascript:alert(1)")]
    [Arguments("com.example.app:/callback")]
    [Arguments("https://app.example/callback#x")]
    [Arguments("http://10.0.0.1/callback")]
    [Arguments("not a uri")]
    public void a_redirect_uri_that_is_not_https_or_loopback_http_is_refused(string uri)
    {
        // Act
        var add = () => App(uri);

        // Assert
        add.ShouldThrow<ValidationException>().Property.ShouldBe(ConnectedApp.RedirectUrisField);
    }

    [Test]
    [Property("Rule", "OA-10")]
    [Arguments("")]
    [Arguments("has space")]
    [Arguments("slash/id")]
    public void a_client_id_with_other_characters_is_refused(string clientId)
    {
        // Act
        var add = () => ConnectedApp.Add(clientId, new ConnectedAppForm("App", ["https://app.example/cb"]), DateTimeOffset.UnixEpoch);

        // Assert
        add.ShouldThrow<ValidationException>().Property.ShouldBe(ConnectedApp.ClientIdField);
    }

    [Test]
    [Property("Rule", "OA-10")]
    public void an_app_needs_a_redirect_uri_and_blank_or_repeated_lines_are_dropped()
    {
        // Act
        var none = () => App(" ", "");
        var app = App("https://app.example/cb", " https://app.example/cb ", "", "http://127.0.0.1/cb");

        // Assert
        none.ShouldThrow<ValidationException>().Property.ShouldBe(ConnectedApp.RedirectUrisField);
        app.RedirectUriList.ShouldBe(["https://app.example/cb", "http://127.0.0.1/cb"]);
    }

    [Test]
    [Property("Rule", "OA-10")]
    public void each_preset_is_a_valid_app()
    {
        // Act
        var apps = ConnectedAppPresets.All.Select(p => ConnectedApp.Add(p.ClientId, new ConnectedAppForm(p.Name, [.. p.RedirectUris]), DateTimeOffset.UnixEpoch)).ToList();

        // Assert
        apps.Select(a => a.ClientId).ShouldBe(["claude", "codex", "vscode"]);
    }
}
