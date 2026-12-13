namespace Recall.Server.Domain.ConnectedApps;

using System.Globalization;
using System.Text.RegularExpressions;
using Auth.Entities;
using Exceptions;

/// <summary>
/// An MCP client that an Admin let sign in to Recall with OAuth (spec <c>oauth-for-mcp-clients.md</c>, OA-2). It is install-wide, so it
/// has no tenant, and the audit log records each change as an action. Its client ID is its key, and it cannot change, so each code and
/// each sign-in of the app keeps naming it. Each change moves <see cref="Version"/>, the concurrency token of the row.
/// </summary>
[NotAudited("An install-wide row of settings. The audit log records each add, update, and delete as an action.")]
public sealed partial class ConnectedApp
{
    public const int ClientIdMaxLength = AppCode.ClientIdMaxLength;
    public const int NameMaxLength = AuthSession.NameMaxLength;
    public const int RedirectUriMaxLength = LoginAttempt.NativeRedirectMaxLength;
    public const int MaxRedirectUris = 10;

    // The URIs one to a line.
    public const int RedirectUrisMaxLength = MaxRedirectUris * (RedirectUriMaxLength + 1);

    public const string ClientIdInUseMessage = "Another app uses this client ID. Pick another.";

    public const string ClientIdField = "clientId";
    public const string NameField = "name";
    public const string RedirectUrisField = "redirectUris";

    private ConnectedApp()
    {
    }

    public string ClientId { get; private set; } = default!;
    public string Name { get; private set; } = default!;

    /// <summary>The redirect URIs, one to a line. <see cref="RedirectUriList"/> reads them.</summary>
    public string RedirectUris { get; private set; } = default!;

    public DateTimeOffset CreatedAt { get; private set; }
    public uint Version { get; private set; }

    public IReadOnlyList<string> RedirectUriList => RedirectUris.Split('\n');

    public static ConnectedApp Add(string? clientId, ConnectedAppForm form, DateTimeOffset now)
    {
        var app = new ConnectedApp { ClientId = ClientIdOf(clientId), CreatedAt = now, Version = 1 };
        app.Apply(form);
        return app;
    }

    public void Update(ConnectedAppForm form, uint version)
    {
        if (version != Version)
            throw new StaleVersionException();

        Apply(form);
        Version++;
    }

    /// <summary>
    /// A redirect of an authorization request matches a URI of the app exactly. A loopback URI of the app matches on any port, because a
    /// native app takes a free port when it starts (RFC 8252 section 7.3).
    /// </summary>
    public bool Allows(string redirectUri) => RedirectUriList.Any(allowed => Matches(allowed, redirectUri));

    public static bool Matches(string allowed, string redirectUri)
    {
        if (string.Equals(allowed, redirectUri, StringComparison.Ordinal))
            return true;

        var a = LoopbackPattern().Match(allowed);
        var r = LoopbackPattern().Match(redirectUri);
        return a.Success && r.Success
            && a.Groups["host"].Value == r.Groups["host"].Value
            && a.Groups["path"].Value == r.Groups["path"].Value
            && PortIsValid(r);
    }

    private static string ClientIdOf(string? clientId)
    {
        ValidationException.ThrowWhenNullOrWhitespace(clientId, ClientIdField, "Give the app a client ID. The app sends it when it signs in.");
        ValidationException.Must(
            clientId!.Length <= ClientIdMaxLength && clientId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'),
            ClientIdField,
            $"A client ID can have no more than {ClientIdMaxLength} letters, digits, dots, dashes, or underscores.");
        return clientId;
    }

    private void Apply(ConnectedAppForm form)
    {
        ValidationException.ThrowWhenNullOrWhitespace(form.Name, NameField, "Give the app a name. The consent page and the token list show it.");
        var name = form.Name!.Trim();
        ValidationException.ThrowWhenLongerThan(name, NameMaxLength, NameField, $"A name can have no more than {NameMaxLength} characters.");
        ValidationException.ThrowWhenHasCharacterNotStorable(name, NameField, "The name has a character that is not allowed.");

        var uris = (form.RedirectUris ?? []).Select(uri => uri?.Trim()).Where(uri => !string.IsNullOrEmpty(uri)).Distinct(StringComparer.Ordinal).ToList();
        ValidationException.Must(uris.Count > 0, RedirectUrisField, "Give at least one redirect URI. The app gives it in its docs.");
        ValidationException.Must(uris.Count <= MaxRedirectUris, RedirectUrisField, $"An app can have no more than {MaxRedirectUris} redirect URIs.");
        foreach (var uri in uris)
            ValidationException.Must(IsRedirectUri(uri!), RedirectUrisField, RedirectUriMessage(uri!));

        Name = name;
        RedirectUris = string.Join('\n', uris);
    }

    private static string RedirectUriMessage(string uri)
        => $"{(uri.Length > 60 ? uri[..60] + "…" : uri)} is not a redirect URI that Recall takes. Give an https:// URI, or an http:// URI on 127.0.0.1, [::1], or localhost.";

    /// <summary>An https URI, or an http URI on a loopback address (RFC 8252 section 7.3), with no fragment (RFC 6749 section 3.1.2).</summary>
    private static bool IsRedirectUri(string uri)
    {
        if (uri.Length > RedirectUriMaxLength || !uri.All(c => c is > ' ' and < '\u007f') || uri.Contains('#')
            || !Uri.TryCreate(uri, UriKind.Absolute, out var parsed))
            return false;

        return parsed.Scheme switch
        {
            "https" => parsed.Host.Length > 0,
            "http" => LoopbackPattern().Match(uri) is { Success: true } m && (!m.Groups["port"].Success || PortIsValid(m)),
            _ => false,
        };
    }

    private static bool PortIsValid(Match loopback)
        => loopback.Groups["port"].Success && int.Parse(loopback.Groups["port"].ValueSpan, CultureInfo.InvariantCulture) <= ushort.MaxValue;

    // A port is optional in a URI of the app, and needed in the redirect of a request.
    [GeneratedRegex(@"\Ahttp://(?<host>127\.0\.0\.1|\[::1\]|localhost)(?::(?<port>[1-9][0-9]{0,4}))?(?<path>/[A-Za-z0-9._~/-]*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex LoopbackPattern();

    public override string ToString() => $"[connected app {ClientId}]";
}

/// <summary>The fields of the add and the update form. The client ID is fixed, so it is not a field of the form.</summary>
public sealed record ConnectedAppForm(string? Name, IReadOnlyList<string?>? RedirectUris);
