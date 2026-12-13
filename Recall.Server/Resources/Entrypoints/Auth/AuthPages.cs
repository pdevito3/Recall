namespace Recall.Server.Resources.Entrypoints.Auth;

using System.Net;
using System.Security.Cryptography;
using System.Text;
using Recall.Server.Auth;

public static class AuthPages
{
    private const string LightTokens = "--background:oklch(1 0 0);--foreground:oklch(0.1363 0.0364 259.2010);--primary:oklch(0.5461 0.2152 262.8809);--primary-foreground:oklch(1 0 0);--border:oklch(0.9288 0.0126 255.5078)";

    private const string DarkTokens = "--background:oklch(0.1363 0.0364 259.2010);--foreground:oklch(0.9842 0.0034 247.8575);--primary:oklch(0.6231 0.1880 259.8145);--primary-foreground:oklch(1 0 0);--border:oklch(0.2795 0.0368 260.0310)";

    /// <summary>The app writes this cookie, because a page here has no script and cannot read the choice that the app stored. With no choice, a page follows the system theme.</summary>
    public const string ThemeCookie = "ui-theme";

    // The colors are the theme tokens of frontend/src/index.css.
    private const string Style =
        ":root{color-scheme:light dark;" + LightTokens + "}"
        + "@media (prefers-color-scheme:dark){:root{" + DarkTokens + "}}"
        + "html.light{color-scheme:light;" + LightTokens + "}html.dark{color-scheme:dark;" + DarkTokens + "}"
        + "body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:var(--background);color:var(--foreground);font:16px/1.5 system-ui,sans-serif}"
        + "main{box-sizing:border-box;width:100%;max-width:28rem;padding:2rem;overflow-wrap:anywhere}@media (max-width:24rem){main{padding:1rem}}h1{font-size:1.5rem;margin:0 0 1rem}p{margin:0 0 1rem}code{font-size:.875rem}"
        + "ul{list-style:none;margin:1rem 0 0;padding:0}li{margin:.5rem 0}li.note{margin:1rem 0}ul+p{margin-top:1rem}form{margin:1rem 0 0}"
        + "label{display:block;margin:.75rem 0 .25rem}input{box-sizing:border-box;width:100%;min-height:2.75rem;padding:.5rem .75rem;border:1px solid var(--border);border-radius:.5rem;background:var(--background);color:var(--foreground);font:inherit}form button{margin-top:1rem}"
        + "a{color:var(--primary)}a.button,button{display:block;box-sizing:border-box;width:100%;min-height:2.75rem;padding:.75rem 1rem;border:0;border-radius:.5rem;background:var(--primary);color:var(--primary-foreground);font:inherit;text-align:center;text-decoration:none;cursor:pointer}button.secondary{border:1px solid var(--border);background:transparent;color:var(--foreground)}"
        + "img.logo{display:block;width:3rem;height:3rem;margin:0 0 1rem}"
        + "label.choice{display:flex;align-items:center;gap:.5rem;margin:.5rem 0}label.choice input{width:auto;min-height:0;margin:0}"
        + "fieldset{border:0;margin:1rem 0 0;padding:0}legend{font-weight:600;padding:0}";

