namespace Recall.Server.Auth;

using Entities;

/// <summary>The person of one password sign-in on a browser, with the time of the last change of that password.</summary>
public sealed record KnownSignIn(string UserId, DateTimeOffset ChangedAt);

/// <summary>
/// A browser where people signed in with a password, newest first (PWD-24). <see cref="Id"/> stays across sign-ins, so the wait of
/// PWD-12 can also hold the browser.
/// </summary>
public sealed record KnownBrowser(string Id, IReadOnlyList<KnownSignIn> SignIns)
{
    public const int MaxSignIns = 5;

    public bool Knows(PasswordCredential credential) => SignIns.Contains(credential.SignIn);

    public KnownBrowser With(KnownSignIn signIn)
        => this with { SignIns = [signIn, .. SignIns.Where(known => known.UserId != signIn.UserId).Take(MaxSignIns - 1)] };
}
