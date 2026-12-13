# An MCP client signs in to Recall with OAuth and gets a personal access token

Claude Desktop and a claude.ai connector cannot send a custom header, so they cannot use a pasted personal access token (issue #194). They follow the MCP authorization spec: they read the protected resource metadata of `/mcp`, find an authorization server, and run the authorization code flow with PKCE. Most installs have no `Auth:Authority` since [ADR 0014](0014-app-owned-identity.md) and [ADR 0024](0024-recall-signs-people-in-with-its-own-passwords.md), so `/mcp` named no authorization server.

So Recall is the authorization server of its own MCP endpoints:

1. The Server serves `/.well-known/oauth-authorization-server`, `/oauth/authorize`, and `/oauth/token`. The protected resource metadata of `/mcp` and `/backwave-mcp` names Recall first, and `Auth:Authority` second when it is set. The origin is `Mcp:PublicOrigin` when it is set, else the origin of the request, the same rule as the redirect URI of a login. So `Mcp:PublicOrigin` is optional.
2. `/oauth/authorize` needs a web session. With none, it sends the person to `/auth/login` with the request as the return path, so each login method works with no change. The session cookie is `Strict`, so the first load from another site carries no cookie. That load answers a page that loads the same URL again from Recall, as the callback of a provider link does.
3. A consent page shows the client, the person, and the grant fields of a PAT. Its post follows the rules of a PAT create, through the code of `AddPersonalAccessToken`. Then the Server adds a row of `auth_app_codes` with the client ID and the grant, and redirects to the client.
4. `/oauth/token` redeems the code for a row of `auth_sessions` with the kind `oauth`. The row has an ID with the prefix `pat`, the name of the client, and the grant, so `AppSessionHandler` gives it the claims of a PAT. Thus the permissions, the journal access, the job tools, the audit client, `CallerTelemetry`, and each MCP tool filter treat it as a PAT with no new code. The row also has the refresh family of a native session, so the access token lives 900 seconds and the refresh token rotates, with the replay rule of a native session.
5. The access token is `rcl_pat_` and 32 random bytes. `SelectScheme` and `AppSessionHandler` already send each `rcl_pat_` value to the PAT lookup, which now also reads the `oauth` kind.
6. Recall ships a list of public clients in its code: `claude-code` and `claude-desktop`, with a loopback redirect on any port (RFC 8252 section 7.3, also `localhost`, because Claude Code uses it), and `claude-ai`, with the hosted callback `https://claude.ai/api/mcp/auth_callback`. The hosted Claude apps (claude.ai, Desktop, and mobile) use that callback. They register with a client ID metadata document or dynamic registration, or take a client ID that the person types in their dialog.

## Considered options

- **Run the login of the native app with a third client kind.** It signs the person in each time, and it threads a new kind through the login attempt, the password form, the provider callback, and the confirm page. The web session already proves the person, and its login works for each method.
- **A consent page in the SPA.** It reuses the grant form of the PAT page. But it needs an API route, a contract change, and a page that must hand the browser to another site. The auth pages already have the confirm page of the native app, with no script.
- **A separate caller kind for a connected app.** Each switch over the caller kinds would need a branch, as ADR 0023 lists. A connected app is a PAT that an app got for the person, so it takes the PAT kind.
- **A long-lived PAT as the access token, with no refresh token.** A hosted client keeps the token on its servers. A short access token and a rotating refresh token with replay detection limit a leak.
- **Client ID metadata documents or dynamic registration now.** Both let a claude.ai connector work with no typed client ID. A metadata document needs an outbound fetch of a URL that the client names, with the address checks of a provider from the app, and a cache. Registration adds a table of clients that anyone can write. The issue makes both a later step.
- **A check of `client_id` at a refresh.** Each client is public, so its ID is no secret, and the check adds no protection. Rotation and replay detection protect the refresh token.

## Consequences

- A claude.ai connector works only when the person types `claude-ai` as the OAuth client ID in the dialog of the connector, and only when claude.ai can reach the Server over public https.
- An MCP client that finds both Recall and `Auth:Authority` in the metadata uses Recall, because the MCP spec and Claude Desktop take the first one. A delegated agent of the provider still works with a token that it gets from the provider in another way.
- The access token also works on `/api/*`, as a PAT does. Recall is the only resource of its own authorization server, so a token for `/mcp` is a token for Recall.
- The PAT list shows a connected app, with its client name and the expiry of its refresh token, and the person revokes it there.
- A connected app holds the claim `client_kind = pat`, so `/auth/me` shows it as a PAT.
- `auth_sessions` and `auth_app_codes` get the new kind, and their CHECK constraints change, so the migration rebuilds both tables.
