# Spec: OAuth for MCP clients

## 1. Scope

An MCP client that cannot send a custom header, such as Claude Desktop or a claude.ai connector, connects to `/mcp` with OAuth. Recall is the authorization server, so the install needs no identity provider, and the person pastes no token. Issue #194 gives the reasons. [ADR 0030](../adr/0030-mcp-clients-sign-in-with-oauth-to-recall.md) records the design.

The flow is the authorization code flow with PKCE (`S256`). The person signs in on the login page of Recall, picks a grant on a consent page, and the client gets a personal access token with a refresh token. The token is a [personal access token](personal-access-tokens.md) in each other respect.

An Admin picks the apps that may sign in, on the Connected apps page of Settings, as for the login providers. A preset adds an app that Recall knows with one click, and an Admin can add any other app by its client ID and redirect URIs.

This spec leaves out:

- dynamic client registration (RFC 7591) and client ID metadata documents. Each preset takes a fixed client ID, so none needs them (see [Presets](#presets));
- a confidential client and a client secret;
- scopes. The grant comes from the consent page, and the Server ignores `scope`;
- the token revocation endpoint (RFC 7009). The person revokes the token in Settings.

### Presets

Each preset is a fixed client ID and the redirect URIs from the docs of its app. The person who connects the app types the client ID in it.

| Preset | Client ID | Redirect URIs | How the person gives the client ID | Sources |
|---|---|---|---|---|
| Claude | `claude` | `http://localhost/callback`, `http://127.0.0.1/callback` (Claude Code, a free port at each sign-in), `https://claude.ai/api/mcp/auth_callback` (claude.ai, Claude Desktop, and Claude mobile) | Claude Code: `claude mcp add --transport http --client-id claude recall <MCP URL>`. The hosted apps: Customize > Connectors > Add custom connector, then the OAuth client ID field under Use your own OAuth client, with the secret blank | [Claude Code MCP](https://code.claude.com/docs/en/mcp) ("Use pre-configured OAuth credentials"), [connector authentication](https://claude.com/docs/connectors/building/authentication) ("Callback URLs"), [custom connectors](https://support.claude.com/en/articles/11175166) |
| OpenAI Codex | `codex` | `http://127.0.0.1/callback` (a free port at each sign-in) | `codex mcp add recall --url <MCP URL> --oauth-client-id codex`, or `client_id` under `[mcp_servers.recall.oauth]` in `~/.codex/config.toml`. The IDE extension reads the same file | [Codex MCP](https://developers.openai.com/codex/mcp) ("OAuth client registration and callbacks"), [`oauth_callback.rs`](https://github.com/openai/codex/blob/9596d6e4c133bab37753d10b1595fc7c8d772d38/codex-rs/rmcp-client/src/oauth_callback.rs#L52-L105) |
| GitHub Copilot (VS Code) | `vscode` | `http://127.0.0.1/` (port 33418, or a free port when it is busy), `https://vscode.dev/redirect`, `https://insiders.vscode.dev/redirect` (a remote window) | `"oauth": { "clientId": "vscode" }` on the server in `mcp.json`, or the client ID prompt that VS Code shows when the server has no registration endpoint | [MCP configuration](https://code.visualstudio.com/docs/copilot/reference/mcp-configuration), [`loopbackServer.ts`](https://github.com/microsoft/vscode/blob/21c0903dad8b20a8617300fe95acf7177f085658/src/vs/workbench/api/node/loopbackServer.ts#L106-L158), [`mainThreadAuthentication.ts`](https://github.com/microsoft/vscode/blob/21c0903dad8b20a8617300fe95acf7177f085658/src/vs/workbench/api/browser/mainThreadAuthentication.ts#L658-L722) |

Codex adds a callback ID to the path of its redirect unless the server gives `authorization_response_iss_parameter_supported` and an `issuer` in its metadata. Recall gives both and the `iss` of OA-5, so Codex uses `/callback`. The hosted Claude apps reach the Server from the servers of Anthropic, so they need a Recall on public https.

## 2. Entities and states

| Entity | Root of | Fields that a user sets | States |
|---|---|---|---|
| A connected app, a row of `auth_sessions` with the kind `oauth` and an ID with the prefix `pat` | None | permissions, journal access, job tools | Live, Revoked |
| An authorization code, a row of `auth_app_codes` with a client ID and a grant | None | None | Live, used |
| A connected app, a row of `auth_connected_apps`, install-wide | None | client ID (fixed), name, redirect URIs | None |

The sign-in of an app is the first entity. Its client is the second, which the rest of this spec calls an app of the list.

| From | To | Method | Who |
|---|---|---|---|
| Live | Revoked | `SessionStore.RevokePersonalAccessTokenAsync` | As for a PAT (PAT-13) |
| Live | Revoked | `SessionStore.RevokeOthersAsync` | Its person, in a web or native session |
| Live | Revoked | `SessionStore.RefreshAsync`, on a replay of an old refresh token | Any caller |
| Live | Revoked | `SessionStore.EndConnectedAppInSaveAsync`, at the delete of its app | A person with `manage_user_access` |

## 3. Rules

| ID | Rule | Enforced by | Backstop |
|---|---|---|---|
| OA-1 | The Server serves authorization server metadata (RFC 8414) at `/.well-known/oauth-authorization-server`, and protected resource metadata (RFC 9728) for `/mcp` and `/backwave-mcp`, with a provider and with none. The resource metadata names Recall first and `Auth:Authority` second when it is set. A 401 from `/mcp` or `/backwave-mcp` names the metadata of its path in the `resource_metadata` of its challenge. The origin of each URL is `Mcp:PublicOrigin` when it is set, else the origin of the request. | `OAuthMetadata`, `McpResourceMetadata` | |
| OA-2 | An authorization request and a code redeem need a `client_id` that an Admin added to the list. Its `redirect_uri` must equal a URI of the app, or be an http loopback URI of the app (`127.0.0.1`, `[::1]`, or `localhost`) with the same host and path on any port (RFC 8252 section 7.3). An unknown client, or a redirect that its app does not allow, gets an error page and no redirect. | `FindConnectedApp`, `ConnectedApp.Allows` | Primary key on `auth_connected_apps.client_id` |
| OA-3 | An authorization request needs `response_type=code`, a `code_challenge` with `code_challenge_method=S256`, a `state`, and no `resource` or one that names `/mcp` or `/backwave-mcp` of this server. Any other request redirects to the client with `error` and `state`. | `ConsentRequest.Parse` | |
| OA-4 | Only a person in a live web session sees the consent page or posts it. With no session, `/oauth/authorize` sends the person to the login page of Recall, which returns to the same request. A cross-site post carries no session cookie, so it gets the refusal page. | `OAuthEndpoints`, the `Strict` session cookie | |
| OA-5 | The consent page offers each permission that the person holds, a journal access of None, Read, or ReadWrite, and the job tools only to the Owner. A post follows the grant rules of a PAT (PAT-3, PAT-5, PAT-21). `Allow` redirects to the client with `code`, `state`, and `iss`. `Deny` redirects with `error=access_denied`. | `OAuthEndpoints`, `AddPersonalAccessToken.GrantOfAsync` | |
| OA-6 | A code works one time, for 2 minutes, at `/oauth/token`, with the same `client_id` and `redirect_uri` and the PKCE verifier. `/auth/token` refuses it, and `/oauth/token` refuses a code of the native app. A refused code gives `invalid_grant`. | `SessionStore.ConsumeAppCodeAsync`, `OAuthEndpoints` | Primary key on `auth_app_codes.code_hash` |
| OA-7 | The token answer has an access token `rcl_pat_…` that lives 900 seconds, and a refresh token `rcl_rt_…` that lives 90 days from its last use and rotates as a native one does. An old refresh token ends the sign-in. `/oauth/token` refreshes only a connected app, and `/auth/token` only a native session. | `SessionStore.StartConnectedAppAsync`, `SessionStore.RefreshAsync` | Unique index on `auth_sessions.refresh_family_hash` |
| OA-8 | The access token acts as a PAT with the grant of the consent page, so PAT-4, PAT-6, PAT-7, PAT-12, PAT-14, and PAT-21 apply to it. | `AppSessionHandler`, `PatClaims` | |
| OA-9 | A sign-in of an app is in the PAT list of its person, with the name of its app. A revoke, `revoke-others`, a delete of the user, and a delete of the app end it. Its start records `access_token_created`. | `SessionStore`, `DeleteConnectedApp` | `ck_auth_sessions_client_id` |
| OA-10 | A person with `manage_user_access` lists, adds, changes, and deletes the apps of the list, and sees the presets. A client ID has letters, digits, dots, dashes, or underscores, and cannot change. An app has 1 to 10 redirect URIs, each an https URI or an http loopback URI, with no fragment. A change keeps each sign-in of the app. Each add, change, and delete records an audit action. | `ConnectedApp`, `AddConnectedApp`, `UpdateConnectedApp`, `DeleteConnectedApp` | Primary key on `auth_connected_apps.client_id` |

## 4. Permissions

`manage_user_access` manages the list of apps (OA-10), as it manages the login providers. A sign-in of an app uses the permissions of a PAT.

## 5. Endpoints and tools

The OAuth routes are not in the OpenAPI document. [authentication.md](../authentication.md#oauth-for-mcp-clients) gives their contract.

| Feature | HTTP | MCP tool | Permission |
|---|---|---|---|
| Authorization server metadata | `GET /.well-known/oauth-authorization-server` | None | None |
| Protected resource metadata | `GET /.well-known/oauth-protected-resource/mcp`, `GET /.well-known/oauth-protected-resource/backwave-mcp` | None | None |
| Consent | `GET /oauth/authorize`, `POST /oauth/authorize` | None | A web session |
| Token | `POST /oauth/token` | None | None |
| List the apps and the presets | `GET /api/v1/connected-apps` | None | `manage_user_access` |
| Add an app | `POST /api/v1/connected-apps` | None | `manage_user_access` |
| Change an app | `PUT /api/v1/connected-apps/{clientId}` | None | `manage_user_access` |
| Delete an app | `DELETE /api/v1/connected-apps/{clientId}` | None | `manage_user_access` |

## 6. Messages

| Rule | Status | Message |
|---|---|---|
| OA-2 | 400 | No Admin of this Recall added this app, or the app asked to return to an address that it may not use. Nothing was shared. An Admin adds apps in Settings, under Connected apps. |
| OA-5 | 200 | {Client} wants to use Recall as {person}. Pick what it may do. |
| OA-10 | 409 | Another app uses this client ID. Pick another. |

## 7. Time zones

None.

## 8. Open decisions

| Question | Who decides | Waits |
|---|---|---|
| Client ID metadata documents or dynamic registration, so an app needs no client ID typed in it | The maintainer | None of the rules above |
