# Spec: OAuth for MCP clients

## 1. Scope

An MCP client that cannot send a custom header, such as Claude Desktop or a claude.ai connector, connects to `/mcp` with OAuth. Recall is the authorization server, so the install needs no identity provider, and the person pastes no token. Issue #194 gives the reasons. [ADR 0030](../adr/0030-mcp-clients-sign-in-with-oauth-to-recall.md) records the design.

The flow is the authorization code flow with PKCE (`S256`). The person signs in on the login page of Recall, picks a grant on a consent page, and the client gets a personal access token with a refresh token. The token is a [personal access token](personal-access-tokens.md) in each other respect.

This spec leaves out:

- dynamic client registration (RFC 7591) and client ID metadata documents, so a client that sends neither a known client ID nor a registration gets no sign-in;
- a confidential client and a client secret;
- scopes. The grant comes from the consent page, and the Server ignores `scope`;
- the token revocation endpoint (RFC 7009). The person revokes the token in Settings.

## 2. Entities and states

| Entity | Root of | Fields that a user sets | States |
|---|---|---|---|
| A connected app, a row of `auth_sessions` with the kind `oauth` and an ID with the prefix `pat` | None | permissions, journal access, job tools | Live, Revoked |
| An authorization code, a row of `auth_app_codes` with a client ID and a grant | None | None | Live, used |

The client list is in the code. It is not an entity.

| From | To | Method | Who |
|---|---|---|---|
| Live | Revoked | `SessionStore.RevokePersonalAccessTokenAsync` | As for a PAT (PAT-13) |
| Live | Revoked | `SessionStore.RevokeOthersAsync` | Its person, in a web or native session |
| Live | Revoked | `SessionStore.RefreshAsync`, on a replay of an old refresh token | Any caller |

## 3. Rules

| ID | Rule | Enforced by | Backstop |
|---|---|---|---|
| OA-1 | The Server serves authorization server metadata (RFC 8414) at `/.well-known/oauth-authorization-server`, and protected resource metadata (RFC 9728) for `/mcp` and `/backwave-mcp`, with a provider and with none. The resource metadata names Recall first and `Auth:Authority` second when it is set. A 401 from `/mcp` or `/backwave-mcp` names the metadata of its path in the `resource_metadata` of its challenge. The origin of each URL is `Mcp:PublicOrigin` when it is set, else the origin of the request. | `OAuthMetadata`, `McpResourceMetadata` | |
| OA-2 | The Server knows the clients `claude-code` and `claude-desktop`, which redirect to an http loopback address (`127.0.0.1`, `[::1]`, or `localhost`) on any port (RFC 8252 section 7.3), and `claude-ai`, which redirects to exactly `https://claude.ai/api/mcp/auth_callback`. An unknown client, or a redirect that its client does not allow, gets an error page and no redirect. | `OAuthClients` | |
| OA-3 | An authorization request needs `response_type=code`, a `code_challenge` with `code_challenge_method=S256`, a `state`, and no `resource` or one that names `/mcp` or `/backwave-mcp` of this server. Any other request redirects to the client with `error` and `state`. | `ConsentRequest.Parse` | |
| OA-4 | Only a person in a live web session sees the consent page or posts it. With no session, `/oauth/authorize` sends the person to the login page of Recall, which returns to the same request. A cross-site post carries no session cookie, so it gets the refusal page. | `OAuthEndpoints`, the `Strict` session cookie | |
| OA-5 | The consent page offers each permission that the person holds, a journal access of None, Read, or ReadWrite, and the job tools only to the Owner. A post follows the grant rules of a PAT (PAT-3, PAT-5, PAT-21). `Allow` redirects to the client with `code`, `state`, and `iss`. `Deny` redirects with `error=access_denied`. | `OAuthEndpoints`, `AddPersonalAccessToken.GrantOfAsync` | |
| OA-6 | A code works one time, for 2 minutes, at `/oauth/token`, with the same `client_id` and `redirect_uri` and the PKCE verifier. `/auth/token` refuses it, and `/oauth/token` refuses a code of the native app. A refused code gives `invalid_grant`. | `SessionStore.ConsumeAppCodeAsync`, `OAuthEndpoints` | Primary key on `auth_app_codes.code_hash` |
| OA-7 | The token answer has an access token `rcl_pat_…` that lives 900 seconds, and a refresh token `rcl_rt_…` that lives 90 days from its last use and rotates as a native one does. An old refresh token ends the sign-in. `/oauth/token` refreshes only a connected app, and `/auth/token` only a native session. | `SessionStore.StartConnectedAppAsync`, `SessionStore.RefreshAsync` | Unique index on `auth_sessions.refresh_family_hash` |
| OA-8 | The access token acts as a PAT with the grant of the consent page, so PAT-4, PAT-6, PAT-7, PAT-12, PAT-14, and PAT-21 apply to it. | `AppSessionHandler`, `PatClaims` | |
| OA-9 | A connected app is in the PAT list of its person, with the name of its client. A revoke, `revoke-others`, and a delete of the user end it. Its start records `access_token_created`. | `SessionStore` | |

## 4. Permissions

None. A connected app uses the permissions of a PAT.

## 5. Endpoints and tools

These routes are not in the OpenAPI document. [authentication.md](../authentication.md#oauth-for-mcp-clients) gives their contract.

| Feature | HTTP | MCP tool | Permission |
|---|---|---|---|
| Authorization server metadata | `GET /.well-known/oauth-authorization-server` | None | None |
| Protected resource metadata | `GET /.well-known/oauth-protected-resource/mcp`, `GET /.well-known/oauth-protected-resource/backwave-mcp` | None | None |
| Consent | `GET /oauth/authorize`, `POST /oauth/authorize` | None | A web session |
| Token | `POST /oauth/token` | None | None |

## 6. Messages

| Rule | Status | Message |
|---|---|---|
| OA-2 | 400 | Recall does not know this app, or the app asked to return to an address that it may not use. Nothing was shared. |
| OA-5 | 200 | {Client} wants to use Recall as {person}. Pick what it may do. |

## 7. Time zones

None.

## 8. Open decisions

| Question | Who decides | Waits |
|---|---|---|
| Client ID metadata documents, so a claude.ai connector needs no client ID typed in its dialog | The maintainer | None of the rules above |
