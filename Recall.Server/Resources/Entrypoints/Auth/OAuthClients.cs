namespace Recall.Server.Resources.Entrypoints.Auth;

using System.Globalization;
using System.Text.RegularExpressions;
using Recall.Server.Auth;
using Recall.Server.Auth.Entities;
using Recall.Server.Resources.Entrypoints.Jobs;

/// <summary>A public OAuth client that Recall knows. A null <paramref name="Callback"/> takes a loopback redirect on any port.</summary>
public sealed record OAuthClient(string Id, string DisplayName, string? Callback)
{
    public bool Allows(string redirectUri) => Callback is null ? OAuthClients.IsLoopback(redirectUri) : redirectUri == Callback;
}

/// <summary>The clients of OA-2. A client with no entry here gets no sign-in.</summary>
public static partial class OAuthClients
{
    /// <summary>The callback of the hosted Claude apps: claude.ai, Desktop, and mobile.</summary>
    public const string ClaudeAiCallback = "https://claude.ai/api/mcp/auth_callback";

    public static IReadOnlyList<OAuthClient> All { get; } =
    [
        new("claude-code", "Claude Code", null),
        new("claude-desktop", "Claude Desktop", null),
        new("claude-ai", "Claude", ClaudeAiCallback),
    ];

    public static OAuthClient? Find(string? id) => All.FirstOrDefault(client => client.Id == id);

    // RFC 8252 section 7.3, with localhost too, because Claude Code sends it.
    public static bool IsLoopback(string redirectUri)
    {
        var match = LoopbackPattern().Match(redirectUri);
        return match.Success && int.Parse(match.Groups["port"].ValueSpan, CultureInfo.InvariantCulture) <= ushort.MaxValue;
    }

    [GeneratedRegex(@"\Ahttp://(?:127\.0\.0\.1|\[::1\]|localhost):(?<port>[1-9][0-9]{0,4})(?:/[A-Za-z0-9._~/-]*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex LoopbackPattern();
}

/// <summary>An authorization request that passed each check of OA-2 and OA-3.</summary>
public sealed record ConsentRequest(OAuthClient Client, string RedirectUri, string Challenge, string State)
{
    public override string ToString() => $"[authorize request of {Client.Id}]";

    /// <summary>The query of the request, so the login page can return to it and the consent form can post it.</summary>
    public IReadOnlyList<(string Name, string Value)> Fields =>
    [
        ("response_type", "code"), ("client_id", Client.Id), ("redirect_uri", RedirectUri),
        ("code_challenge", Challenge), ("code_challenge_method", "S256"), ("state", State),
    ];

    public string RedirectWith(params (string Name, string Value)[] values) => OAuthRedirect.With(RedirectUri, values);

    /// <summary>
    /// Reads the values of OA-2 and OA-3 with <paramref name="value"/>, which gives null for a missing or a repeated name. A redirect is
    /// safe only after its client allows it, so a bad client or redirect gives <see cref="AuthorizeParse.NoClient"/>.
    /// </summary>
    public static AuthorizeParse Parse(Func<string, string?> value, string origin)
    {
        var client = OAuthClients.Find(value("client_id"));
        if (client is null || value("redirect_uri") is not { Length: <= LoginAttempt.NativeRedirectMaxLength } redirect || !client.Allows(redirect))
            return new AuthorizeParse.NoClient();

        if (value("state") is not { } state || !IsClientState(state))
            return new AuthorizeParse.Refused(OAuthRedirect.With(redirect, ("error", "invalid_request")));
        if (value("response_type") != "code")
            return new AuthorizeParse.Refused(OAuthRedirect.With(redirect, ("error", "unsupported_response_type"), ("state", state)));
        if (value("code_challenge_method") != "S256" || value("code_challenge") is not { } challenge || !Secrets.IsExactlyOneSecret(challenge))
            return new AuthorizeParse.Refused(OAuthRedirect.With(redirect, ("error", "invalid_request"), ("state", state)));
        if (value("resource") is { } resource && resource != origin + EntrypointRegistration.McpPath && resource != origin + JobMcp.Path)
            return new AuthorizeParse.Refused(OAuthRedirect.With(redirect, ("error", "invalid_target"), ("state", state)));

        return new AuthorizeParse.Valid(new ConsentRequest(client, redirect, challenge, state));
    }

    // RFC 6749 appendix A.5: VSCHAR, as the state of the native app.
    private static bool IsClientState(string state)
        => state.Length is > 0 and <= LoginAttempt.NativeStateMaxLength && state.All(c => c is >= '\x20' and <= '\x7E');
}

public abstract record AuthorizeParse
{
    public sealed record Valid(ConsentRequest Request) : AuthorizeParse;

    /// <summary>A request whose redirect is safe, with the error in its query.</summary>
    public sealed record Refused(string Location) : AuthorizeParse
    {
        public override string ToString() => "[refused authorize request]";
    }

    public sealed record NoClient : AuthorizeParse;
}

public static class OAuthRedirect
{
    public static string With(string redirectUri, params (string Name, string Value)[] values)
        => redirectUri + "?" + string.Join('&', values.Select(pair => $"{pair.Name}={Uri.EscapeDataString(pair.Value)}"));
}
