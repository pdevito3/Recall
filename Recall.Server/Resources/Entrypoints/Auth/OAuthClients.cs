namespace Recall.Server.Resources.Entrypoints.Auth;

using Recall.Server.Auth;
using Recall.Server.Auth.Entities;
using Recall.Server.Domain.ConnectedApps;
using Recall.Server.Resources.Entrypoints.Jobs;

/// <summary>An authorization request that passed each check of OA-2 and OA-3.</summary>
public sealed record ConsentRequest(ConnectedApp Client, string RedirectUri, string Challenge, string State)
{
    public override string ToString() => $"[authorize request of {Client.ClientId}]";

    /// <summary>The query of the request, so the login page can return to it and the consent form can post it.</summary>
    public IReadOnlyList<(string Name, string Value)> Fields =>
    [
        ("response_type", "code"), ("client_id", Client.ClientId), ("redirect_uri", RedirectUri),
        ("code_challenge", Challenge), ("code_challenge_method", "S256"), ("state", State),
    ];

    public string RedirectWith(params (string Name, string Value)[] values) => OAuthRedirect.With(RedirectUri, values);

    /// <summary>
    /// Reads the values of OA-2 and OA-3 with <paramref name="value"/>, which gives null for a missing or a repeated name.
    /// <paramref name="client"/> is the connected app of the <c>client_id</c>, or null when no Admin added one. A redirect is safe only
    /// after its client allows it, so a bad client or redirect gives <see cref="AuthorizeParse.NoClient"/>.
    /// </summary>
    public static AuthorizeParse Parse(Func<string, string?> value, ConnectedApp? client, string origin)
    {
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
