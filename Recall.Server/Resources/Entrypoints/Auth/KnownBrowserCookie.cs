namespace Recall.Server.Resources.Entrypoints.Auth;

using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Recall.Server.Auth;

/// <summary>
/// The <see cref="KnownBrowser"/> of a browser, protected with Data Protection under its own purpose (PWD-24). On TLS the <c>__Host-</c>
/// name keeps a sibling host from planting it.
/// </summary>
public sealed class KnownBrowserCookie(IDataProtectionProvider dataProtection, TimeProvider timeProvider)
{
    public const string SecureName = "__Host-recall_known_browser";
    public const string PlainName = "recall_known_browser";

    private const string PlainPath = "/auth";
    private const char EntrySeparator = ' ';
    private const char FieldSeparator = ':';

    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(400);

    private readonly IDataProtector _protector = dataProtection.CreateProtector("Recall.Auth.KnownBrowser");

    /// <summary>The browser of the request, or null with no cookie or with a value that does not unprotect.</summary>
    public KnownBrowser? Read(HttpRequest request)
    {
        if (request.Cookies[NameFor(request)] is not { } value)
            return null;

        try
        {
            return Parse(_protector.Unprotect(value));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>Puts the sign-in first in the cookie of the browser, and keeps the ID of the browser, or gives a new browser a new ID.</summary>
    public void Write(HttpResponse response, HttpRequest request, KnownSignIn signIn)
    {
        var browser = (Read(request) ?? new KnownBrowser(Secrets.New(), [])).With(signIn);
        response.Cookies.Append(NameFor(request), _protector.Protect(Format(browser)), new CookieOptions
        {
            HttpOnly = true,
            Secure = request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = request.IsHttps ? "/" : PlainPath,
            Expires = timeProvider.GetUtcNow() + Lifetime,
        });
    }

    private static string Format(KnownBrowser browser)
        => string.Join(EntrySeparator, [browser.Id, .. browser.SignIns.Select(signIn
            => $"{signIn.UserId}{FieldSeparator}{signIn.ChangedAt.UtcTicks.ToString(CultureInfo.InvariantCulture)}")]);

    /// <summary>Reads a value that <see cref="Format"/> wrote.</summary>
    private static KnownBrowser Parse(string text)
    {
        var entries = text.Split(EntrySeparator);
        return new KnownBrowser(entries[0], [.. entries.Skip(1).Select(entry =>
        {
            var at = entry.LastIndexOf(FieldSeparator);
            var ticks = long.Parse(entry[(at + 1)..], NumberStyles.None, CultureInfo.InvariantCulture);
            return new KnownSignIn(entry[..at], new DateTimeOffset(ticks, TimeSpan.Zero));
        })]);
    }

    private static string NameFor(HttpRequest request) => request.IsHttps ? SecureName : PlainName;
}
