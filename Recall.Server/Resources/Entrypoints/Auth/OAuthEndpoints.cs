namespace Recall.Server.Resources.Entrypoints.Auth;

using System.Text.Json.Serialization;
using MediatR;
using Recall.Server.Auth;
using Recall.Server.Auth.Entities;
using Recall.Server.Domain.ConnectedApps.Features;
using Recall.Server.Domain.PersonalAccessTokens.Features;
using Recall.Server.Domain.Users;
using Recall.Server.Domain.Users.Features;
using Recall.Server.Resources.Entrypoints.Mcp;

/// <summary>
/// Recall as the authorization server of its MCP endpoints (ADR 0030, the spec <c>docs/specs/oauth-for-mcp-clients.md</c>). A client gets
/// a personal access token with a refresh token, through the web session of its person and a consent page.
/// </summary>
public static class OAuthEndpoints
{
    public sealed record AuthorizationServerMetadata(
        [property: JsonPropertyName("issuer")] string Issuer,
        [property: JsonPropertyName("authorization_endpoint")] string AuthorizationEndpoint,
        [property: JsonPropertyName("token_endpoint")] string TokenEndpoint,
        [property: JsonPropertyName("response_types_supported")] IReadOnlyList<string> ResponseTypesSupported,
        [property: JsonPropertyName("grant_types_supported")] IReadOnlyList<string> GrantTypesSupported,
        [property: JsonPropertyName("code_challenge_methods_supported")] IReadOnlyList<string> CodeChallengeMethodsSupported,
        [property: JsonPropertyName("token_endpoint_auth_methods_supported")] IReadOnlyList<string> TokenEndpointAuthMethodsSupported,
        [property: JsonPropertyName("authorization_response_iss_parameter_supported")] bool AuthorizationResponseIssParameterSupported);

    /// <summary>The query value that marks the second load of an authorize request, the one that the page of Recall starts.</summary>
    private const string SameSiteAgain = "again";