    private static readonly string StyleHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Style)));

    // A form that redirects to a custom scheme fails under a form-action limit, so only the page with that form leaves it out.
    private static readonly string BasePolicy = $"default-src 'none'; style-src 'sha256-{StyleHash}'; img-src data:; base-uri 'none'; frame-ancestors 'none'";

    private const string IconResource = "Recall.Server.Resources.Entrypoints.Auth.recall-icon.png";

    // The icon is in the page, because a page here must work with no SPA files on the Server, and its policy loads no other file.
    private static readonly string IconUri = "data:image/png;base64," + Convert.ToBase64String(ReadIcon());
    private static readonly string StrictPolicy = BasePolicy + "; form-action 'self'";

    public const string PromptLogin = "login";

    public const string AnotherPersonMessage = "Another person signed in on this browser, so the page that you had open closed. Any unsent words of that page wait on this device. They go to your journal when you sign in here again.";

    public const string AnotherPersonLostWordsMessage = "Another person signed in on this browser, so the page that you had open closed. That page held words that this browser had no room to keep, and they are gone. Any other unsent words of that page wait on this device, and they go to your journal when you sign in here again.";

    public sealed record ChooserMode(string Id, string DisplayName, LoginModeState State);

    public sealed record OpenProviderSession(string DisplayName, LoginModeState State, string? LogoutUrl);

    /// <summary>The password form of the login page. <paramref name="LoginName"/> is the name that the person typed, so a wrong password keeps it.</summary>
    public sealed record PasswordForm(string State, string? LoginName, string? Error);

    public const string NoLoginMethodMessage = "Sign-in is not available. The operator can use the claim-owner file to get back in.";

    public const string TemporaryPasswordLabel = "I have a temporary password";

    public const string LinkedToAnotherMessage = "This account at the provider is linked to another person in Recall.";

    public const string NoProviderAnsweredMessage = "No provider answered. Wait a few minutes, then try again.";

    /// <summary>The choice of the provider to link after a temporary password, when the install has more than one (IDP-20).</summary>
    public static IResult ChooseProviderToLink(IReadOnlyList<(string DisplayName, string Url)> providers, LoginClient client) => Page(
        StatusCodes.Status200OK,
        "Pick your sign-in provider",
        "<p>Your temporary password worked. Sign in at the provider that you use from now on, and Recall links it to your account.</p>"
            + $"<ul>{string.Concat(providers.Select(p => $"<li><a class=\"button\" href=\"{E(p.Url)}\">Sign in with {E(p.DisplayName)}</a></li>"))}</ul>",
        PolicyFor(client));

    /// <summary>The callback of a link after a temporary password whose identity is linked to another user (IDP-11, IDP-20).</summary>
    public static IResult LinkedToAnotherPerson(LoginClient client) => Page(
        StatusCodes.Status409Conflict,
        "Recall did not link the provider",
        $"<p>{E(LinkedToAnotherMessage)}</p><p>Your temporary password still works. Sign in with it again, and use another account at the provider.</p>"
            + Action("Try again", $"{LoginUrl(client)}&{TemporaryPasswordQuery}=1"),
        PolicyFor(client));

    /// <summary>The query of the login page that opens the password form while password login is Off (IDP-20).</summary>
    public const string TemporaryPasswordQuery = "temporaryPassword";

    public static IResult Chooser(
        IReadOnlyList<ChooserMode> modes, LoginClient client, bool signedOut, string? message, OpenProviderSession? providerSession,
        bool asksTheProviderAgain = false, PasswordForm? passwordForm = null, int status = StatusCodes.Status200OK, bool offersOwnerClaim = false,
        bool offersTemporaryPassword = false)
    {
        // The session at the provider belongs to the person who signed in last, and a plain start would sign that person in again.
        var promptQuery = asksTheProviderAgain ? "&prompt=" + PromptLogin : "";
        var items = modes.Where(mode => mode.Id != PasswordLoginMode.ModeId).Select(mode => mode.State == LoginModeState.Ready
            ? $"<li><a class=\"button\" href=\"{E(StartUrl(mode.Id, client) + promptQuery)}\">Sign in with {E(mode.DisplayName)}</a></li>"
            : $"<li class=\"note\">{E(NotAvailable(mode.DisplayName))}</li>").ToList();
        var list = items.Count == 0 ? "" : $"<ul>{string.Concat(items)}</ul>";
        var note = message is null ? "" : $"<p>{E(message)}</p>";
        var form = passwordForm is null ? "" : LoginForm(passwordForm);
        var sessionNote = providerSession is null ? "" : OpenSessionNote(providerSession);
        // The claim signs in on this browser, so a page of an app start does not offer it (PWD-19).
        var claimOffer = offersOwnerClaim && client is LoginClient.Web ? Action(OwnerClaimLabel, AuthRoutes.PasswordClaimOwner) : "";
        var temporaryOffer = offersTemporaryPassword ? Action(TemporaryPasswordLabel, $"{LoginUrl(client)}&{TemporaryPasswordQuery}=1") : "";
        // Password login is Off and no provider is Usable (IDP-15). A temporary password still opens its form, which then says so (IDP-20).
        if (modes.Count == 0)
            return Page(
                StatusCodes.Status503ServiceUnavailable,
                "Sign-in is not available",
                $"<p>{E(NoLoginMethodMessage)}</p>{note}{form}{temporaryOffer}{claimOffer}",
                PolicyFor(client));

        var noneReady = modes.All(mode => mode.State != LoginModeState.Ready);
        var heading = signedOut ? "You are signed out" : noneReady ? "Sign-in is not available" : "Sign in to Recall";
        return noneReady
            ? Page(
                StatusCodes.Status503ServiceUnavailable,
                heading,
                $"{note}{list}{sessionNote}<p>Wait a few minutes, then try again.</p>" + Action("Try again", LoginUrl(client)) + claimOffer)
            : Page(status, heading, $"{note}{form}{list}{temporaryOffer}{sessionNote}{claimOffer}", PolicyFor(client));
    }

    public const string OwnerClaimLabel = "Set a new Owner password";

    /// <summary>The form of the owner claim (PWD-19). It sets the login name and the password of the Owner, then signs the person in.</summary>
    public static IResult ClaimOwner(string state, string? loginName, string? error, int status = StatusCodes.Status200OK) => Page(
        status,
        OwnerClaimLabel,
        "<p>The claim-owner file lets you set the login name and the password of the Owner. This ends each session of the Owner, signs you in, and removes the file.</p>"
            + Alert(error)
            + $"<form method=\"post\" action=\"{AuthRoutes.PasswordClaimOwner}\">{Hidden(state)}"
            + $"<label for=\"loginName\">Login name</label><input id=\"loginName\" name=\"loginName\" autocomplete=\"username\" autocapitalize=\"none\" spellcheck=\"false\" value=\"{E(loginName ?? "")}\" required>"
            + NewPasswordField()
            + "<button type=\"submit\">Set the password and sign in</button></form>");

    public static IResult Setup(string state, string? name, string? loginName, string? error, int status = StatusCodes.Status200OK) => Page(
        status,
        "Set up Recall",
        "<p>You become the Owner of this Recall server. Find the setup code in the Server log, for example with <code>docker compose logs</code>.</p>"
            + Alert(error)
            + $"<form method=\"post\" action=\"{AuthRoutes.PasswordSetup}\">{Hidden(state)}"
            + "<label for=\"code\">Setup code</label><input id=\"code\" name=\"code\" autocomplete=\"off\" autocapitalize=\"characters\" spellcheck=\"false\" required>"
            + $"<label for=\"name\">Your name</label><input id=\"name\" name=\"name\" autocomplete=\"name\" value=\"{E(name ?? "")}\" required>"
            + $"<label for=\"loginName\">Login name</label><input id=\"loginName\" name=\"loginName\" autocomplete=\"username\" autocapitalize=\"none\" spellcheck=\"false\" value=\"{E(loginName ?? "")}\" required>"
            + NewPasswordField()
            + "<button type=\"submit\">Set up and sign in</button></form>");

    public static IResult ChoosePassword(string state, LoginClient client, string? error, int status = StatusCodes.Status200OK) => Page(
        status,
        "Pick your password",
        "<p>Your temporary password worked. Pick the password that you use from now on.</p>"
            + Alert(error)
            + $"<form method=\"post\" action=\"{AuthRoutes.PasswordChoose}\">{Hidden(state)}"
            + NewPasswordField()
            + "<button type=\"submit\">Save and sign in</button></form>",
        PolicyFor(client));

    public static IResult AlreadySetUp() => Page(
        StatusCodes.Status409Conflict,
        "This Server is already set up",
        $"<p>{E(Recall.Server.Auth.PasswordLogin.AlreadySetUpMessage)}</p>" + Action("Sign in", AuthRoutes.Login));

    private static string LoginForm(PasswordForm form)
        => Alert(form.Error)
            + $"<form method=\"post\" action=\"{AuthRoutes.PasswordLogin}\">{Hidden(form.State)}"
            + $"<label for=\"loginName\">Login name</label><input id=\"loginName\" name=\"loginName\" autocomplete=\"username\" autocapitalize=\"none\" spellcheck=\"false\" value=\"{E(form.LoginName ?? "")}\" required>"
            + "<label for=\"password\">Password</label><input id=\"password\" name=\"password\" type=\"password\" autocomplete=\"current-password\" required>"
            + "<button type=\"submit\">Sign in</button></form>";

    private static string NewPasswordField()
        => "<label for=\"password\">Password</label><input id=\"password\" name=\"password\" type=\"password\" autocomplete=\"new-password\" minlength=\"15\" required>"
            + "<p>Use at least 15 characters. A phrase of four words is long enough and easy to remember.</p>";

    private static string Hidden(string state) => $"<input type=\"hidden\" name=\"state\" value=\"{E(state)}\">";

    private static string Alert(string? error) => error is null ? "" : $"<p role=\"alert\">{E(error)}</p>";

    // The post of a native login ends in a redirect to the app, and a form-action limit would stop it.
    private static string PolicyFor(LoginClient client) => client is LoginClient.Native ? BasePolicy : StrictPolicy;

    private static string OpenSessionNote(OpenProviderSession session)
    {
        var name = E(session.DisplayName);
        return session switch
        {
            { LogoutUrl: { } url } =>
                $"<p>Recall cannot tell if your session at {name} ended. If you did not sign out there, anyone on this device can sign in to Recall as you with no password.</p><p><a href=\"{E(url)}\">Sign out of {name}</a></p>",
            { State: LoginModeState.Unreachable } =>
                $"<p>{name} did not answer, so your session there can still be open. Until it ends, anyone on this device can sign in to Recall as you with no password.</p>",
            _ =>
                $"<p>Your session at {name} stays open, because {name} does not let Recall end it. Anyone on this device can sign in to Recall as you with no password. To stop this, sign out on the site of {name}, or delete the cookies of this browser.</p>",
        };
    }

    public static IResult ProviderIsDown(string displayName, string tryAgainUrl) => Page(
        StatusCodes.Status503ServiceUnavailable,
        "Sign-in is not available",
        $"<p>{E(NotAvailable(displayName))} Wait a few minutes, then try again.</p>" + Action("Try again", tryAgainUrl));

    public static IResult SignupClosed(IReadOnlyList<ILoginMode> modes, string returnPath)
    {
        var items = modes.Select(mode =>
        {
            var label = modes.Count == 1 ? "Use another account" : $"Use another account with {mode.DisplayName}";
            return $"<li><a class=\"button\" href=\"{E(StartUrl(mode.Id, new LoginClient.Web(returnPath)) + "&prompt=" + PromptLogin)}\">{E(label)}</a></li>";
        });
        return Page(
            StatusCodes.Status403Forbidden,
            "This server does not accept new people",
            "<p>Your sign-in worked, but this Recall server has no account for you. Use the account that you use for Recall, or ask the owner of this server to let you in.</p>"
                + $"<ul>{string.Concat(items)}</ul>"
                + "<p>If the provider signs in the same account again, sign out at the provider first.</p>");
    }

    public static IResult TooManyStarts(int seconds, string startUrl) => Page(
        StatusCodes.Status429TooManyRequests,
        "Too many sign-in attempts",
        $"<p>This server got too many sign-in attempts from your network. Wait {seconds} seconds, then try again.</p>"
            + Action("Try again", startUrl));

    /// <summary>
    /// A page that loads <paramref name="url"/> again from this origin, so the browser sends the Strict session cookie that it held back
    /// on the redirect from the provider. The refresh needs no script, and the link is there for a browser that does not follow it.
    /// </summary>
    public static IResult ContinueHere(string url, string heading = "Finishing the link", string text = "Recall is finishing the link of your provider.") => Page(
        StatusCodes.Status200OK,
        heading,
        $"<p>{E(text)}</p>" + Action("Continue", url),
        head: $"<meta http-equiv=\"refresh\" content=\"0;url={E(url)}\">");

    public static IResult AccessDenied() => Page(
        StatusCodes.Status403Forbidden, "Sign-in did not finish", "<p>The provider did not let this sign-in continue.</p>" + TryAgain);

    public static IResult InvalidResponse() => Page(
        StatusCodes.Status400BadRequest, "Sign-in failed", "<p>The provider sent an answer that this server cannot accept.</p>" + TryAgain);

    public static IResult Refused() => Page(
        StatusCodes.Status400BadRequest, "This sign-in is not valid", "<p>This sign-in link is used, too old, or from another browser.</p>" + TryAgain);

    public static IResult BadRequest() => Page(
        StatusCodes.Status400BadRequest, "This request is not valid", "<p>The sign-in request has a value that this server cannot accept.</p>" + TryAgain);

    public static IResult NotFound() => Page(
        StatusCodes.Status404NotFound, "This sign-in method does not exist", "<p>This server has no such sign-in method.</p>" + TryAgain);

    /// <summary>The step of RFC 8252 section 8.6. An app that starts this flow on a silent provider session gets nothing until the person taps Continue.</summary>
    public static IResult ConfirmNative(string displayName, string code) => Page(
        StatusCodes.Status200OK,
        "Sign in to the Recall app?",
        $"<p>You are signing in on this device as {E(displayName)}.</p>"
            + "<p>If you did not start this from the app, close this page.</p>"
            + $"<form method=\"post\" action=\"{AuthRoutes.Confirm}\"><input type=\"hidden\" name=\"code\" value=\"{E(code)}\"><button type=\"submit\">Continue</button></form>",
        BasePolicy);

    public const string UnknownOAuthClientMessage =
        "No Admin of this Recall added this app, or the app asked to return to an address that it may not use. Nothing was shared. An Admin adds apps in Settings, under Connected apps.";

    public static IResult UnknownOAuthClient() => Page(
        StatusCodes.Status400BadRequest, "This app cannot sign in", $"<p>{E(UnknownOAuthClientMessage)}</p>");

    public static string ConsentMessage(string client, string person) => $"{client} wants to use Recall as {person}. Pick what it may do.";

    /// <summary>
    /// The consent of OA-5. The post redirects to the app, so the policy has no form-action, as the confirm page of the native app.
    /// <paramref name="fields"/> are the values of the request, and only the permissions that the person holds are offered.
    /// </summary>
    public static IResult Consent(
        string client, string person, IReadOnlyList<(string Name, string Value)> fields, IEnumerable<(string Value, string Words)> permissions, bool offersJobTools)
    {
        var hidden = string.Concat(fields.Select(f => $"<input type=\"hidden\" name=\"{E(f.Name)}\" value=\"{E(f.Value)}\">"));
        var boxes = string.Concat(permissions.Select(p =>
            $"<label class=\"choice\"><input type=\"checkbox\" name=\"permission\" value=\"{E(p.Value)}\">{E(Capitalized(p.Words))}</label>"));
        var journal = string.Concat(new[] { ("none", "No access"), ("read", "Read"), ("read_write", "Read and change") }.Select((j, i) =>
            $"<label class=\"choice\"><input type=\"radio\" name=\"journal\" value=\"{j.Item1}\"{(i == 0 ? " checked" : "")}>{j.Item2}</label>"));
        var jobTools = offersJobTools
            ? "<fieldset><legend>Jobs</legend><label class=\"choice\"><input type=\"checkbox\" name=\"job_tools\" value=\"on\">Use the job tools</label></fieldset>"
            : "";
        return Page(
            StatusCodes.Status200OK,
            $"Connect {client} to Recall?",
            $"<p>{E(ConsentMessage(client, person))}</p>"
                + "<p>You can end this connection at any time in Settings, under Personal access tokens.</p>"
                + $"<form method=\"post\" action=\"{AuthRoutes.OAuthAuthorize}\">{hidden}"
                + (boxes.Length > 0 ? $"<fieldset><legend>Permissions</legend>{boxes}</fieldset>" : "")
                + $"<fieldset><legend>Your journal</legend>{journal}</fieldset>{jobTools}"
                + "<button type=\"submit\" name=\"decision\" value=\"allow\">Allow</button>"
                + "<button class=\"secondary\" type=\"submit\" name=\"decision\" value=\"deny\">Deny</button></form>",
            BasePolicy);
    }

    private static string Capitalized(string words) => words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];

    public static IResult OwnerOnly(string returnPath) => Page(
        StatusCodes.Status403Forbidden,
        "Only the Owner can see the jobs",
        "<p>You are signed out, or this account is not the Owner.</p>"
            + Action("Sign in", $"{AuthRoutes.Login}?returnUrl={Uri.EscapeDataString(returnPath)}")
            + "<p><a href=\"/\">Go to Recall</a></p>");

    public static IResult JobDashboardFault(string tryAgainPath) => Page(
        StatusCodes.Status500InternalServerError,
        "The job pages cannot open",
        "<p>The server could not read the background jobs.</p>"
            + "<p>Open <code>/health</code>. If it says The background jobs stopped, do the steps in the section of that name in <code>docs/troubleshooting.md</code>. If it does not, try again in a minute.</p>"
            + Action("Try again", tryAgainPath)
            + "<p><a href=\"/\">Go to Recall</a></p>");

    public static string ProviderDown(string displayName) => $"{displayName} is not available. Existing sessions keep working.";

    private static string NotAvailable(string displayName) => $"{displayName} is not available.";

    private static readonly string TryAgain = Action("Try again", AuthRoutes.Login);

    private static string LoginUrl(LoginClient client) => client is LoginClient.Web web
        ? $"{AuthRoutes.Login}?returnUrl={Uri.EscapeDataString(web.ReturnPath)}"
        : $"{AuthRoutes.Login}?{LoginClient.QueryOf(client)}";

    private static string Action(string label, string url) => $"<ul><li><a class=\"button\" href=\"{E(url)}\">{E(label)}</a></li></ul>";

    public static string StartUrl(string id, LoginClient client)
        => $"/auth/oidc/{Uri.EscapeDataString(id)}/start?{LoginClient.QueryOf(client)}";

    private static string E(string text) => WebUtility.HtmlEncode(text);

    private static PageResult Page(int status, string heading, string body, string? policy = null, string head = "")
        => new(status, policy ?? StrictPolicy,
            themeClass => $"<!doctype html><html lang=\"en\"{themeClass}><head><meta charset=\"utf-8\">{head}<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>{E(heading.Contains("Recall", StringComparison.Ordinal) ? heading : $"{heading} - Recall")}</title><style>{Style}</style></head><body><main><img class=\"logo\" src=\"{IconUri}\" alt=\"\" width=\"48\" height=\"48\"><h1>{E(heading)}</h1>{body}</main></body></html>");

    private static byte[] ReadIcon()
    {
        using var stream = typeof(AuthPages).Assembly.GetManifestResourceStream(IconResource)
            ?? throw new InvalidOperationException($"The Server has no resource {IconResource}.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private sealed class PageResult(int status, string policy, Func<string, string> html) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            var response = httpContext.Response;
            response.StatusCode = status;
            response.ContentType = "text/html; charset=utf-8";
            response.Headers.ContentSecurityPolicy = policy;
            response.Headers.XContentTypeOptions = "nosniff";
            response.Headers["Referrer-Policy"] = "no-referrer";
            var themeClass = httpContext.Request.Cookies[ThemeCookie] switch
            {
                "light" => " class=\"light\"",
                "dark" => " class=\"dark\"",
                _ => "",
            };
            return response.WriteAsync(html(themeClass), httpContext.RequestAborted);
        }
    }
}
