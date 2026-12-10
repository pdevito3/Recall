# Login and logout

Each page of the SPA needs a session. A visitor with no session goes to the login at once: the SPA sends the browser to `/auth/login` with the page as `returnUrl`, and shows no page first. The Server sends the browser to the IdP and back to that page, then keeps the session in the `recall` cookie, or `__Host-recall` on TLS. The home page then shows the name of the user, which proves the path of the session: browser cookie, session row, and user row. `Logout` ends the session in the Server. When the IdP has an `end_session_endpoint`, it also ends the session of the IdP. Then it shows the signed-out page of the Server. When the IdP has no such endpoint, the session of the IdP stays, and that page says so.

## Sub-features

- `auth-anonymous` goes to `/auth/login` at once, with the page as `returnUrl`. `GET /auth/me` is 204, and `GET /api/v1/users/me` is the 401 of the Server.
- `auth-login` goes through `/auth/login`, `/auth/oidc/<id>/start`, the login page of the IdP, and `/auth/oidc/callback`, back to the page that the visitor opened.
- `auth-session` shows the name in the user menu at the bottom of the sidebar, and `Logout` in that menu. The `Account` section of `/settings` shows `Signed in as <name>`. `GET /api/v1/users/me` is 200 with the same name. The session survives a reload.
- `auth-logout` sends `POST /auth/logout` with `X-CSRF: 1`, then goes to the logout of the IdP, then through `/auth/signed-out` to `/auth/login?signedOut=1`. The page says `You are signed out`, and has the link `Sign in with <provider>`. Back, a plain visit, and a second tab reach the login page of the IdP or the signed-out page, and do not sign in with no click.

## How to get to it (user POV)

- Open any page of the app with no session. The login page of the IdP shows.
- Choose `Logout` in the user menu at the bottom of the sidebar.

## Driving it with browse.mjs

Preconditions:

- `doctor.sh` exits with 0.
- The browser context is new, so nobody is logged in.

## Gotchas

- With DuendeDemo, the IdP is a public server. If it is down, login fails. The doctor examines it. Its logout does not return to Recall, so the `logout()` helper fails there. It also fails on Authentik, which does not return, and on Keycloak, which asks the person to confirm. Use a recipe that does not log out.
- Each call to `/auth/*` and `/api/*` with the cookie needs the header `X-CSRF: 1`. Without it, the Server answers 401 even with a valid session.
- The Duende demo server sometimes sends its CSS and scripts very slowly (17 to 29 s were seen). Thus the page `load` event can take more than 30 s. In a new login script, wait for `domcontentloaded` and for `#Input_Username`, never for `load`. `login()` does this.
- An anonymous visitor is a normal state. `/auth/me` answers 204, so `network.log` and `console.log` get no line for it.
- A recipe must log in before it opens a page of the app. Without a session, `page.goto` lands on the login page of the IdP.
- The page shows the `name` of the session (`Admin User`, or `Bob Smith` at DuendeDemo). The Server takes it from the provider at the first login.
- The pages of the Server have a strict `Content-Security-Policy` and no script. An init script that adds a style there logs a console error, and that fails the run.
- `login()` supports only ZeroFactor and DuendeDemo. Other providers use other forms and users. See `frontend/e2e/idps/` for their selectors.