    public static void MapOAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(AuthRoutes.OAuthMetadata, Metadata).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet(AuthRoutes.OAuthAuthorize, AuthorizeAsync).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapPost(AuthRoutes.OAuthAuthorize, ConsentAsync).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapPost(AuthRoutes.OAuthToken, TokenAsync).AllowAnonymous().ExcludeFromDescription();
    }

    private static IResult Metadata(HttpRequest request, McpPublicOrigin origin)
    {
        var issuer = origin.Of(request);
        return Results.Json(new AuthorizationServerMetadata(
            issuer, issuer + AuthRoutes.OAuthAuthorize, issuer + AuthRoutes.OAuthToken,
            ["code"], ["authorization_code", "refresh_token"], ["S256"], ["none"], true), AuthJson.Http.AuthorizationServerMetadata);
    }

    private static async Task<IResult> AuthorizeAsync(
        HttpContext http, SessionStore store, McpPublicOrigin origin, IPermissionGuard permissionGuard, IOwnerGuard ownerGuard,
        ISender sender, CancellationToken cancellationToken)
    {
        var query = http.Request.Query;
        string? Value(string name) => query.TryGetValue(name, out var values) && values.Count == 1 ? values[0] : null;
        var client = await sender.Send(new FindConnectedApp.Query(Value("client_id")), cancellationToken);
        switch (ConsentRequest.Parse(Value, client, origin.Of(http.Request)))
        {
            case AuthorizeParse.Refused refused:
                return new AuthRedirect(refused.Location);
            case AuthorizeParse.Valid { Request: var request }:
                var self = AuthRoutes.OAuthAuthorize + "?" + string.Join('&', request.Fields.Select(f => $"{f.Name}={Uri.EscapeDataString(f.Value)}"));
                if (!await SignInAsync(http, store, cancellationToken))
                {
                    // The session cookie is Strict, so a load from the site of the app carries none. A load that this page starts does (OA-4).
                    return query.ContainsKey(SameSiteAgain)
                        ? new AuthRedirect($"{AuthRoutes.Login}?returnUrl={Uri.EscapeDataString(self)}")
                        : AuthPages.ContinueHere($"{self}&{SameSiteAgain}=1", "Connecting an app", "Recall is checking who is signed in on this browser.");
                }

                var member = await permissionGuard.RequireSignedInPersonAsync(cancellationToken);
                var person = await sender.Send(new GetCurrentUser.Query(), cancellationToken);
                var isOwner = await ownerGuard.CallerIfOwnerAsync(cancellationToken) is not null;
                var permissions = Permission.GetAll().Where(member.Permissions.Contains).Select(p => (p.Value, p.Words));
                return AuthPages.Consent(request.Client.Name, person.Name ?? person.Identifier, request.Fields, permissions, isOwner);
            default:
                return AuthPages.UnknownOAuthClient();
        }
    }

    private static async Task<IResult> ConsentAsync(
        HttpContext http, SessionStore store, McpPublicOrigin origin, IPermissionGuard permissionGuard, IOwnerGuard ownerGuard, ISender sender,
        CancellationToken cancellationToken)
    {
        // The Strict cookie keeps out a post from another site. The Origin check also keeps out another app on this site (OA-4).
        if (http.Request.Headers.Origin.ToString() != AuthRoutes.OriginOf(http.Request) || !await SignInAsync(http, store, cancellationToken))
            return AuthPages.Refused();

        var form = await AuthForm.ReadAsync(http.Request, cancellationToken);
        if (form is null)
            return AuthPages.BadRequest();

        var issuer = origin.Of(http.Request);
        var client = await sender.Send(new FindConnectedApp.Query(AuthForm.OneValue(form, "client_id")), cancellationToken);
        switch (ConsentRequest.Parse(name => AuthForm.OneValue(form, name), client, issuer))
        {
            case AuthorizeParse.Refused refused:
                return new AuthRedirect(refused.Location);
            case AuthorizeParse.Valid { Request: var request }:
                if (AuthForm.OneValue(form, "decision") != "allow")
                    return new AuthRedirect(request.RedirectWith(("error", "access_denied"), ("state", request.State), ("iss", issuer)));

                var member = await permissionGuard.RequireSignedInPersonAsync(cancellationToken);
                var journal = AuthForm.OneValue(form, "journal");
                var grant = await AddPersonalAccessToken.GrantOfAsync(
                    member, ownerGuard, [.. form["permission"].OfType<string>()], journal is "read" or "read_write", journal == "read_write",
                    AuthForm.OneValue(form, "job_tools") == "on", cancellationToken);
                var code = await store.AddAppCodeAsync(
                    member.UserId, SessionKindText.OAuth, request.RedirectUri, request.Challenge, request.State, cancellationToken, clientId: request.Client.ClientId, grant: grant);
                return new AuthRedirect(request.RedirectWith(("code", code), ("state", request.State), ("iss", issuer)));
            default:
                return AuthPages.UnknownOAuthClient();
        }
    }

    private static async Task<IResult> TokenAsync(
        HttpContext http, SessionStore store, ISender sender, ITenantIdProvider tenants, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var form = await AuthForm.ReadAsync(http.Request, cancellationToken);
        if (form is null)
            return AuthEndpoints.TokenError("invalid_request");

        var outcome = AuthForm.OneValue(form, "grant_type") switch
        {
            "authorization_code" => await ExchangeCodeAsync(form, store, sender, tenants, cancellationToken),
            "refresh_token" => await AuthEndpoints.RefreshAsync(form, store, SessionKind.OAuth, cancellationToken),
            _ => new AuthEndpoints.TokenOutcome(null, "unsupported_grant_type"),
        };
        return AuthEndpoints.TokenResult(outcome, timeProvider);
    }

    private static async Task<AuthEndpoints.TokenOutcome> ExchangeCodeAsync(
        IFormCollection form, SessionStore store, ISender sender, ITenantIdProvider tenants, CancellationToken cancellationToken)
    {
        if (AuthForm.OneValue(form, "code") is not { } code
            || AuthForm.OneValue(form, "code_verifier") is not { } verifier
            || AuthForm.OneValue(form, "redirect_uri") is not { } redirectUri
            || AuthForm.OneValue(form, "client_id") is not { } clientId)
            return new AuthEndpoints.TokenOutcome(null, "invalid_request");

        // A code of the native app has no client, so it does not redeem here (OA-6).
        var found = await store.ConsumeAppCodeAsync(TokenHash.Of(code), cancellationToken);
        if (found is not { ClientId: { } codeClient, Grant: { } grant }
            || codeClient != clientId
            || await sender.Send(new FindConnectedApp.Query(clientId), cancellationToken) is not { } client
            || !string.Equals(found.RedirectUri, redirectUri, StringComparison.Ordinal)
            || !Pkce.Matches(verifier, found.Challenge)
            || await tenants.FindLiveUserAsync(found.UserId, cancellationToken) is null)
            return new AuthEndpoints.TokenOutcome(null, "invalid_grant");

        var pair = await store.StartConnectedAppAsync(found.UserId, client.ClientId, client.Name, TokenGrant.Decode(grant), cancellationToken);
        return new AuthEndpoints.TokenOutcome(pair, pair is null ? "invalid_grant" : null);
    }

    /// <summary>
    /// Reads the web session from its cookie. A navigation sends no <c>X-CSRF</c>, so the default scheme does not take the cookie here.
    /// It sets the principal, so the permission guard reads the person.
    /// </summary>
    private static async Task<bool> SignInAsync(HttpContext http, SessionStore store, CancellationToken cancellationToken)
    {
        if (SessionCookie.Read(http.Request) is not { } cookie
            || await store.FindByAccessAsync(TokenHash.Of(cookie), SessionKind.Web, cancellationToken) is not { } session)
            return false;

        http.User = AppSessionHandler.PrincipalOf(session);
        return true;
    }
}
